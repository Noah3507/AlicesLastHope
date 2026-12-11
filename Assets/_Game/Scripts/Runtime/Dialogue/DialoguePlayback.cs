using System;
using System.Collections.Generic;

namespace AlicesLastHope.Dialogue
{
    public enum DialoguePlaybackState
    {
        Idle = 0,
        /// <summary>문장을 한 글자씩 표시하는 중.</summary>
        Typing = 1,
        /// <summary>수동 줄의 문장이 완성되어 다음 진행 입력을 기다리는 중.</summary>
        WaitingAdvance = 2,
        /// <summary>자동 줄의 문장이 완성되어 정해진 시간(또는 음성 종료 + 1초)을 기다리는 중.</summary>
        WaitingAuto = 3,
        /// <summary>마지막 줄까지 끝났거나 중단됨. 다음 Start까지 유지한다.</summary>
        Ended = 4,
    }

    public enum DialogueEndReason
    {
        None = 0,
        Completed = 1,
        Interrupted = 2,
    }

    /// <summary>
    /// 순수 C# 대사 재생 상태 기계. MonoBehaviour·Canvas·AudioSource·InputAction·프레임 환경에 의존하지 않는다.
    /// 실행 어댑터(<see cref="DialogueRunner"/>)가 매 프레임 <see cref="Tick"/>에 경과 시간과 진행 입력을 넘긴다.
    ///
    /// 프레임 정책(한 번의 Tick):
    /// 1. 진행 입력이 있으면 먼저 현재 줄에 적용한다. 수동 Typing → 문장 완성, 수동 WaitingAdvance → 다음 줄. 자동 줄에서는 무시한다.
    ///    입력으로 줄이 바뀌면 그 Tick에서는 새 줄의 시간을 흘리지 않는다(이전 입력·시간이 새 줄에 적용되지 않음).
    /// 2. 입력이 쓰이지 않았으면 시간을 흘린다. 한 Tick에 줄 전환은 최대 한 번이고, 줄이 끝나고 남은 시간은 버린다(긴 프레임에도 줄을 건너뛰지 않음).
    ///    문장이 완성된 Tick에는 줄을 끝내지 않는다(완성된 문장이 최소 한 Tick 보인다).
    /// 3. 자동 줄 종료 시각: 음성이 없으면 문장 완성 시각 + clamp(base + 글자 수 × perChar, min, max),
    ///    음성이 있으면 max(문장 완성 시각, 음성 종료 시각) + voiceTailSeconds. 어댑터가 실제 음성이 아직 재생 중이라고 알리면(holdForVoice) 더 기다린다.
    ///
    /// 이벤트와 재진입: 이벤트 처리기 안에서 Start·Interrupt·Cancel을 다시 불러도 된다. 그 즉시 실행되고(나중 호출이 이긴다),
    /// 바깥의 남은 처리는 세대 번호(<see cref="Generation"/>)가 바뀐 것을 보고 멈춘다. 그래서 이전 재생의 후속 처리가 새 재생을 바꾸지 않는다.
    /// 정상 완료와 Interrupt는 SequenceEnded를 정확히 한 번 보내고, Cancel(생명주기 정리)은 보내지 않는다.
    /// </summary>
    public sealed class DialoguePlayback
    {
        IReadOnlyList<DialogueLine> lines;
        DialogueTuning tuning;
        Func<DialogueLine, float> voiceLength;

        int lineCharacters;      // 현재 줄의 표시 글자 수(코드 포인트)
        float typeDuration;      // 현재 줄 Typewriter 시간
        float autoEndTime;       // 자동 줄 종료 시각(줄 시작 기준)
        bool completedThisTick;

        public event Action SequenceStarted;
        /// <summary>줄 인덱스. 표시를 시작한다.</summary>
        public event Action<int> LineStarted;
        /// <summary>줄 인덱스. 문장 표시가 완성됐다(입력 또는 시간).</summary>
        public event Action<int> LineCompleted;
        /// <summary>줄 인덱스. 이 줄의 재생이 끝났다(다음 줄로 넘어가기 직전). 중단된 줄에는 보내지 않는다.</summary>
        public event Action<int> LineEnded;
        public event Action<DialogueEndReason> SequenceEnded;

        public DialoguePlaybackState State { get; private set; } = DialoguePlaybackState.Idle;
        public DialogueEndReason EndReason { get; private set; }
        public int LineIndex { get; private set; } = -1;
        public float LineElapsed { get; private set; }
        public int VisibleCharacters { get; private set; }
        public int LineCharacterCount => lineCharacters;
        public bool LineComplete => State == DialoguePlaybackState.WaitingAdvance || State == DialoguePlaybackState.WaitingAuto;
        public bool IsPlaying => State == DialoguePlaybackState.Typing || State == DialoguePlaybackState.WaitingAdvance || State == DialoguePlaybackState.WaitingAuto;
        /// <summary>Start·Interrupt·Cancel마다 바뀐다. 이벤트 뒤 이 값이 달라졌으면 그 재생은 이미 대체·종료된 것이다.</summary>
        public int Generation { get; private set; }
        public DialogueLine CurrentLine => IsPlaying && lines != null && LineIndex >= 0 && LineIndex < lines.Count ? lines[LineIndex] : null;
        /// <summary>현재 자동 줄의 종료 시각(줄 시작 기준 s). 진단·테스트용.</summary>
        public float AutoEndTime => autoEndTime;

