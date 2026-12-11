using System;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dialogue
{
    /// <summary>
    /// 대사 실행 어댑터(TD-04, DD-035). <see cref="DialoguePlayback"/>에 Unity 시간과 Dialogue/Advance 입력을 넘기고,
    /// 입력 제한(<see cref="GameplayInputGate"/>), 음성(AudioSource), 표시(<see cref="DialogueView"/>)를 연결한다.
    ///
    /// 실행 순서 0: PlayerInputReader(-100)보다 뒤라서, 마지막 대사를 넘기는 프레임에 리더는 이미 "제한 중"으로 읽었고
    /// 제한이 풀리면 기존 JumpReleaseGuard가 Space를 뗄 때까지 점프를 막는다(R-2). 별도 점프 차단 장치는 없다.
    ///
    /// 진행 입력: 한 번의 물리 입력은 최대 한 번의 진행 동작만 일으킨다(WasPressedThisFrame, 프레임당 한 번).
    /// 재생 시작·교체·포커스 복귀 때는 Advance를 뗄 때까지 무시한다(release-to-arm, 기존 JumpReleaseGuard 구조체를 재사용).
    /// 포커스가 없으면 무시하고, 커서 잠금과는 무관하다(R-7).
    ///
    /// 이벤트 계약: 정상 완료와 명시적 Interrupt는 SequenceEnded와 Play의 onEnded를 정확히 한 번 보낸다.
    /// OnDisable·OnDestroy(씬 언로드·재시작 포함)의 생명주기 정리와 거부된 Play는 외부 종료 이벤트를 보내지 않는다.
    ///
    /// 예외 격리: 외부 이벤트 구독자와 onEnded는 구독자 하나씩 따로 호출하고, 던진 예외는 Debug.LogException으로 남긴 뒤 다음 구독자로 넘어간다.
    /// 입력 제한·UI·음성·재생 상태 정리는 외부 호출보다 먼저 끝나므로 외부 예외가 정리를 막지 않는다.
    /// 전달 정책: 시작·줄 이벤트(SequenceStarted·LineStarted·LineCompleted·LineEnded)는 처리기가 다른 재생을 시작하거나 현재 재생을 끝내면
    /// 그 재생이 더 이상 현재가 아니므로 남은 구독자에게 보내지 않는다. 종료 이벤트(SequenceEnded)와 onEnded는 종료 정보를 지역 변수로 들고
    /// 모든 구독자에게 끝까지 보낸다(앞 구독자가 새 재생을 시작했으면 뒤 구독자는 새 재생의 시작 이벤트 뒤에 이전 재생의 종료를 받는다).
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    public sealed class DialogueRunner : MonoBehaviour
    {
        public const string AdvanceActionPath = "Dialogue/Advance";

        [SerializeField] DialogueTuning tuning;
        [SerializeField] DialogueView view;
        [Tooltip("음성 재생용. 비우면 음성 없이 진행한다.")]
        [SerializeField] AudioSource voiceSource;
        [Tooltip("컷신 대사 때 입력을 제한할 게이트(플레이어의 GameplayInputGate).")]
        [SerializeField] GameplayInputGate inputGate;

        readonly DialoguePlayback playback = new();
        DialogueTuning runtimeTuning;
        InputAction advance;
        InputActionAsset advanceAsset;
        bool enabledAdvanceHere;
        JumpReleaseGuard advanceGuard; // 대사 진행 입력 자체의 release-to-arm(점프 가드와 같은 규칙의 별도 인스턴스)
        bool wasFocused = true;
        bool voicePausedByTimeScale;

        // 현재 재생
        DialogueSequence sequence;
        DialoguePlayMode playMode;
        object gateToken;
        Action<DialogueEndReason> onEnded;
        int requestCounter;

        public event Action<DialogueSequence> SequenceStarted;
        public event Action<DialogueSequence, int> LineStarted;
        public event Action<DialogueSequence, int> LineCompleted;
        public event Action<DialogueSequence, int> LineEnded;
        public event Action<DialogueSequence, DialogueEndReason> SequenceEnded;

        public bool IsPlaying => playback.IsPlaying;
        public DialoguePlaybackState State => playback.State;
        public DialogueSequence CurrentSequence => playback.IsPlaying ? sequence : null;
        public DialoguePlayMode CurrentMode => playMode;
        public int LineIndex => playback.IsPlaying ? playback.LineIndex : -1;
        public int VisibleCharacters => playback.VisibleCharacters;
        public DialogueLine CurrentLine => playback.CurrentLine;
        public DialogueTuning Tuning => tuning != null ? tuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = DialogueTuning.CreateDefault());
        public DialogueView View { get => view; set => view = value; }
        public AudioSource VoiceSource { get => voiceSource; set => voiceSource = value; }
        public GameplayInputGate InputGate { get => inputGate; set => inputGate = value; }
        /// <summary>마지막으로 거부된 Play의 이유(진단용).</summary>
        public string LastError { get; private set; }
        /// <summary>현재 재생의 입력 제한 소유자(진단·테스트용). 게임플레이 방식이면 null.</summary>
        public object GateToken => gateToken;
        /// <summary>테스트용: 지정하면 Application.isFocused 대신 쓴다.</summary>
        public bool? FocusOverride { get; set; }
        /// <summary>진행 입력을 뗄 때까지 무시하는 중인지(진단용).</summary>
        public bool AdvanceSuppressed => advanceGuard.Armed;
        /// <summary>
        /// 테스트 전용 예외 주입 지점: 줄 시작 처리에서 음성 재생 뒤, UI 표시 전에 호출한다(UI·음성 처리 중 예외 재현).
        /// 예외 격리 대상이 아니다. 실제 게임 코드는 쓰지 않는다.
        /// </summary>
        internal Action<DialogueLine> LineStartFaultForTests;
        /// <summary>
        /// 테스트 전용 예외 주입 지점: 정리 경로(Shutdown·EndCurrent·AbandonFailedStart·완료 종료)의 음성 정리("voice")와
        /// UI 정리("view") 직전에 호출한다. 실제 게임 코드는 쓰지 않는다.
        /// </summary>
        internal Action<string> CleanupFaultForTests;

        sealed class DialogueGateToken
        {
            readonly string label;
            public DialogueGateToken(string label) => this.label = label;
            public override string ToString() => label;
        }

        void Awake()
        {
            playback.SequenceStarted += OnPlaybackSequenceStarted;
            playback.LineStarted += OnPlaybackLineStarted;
            playback.LineCompleted += OnPlaybackLineCompleted;
            playback.LineEnded += OnPlaybackLineEnded;
            playback.SequenceEnded += OnPlaybackSequenceEnded;
        }

        void OnEnable()
        {
            ResolveAdvanceAction();
            if (view != null) view.Hide();
        }

        void OnDisable() => Shutdown();

        void OnDestroy() => Shutdown();

        /// <summary>생명주기 정리: 재생·음성·UI·입력 제한을 정리하고 외부 종료 이벤트는 보내지 않는다. 여러 번 불러도 안전하다.</summary>
        void Shutdown()
        {
            requestCounter++;
            playback.Cancel();
            StopVoiceForCleanup();
            HideViewForCleanup();
            ReleaseGate(ref gateToken);
            ReleaseGate(ref pendingEndToken);
            onEnded = null;
            sequence = null;
            if (enabledAdvanceHere && advance != null) advance.Disable();
            enabledAdvanceHere = false;
        }

        void ResolveAdvanceAction()
        {
            var asset = InputSystem.actions;
            if (asset != advanceAsset || advance == null)
            {
                if (enabledAdvanceHere && advance != null) advance.Disable();
                enabledAdvanceHere = false;
                advanceAsset = asset;
                advance = asset != null ? asset.FindAction(AdvanceActionPath, false) : null;
                if (advance == null && asset != null) Debug.LogError("[DialogueRunner] Input action " + AdvanceActionPath + " not found.", this);
            }
            // 프로젝트 전역 액션은 PlayerInputReader가 에셋 전체를 켠다. 꺼져 있을 때만 이 액션 하나를 켜고, 켠 것만 끈다.
            if (advance != null && !advance.enabled)
            {
                advance.Enable();
                enabledAdvanceHere = true;
            }
        }

        /// <summary>
        /// 시퀀스를 재생한다. 유효하지 않거나 비활성 상태면 false(이벤트·입력 제한·음성 없음, 기존 재생 유지).
        /// 재생 중이면 기존 재생을 Interrupted로 끝내고 새 재생을 시작한다. 컷신 → 컷신 교체는 새 제한을 먼저 건 뒤 이전 제한을 풀어 끊김이 없다.
        /// 이벤트 처리기 안에서 다시 Play·Interrupt를 부르면 즉시 실행되고 나중 호출이 이긴다(이 호출은 false를 돌려줄 수 있다).
        /// </summary>
        public bool Play(DialogueSequence seq, DialoguePlayMode mode, Action<DialogueEndReason> onSequenceEnded = null)
        {
            if (!isActiveAndEnabled) return Reject("runner is inactive");
            if (seq == null) return Reject("sequence is null");
            if (!Tuning.Validate(out string tuningError)) return Reject("invalid tuning: " + tuningError);
            if (!seq.Validate(mode, out string error)) return Reject($"invalid sequence {Describe(seq)}: {error}");

            int request = ++requestCounter;
            ResolveAdvanceAction();
            object newToken = null;
            bool handedOver = false; // 새 토큰의 소유권이 이 재생(gateToken 필드)으로 넘어갔는지
            bool started = false;
            try
            {
                if (mode == DialoguePlayMode.Cutscene)
                {
                    newToken = new DialogueGateToken("Dialogue " + Describe(seq));
                    // 이전 재생의 제한을 풀기 전에 건다(제한이 끊기는 프레임 없음). 게이트의 BlockStarted 처리기가 다시 Play·Interrupt를 부를 수 있다.
                    if (inputGate != null) inputGate.Block(newToken);
                    if (request != requestCounter || !isActiveAndEnabled)
                        return Reject("superseded by a request made while blocking input");
                }

                if (playback.IsPlaying) EndCurrent();
                if (request != requestCounter || !isActiveAndEnabled)
                {
                    // 이전 재생의 종료 처리기(또는 게이트 Released 처리기)가 다른 요청을 했거나 이 컴포넌트를 껐다. 이 요청은 대체됐다.
                    return Reject("superseded by a request made while ending the previous dialogue");
                }

                sequence = seq;
                playMode = mode;
                gateToken = newToken;
                handedOver = true;
                onEnded = onSequenceEnded;
                LastError = null;
                advanceGuard.Arm(); // 시작·교체 때 눌려 있던 진행 입력은 새 진행으로 보지 않는다
                if (!playback.Start(seq.lines, mode, Tuning, VoiceLength, out error))
                    return Reject("start failed: " + error); // 검사를 통과했으므로 오지 않는 경로. 정리는 finally
                started = true;
                // 시작 이벤트 처리기가 이 재생을 중단하거나 다른 재생으로 바꿨으면 false(요청은 받아들여졌지만 더 이상 현재 재생이 아니다).
                // 이때 이 재생의 SequenceEnded·onEnded는 이미 호출됐을 수 있다(Dialogue.md "Play 반환값").
                return request == requestCounter;
            }
            catch (Exception e)
            {
                // playback.Start 안(상태 Typing 이후)의 UI·음성 처리 예외. 정리는 finally가 소유권을 확인한 뒤 한다.
                Debug.LogException(e, this);
                // 중첩 요청이 이미 현재 재생이면 그 요청의 진단 상태를 덮어쓰지 않는다.
                if (request == requestCounter) LastError = "start failed with exception: " + e.Message;
                Debug.LogWarning("[DialogueRunner] Play rejected: start failed with exception: " + e.Message, this);
                return false;
            }
            finally
            {
                // 예외·대체·시작 실패로 새 토큰이 재생에 인계되지 못했으면 이 호출이 건 제한만 푼다(다른 재생·다른 소유자의 제한은 건드리지 않음).
                if (!handedOver)
                {
                    ReleaseGate(ref newToken);
                }
                else if (!started && request == requestCounter)
                {
                    // 이 요청이 아직 현재 요청일 때만 정리한다(요청 세대로 판단). 토큰 비교만으로는 Gameplay 방식(토큰 null)에서
                    // 중첩 Play가 시작한 새 재생을 자기 것으로 착각한다. 중첩 요청이 이겼으면 그 요청이 이 재생을 이미 끝냈다(EndCurrent·Shutdown).
                    AbandonFailedStart();
                }
            }
        }

        /// <summary>
        /// 시작 도중 실패한 현재 요청을 이벤트 없이 정리한다(콜백·SequenceEnded 없음). 상태 기계·음성·UI·참조를 먼저 분리하고,
        /// 입력 제한은 맨 마지막에 지역 변수로 푼다. 제한 해제가 게이트 Released를 동기 호출하고 그 처리기가 새 Play를 시작해도
        /// 이후 이 메서드는 아무 상태도 건드리지 않는다.
        /// </summary>
        void AbandonFailedStart()
        {
            requestCounter++;
            playback.Cancel();
            StopVoiceForCleanup();
            HideViewForCleanup();
            sequence = null;
            onEnded = null;
            var token = gateToken;
            gateToken = null;
            ReleaseGate(ref token);
        }

        public bool Play(DialogueSequence seq, Action<DialogueEndReason> onSequenceEnded = null) =>
            seq != null ? Play(seq, seq.defaultMode, onSequenceEnded) : Reject("sequence is null");

        /// <summary>재생 중이면 즉시 중단한다: 음성 정지, UI 숨김, 이 재생의 입력 제한 해제, SequenceEnded(Interrupted) 한 번. 재생 중이 아니면 false.</summary>
        public bool Interrupt()
        {
            if (!playback.IsPlaying) return false;
            requestCounter++;
            EndCurrent();
            return true;
        }

        bool Reject(string reason)
        {
            LastError = reason;
            Debug.LogWarning("[DialogueRunner] Play rejected: " + reason, this);
            return false;
        }

        static string Describe(DialogueSequence seq) => seq == null ? "(null)" : string.IsNullOrEmpty(seq.sequenceId) ? seq.name : seq.sequenceId;

        /// <summary>
        /// 현재 재생을 Interrupted로 끝낸다. 음성·UI·제한을 먼저 정리한 뒤 외부 이벤트를 보낸다(교체 때는 새 제한이 이미 걸려 있다).
        /// 제한은 상태 기계를 끝낸 뒤(OnPlaybackSequenceEnded 안에서) 푼다. 제한 해제가 게이트 Released 처리기를 동기 호출하고
        /// 그 처리기가 새 Play를 부르면, 이미 끝난 재생이라 새 재생이 이 호출에 의해 다시 중단되지 않는다.
        /// </summary>
        void EndCurrent()
        {
            var endedSequence = sequence;
            var callback = onEnded;
            pendingEndToken = gateToken;
            gateToken = null;
            onEnded = null;
            sequence = null;
            StopVoiceForCleanup();
            HideViewForCleanup();
            pendingEnd = (endedSequence, callback);
            playback.Interrupt(); // → OnPlaybackSequenceEnded가 제한을 풀고 외부 이벤트를 보낸다
            ReleaseGate(ref pendingEndToken); // 상태 기계가 이벤트를 보내지 않은 예외적 경우에도 제한이 남지 않게 한다
        }

        (DialogueSequence seq, Action<DialogueEndReason> callback) pendingEnd;
        object pendingEndToken; // EndCurrent가 끝내는 재생의 입력 제한. 상태 기계가 끝난 뒤 푼다

        void ReleaseGate(ref object token)
        {
            if (token == null) return;
            var t = token;
            token = null;
            if (inputGate != null) inputGate.Unblock(t);
        }

        float VoiceLength(DialogueLine line)
        {
            if (line == null || line.voiceClip == null) return 0f;
            float pitch = voiceSource != null ? Mathf.Abs(voiceSource.pitch) : 1f;
            return line.voiceClip.length / Mathf.Max(0.01f, pitch);
        }

        void Update()
        {
            if (!playback.IsPlaying) return;
            if (advanceAsset != InputSystem.actions) ResolveAdvanceAction(); // 테스트 등으로 전역 액션이 바뀌었으면 다시 찾는다

            bool focused = FocusOverride ?? Application.isFocused;
            bool pressed = false, pressedThisFrame = false;
            if (advance != null)
            {
                pressed = advance.IsPressed();
                pressedThisFrame = advance.WasPressedThisFrame();
            }
            if (focused && !wasFocused) advanceGuard.Arm(); // 포커스 복귀 직후 남아 있던 입력은 무시
            wasFocused = focused;
            bool advancePressed = focused && advanceGuard.Filter(pressed, pressedThisFrame);
            if (playMode == DialoguePlayMode.Gameplay) advancePressed = false; // 게임플레이 대사는 자동 줄만 있다

            UpdateVoicePause();
            playback.Tick(Time.deltaTime, advancePressed, VoiceStillPlaying());
            if (view != null && playback.IsPlaying) view.SetVisibleCharacters(playback.VisibleCharacters);
        }

        // 시간 정책: 대사는 scaled time(Time.deltaTime). timeScale = 0이면 대사가 멈추므로 음성도 일시정지했다가 이어서 재생한다.
        // timeScale이 0도 1도 아닌 값이면 논리 시간과 음성 재생 속도가 달라진다(지원 범위 밖, Dialogue.md).
        void UpdateVoicePause()
        {
            if (voiceSource == null || voiceSource.clip == null) return;
            bool frozen = Time.timeScale <= 0f;
            if (frozen && !voicePausedByTimeScale && voiceSource.isPlaying)
            {
                voiceSource.Pause();
                voicePausedByTimeScale = true;
            }
            else if (!frozen && voicePausedByTimeScale)
            {
                voiceSource.UnPause();
                voicePausedByTimeScale = false;
            }
        }

        bool VoiceStillPlaying()
        {
            var line = playback.CurrentLine;
            return line != null && line.voiceClip != null && voiceSource != null && voiceSource.clip == line.voiceClip
                && (voiceSource.isPlaying || voicePausedByTimeScale);
        }

        void StopVoice()
        {
            voicePausedByTimeScale = false;
            if (voiceSource == null) return;
            voiceSource.Stop();
            voiceSource.clip = null;
        }

        // 정리 경로의 음성·UI 정리: 각각 따로 예외를 격리한다. 하나가 실패해도 다른 정리와 이후의 참조·토큰·상태 기계 정리,
        // 종료 이벤트 순서는 그대로 진행한다(예외는 기록만 한다). 정리 경로가 예외로 끊기면 입력 제한 토큰이 남을 수 있다.
        void StopVoiceForCleanup()
        {
            try
            {
                CleanupFaultForTests?.Invoke("voice");
                StopVoice();
            }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        void HideViewForCleanup()
        {
            try
            {
                CleanupFaultForTests?.Invoke("view");
                if (view != null) view.Hide();
            }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        void PlayVoice(DialogueLine line)
        {
            StopVoice();
            if (voiceSource == null || line == null || line.voiceClip == null) return;
            voiceSource.clip = line.voiceClip;
            voiceSource.loop = false;
            voiceSource.Play();
        }

        // ---- 상태 기계 이벤트 → 음성·UI·외부 이벤트 ----

        void OnPlaybackSequenceStarted()
        {
            if (view != null) view.ShowPanel();
            RaiseWhileCurrent(SequenceStarted, sequence);
        }

        void OnPlaybackLineStarted(int index)
        {
            var seq = sequence;
            var line = seq != null ? seq.lines[index] : null;
            if (line == null) return;
            PlayVoice(line);
            LineStartFaultForTests?.Invoke(line);
            if (view != null) view.ShowLine(line.speakerDisplayName, line.displayText, line.mode == DialogueAdvanceMode.Manual, line.showAdvanceHint);
            RaiseWhileCurrent(LineStarted, seq, index);
        }

        void OnPlaybackLineCompleted(int index)
        {
            if (view != null)
            {
                view.SetVisibleCharacters(playback.VisibleCharacters);
                view.SetLineComplete(true);
            }
            RaiseWhileCurrent(LineCompleted, sequence, index);
        }

        void OnPlaybackLineEnded(int index)
        {
            var line = sequence != null ? sequence.lines[index] : null;
            // 수동 줄을 넘기면 이전 음성을 멈춘다(임시 규칙, Q-064). 자동 줄은 음성이 끝난 뒤에야 끝난다.
            if (line != null && voiceSource != null && voiceSource.clip == line.voiceClip) StopVoice();
            RaiseWhileCurrent(LineEnded, sequence, index);
        }

        void OnPlaybackSequenceEnded(DialogueEndReason reason)
        {
            DialogueSequence endedSequence;
            Action<DialogueEndReason> callback;
            if (reason == DialogueEndReason.Completed)
            {
                endedSequence = sequence;
                callback = onEnded;
                onEnded = null;
                sequence = null;
                StopVoiceForCleanup();
                HideViewForCleanup();
                ReleaseGate(ref gateToken);
            }
            else
            {
                (endedSequence, callback) = pendingEnd;
                ReleaseGate(ref pendingEndToken); // 상태 기계가 이미 끝났다(IsPlaying false). Released 처리기가 새 Play를 불러도 안전하다
            }
            pendingEnd = default;
            // 종료 정보는 지역 변수로 들고 모든 구독자와 onEnded에 끝까지 보낸다. 사이에 새 재생이 시작돼도 그 상태를 건드리지 않는다.
            RaiseAll(SequenceEnded, endedSequence, reason);
            Invoke(callback, reason);
        }

        // ---- 외부 호출 예외 격리 ----

        // 시작·줄 이벤트: 구독자 하나씩 호출하고, 처리기가 이 재생을 끝내거나 바꾸면(requestCounter 변경) 남은 구독자에게 보내지 않는다.
        void RaiseWhileCurrent(Action<DialogueSequence> handlers, DialogueSequence seq)
        {
            if (handlers == null) return;
            int request = requestCounter;
            foreach (var d in handlers.GetInvocationList())
            {
                if (request != requestCounter) return;
                try { ((Action<DialogueSequence>)d)(seq); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        void RaiseWhileCurrent(Action<DialogueSequence, int> handlers, DialogueSequence seq, int index)
        {
            if (handlers == null) return;
            int request = requestCounter;
            foreach (var d in handlers.GetInvocationList())
            {
                if (request != requestCounter) return;
                try { ((Action<DialogueSequence, int>)d)(seq, index); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        void RaiseAll(Action<DialogueSequence, DialogueEndReason> handlers, DialogueSequence seq, DialogueEndReason reason)
        {
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action<DialogueSequence, DialogueEndReason>)d)(seq, reason); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        void Invoke(Action<DialogueEndReason> callback, DialogueEndReason reason)
        {
            if (callback == null) return;
            foreach (var d in callback.GetInvocationList())
            {
                try { ((Action<DialogueEndReason>)d)(reason); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }
    }
}