        /// <summary>
        /// 재생을 시작한다. 데이터·수치가 유효하지 않으면 아무 상태도 바꾸지 않고 false(이벤트 없음).
        /// 이미 재생 중이면 기존 재생을 먼저 Interrupt한다(SequenceEnded(Interrupted)). 그 처리기 안에서 다른 Start가 불리면 이 호출은 false.
        /// voiceLength는 줄의 음성 길이 s를 돌려준다(없으면 0 이하). null이면 음성 없음으로 본다.
        /// </summary>
        public bool Start(IReadOnlyList<DialogueLine> sequenceLines, DialoguePlayMode mode, DialogueTuning tuningValues, Func<DialogueLine, float> voiceLengthOf, out string error)
        {
            if (tuningValues == null) { error = "tuning is null"; return false; }
            if (!tuningValues.Validate(out error)) return false;
            if (!DialogueSequence.Validate(sequenceLines, mode, out error)) return false;

            if (IsPlaying)
            {
                int before = Generation;
                Interrupt();
                if (Generation != before + 1) { error = "superseded by a nested request"; return false; }
            }

            int gen = ++Generation;
            lines = sequenceLines;
            tuning = tuningValues;
            voiceLength = voiceLengthOf;
            EndReason = DialogueEndReason.None;
            LineIndex = -1;
            State = DialoguePlaybackState.Typing;
            SequenceStarted?.Invoke();
            if (gen != Generation) { error = null; return true; } // 처리기가 이미 다른 요청으로 바꿨다. 요청 자체는 받아들여졌다.
            BeginLine(0, gen);
            error = null;
            return true;
        }

        /// <summary>재생 중이면 즉시 중단하고 SequenceEnded(Interrupted)를 한 번 보낸다. 중단된 줄의 LineEnded는 없다. 재생 중이 아니면 false.</summary>
        public bool Interrupt()
        {
            if (!IsPlaying) return false;
            Generation++;
            State = DialoguePlaybackState.Ended;
            EndReason = DialogueEndReason.Interrupted;
            SequenceEnded?.Invoke(DialogueEndReason.Interrupted);
            return true;
        }

        /// <summary>이벤트 없이 정리한다(비활성화·파괴·씬 언로드용). 재생 중이 아니면 false.</summary>
        public bool Cancel()
        {
            if (!IsPlaying) return false;
            Generation++;
            State = DialoguePlaybackState.Idle;
            EndReason = DialogueEndReason.None;
            LineIndex = -1;
            return true;
        }

        /// <summary>한 프레임을 진행한다. dt는 경과 시간 s(음수는 0), advancePressed는 이번 프레임의 새 진행 입력(한 번의 물리 입력),
        /// holdForVoice는 실제 음성이 아직 재생 중이라 자동 줄을 끝내면 안 되는지.</summary>
        public void Tick(float dt, bool advancePressed, bool holdForVoice = false)
        {
            if (!IsPlaying) return;
            int gen = Generation;
            completedThisTick = false;
            var line = lines[LineIndex];

            if (advancePressed && line.mode == DialogueAdvanceMode.Manual)
            {
                if (State == DialoguePlaybackState.Typing)
                {
                    CompleteLine(gen);
                    return;
                }
                if (State == DialoguePlaybackState.WaitingAdvance)
                {
                    EndLineAndContinue(gen);
                    return;
                }
            }

            if (!(dt > 0f)) return;
            LineElapsed += dt;
            if (State == DialoguePlaybackState.Typing)
            {
                int visible = typeDuration <= 0f ? lineCharacters : (int)Math.Floor(LineElapsed * tuning.charactersPerSecond + 1e-4);
                VisibleCharacters = Math.Min(lineCharacters, Math.Max(VisibleCharacters, visible));
                if (VisibleCharacters >= lineCharacters) CompleteLine(gen);
                return;
            }
            if (State == DialoguePlaybackState.WaitingAuto && !completedThisTick && !holdForVoice && LineElapsed >= autoEndTime)
                EndLineAndContinue(gen);
        }

        void BeginLine(int index, int gen)
        {
            LineIndex = index;
            var line = lines[index];
            lineCharacters = DialogueText.CountCharacters(line.displayText);
            typeDuration = lineCharacters / tuning.charactersPerSecond;
            LineElapsed = 0f;
            VisibleCharacters = 0;
            State = DialoguePlaybackState.Typing;
            autoEndTime = ComputeAutoEnd(line);
            LineStarted?.Invoke(index);
        }

        float ComputeAutoEnd(DialogueLine line)
        {
            if (line.mode != DialogueAdvanceMode.Auto) return float.PositiveInfinity;
            float voice = voiceLength != null ? voiceLength(line) : 0f;
            if (voice > 0f && !float.IsInfinity(voice)) return Math.Max(typeDuration, voice) + tuning.voiceTailSeconds;
            return typeDuration + tuning.AutoWaitSeconds(lineCharacters);
        }

        void CompleteLine(int gen)
        {
            VisibleCharacters = lineCharacters;
            completedThisTick = true;
            var line = lines[LineIndex];
            State = line.mode == DialogueAdvanceMode.Manual ? DialoguePlaybackState.WaitingAdvance : DialoguePlaybackState.WaitingAuto;
            // 입력으로 일찍 완성해도 자동 대기 기준은 줄 시작 기준 시각이다(자동 줄은 입력으로 완성되지 않으므로 해당 없음).
            LineCompleted?.Invoke(LineIndex);
        }

        void EndLineAndContinue(int gen)
        {
            int ended = LineIndex;
            LineEnded?.Invoke(ended);
            if (gen != Generation) return;
            if (ended + 1 < lines.Count)
            {
                BeginLine(ended + 1, gen);
                return;
            }
            Generation++;
            State = DialoguePlaybackState.Ended;
            EndReason = DialogueEndReason.Completed;
            SequenceEnded?.Invoke(DialogueEndReason.Completed);
        }
    }
}
