using System;
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    public enum CutsceneStepKind
    {
        Dialogue = 0,
        FadeOut = 1,
        Hold = 2,
        FadeIn = 3,
        Commit = 4,
        Notice = 5,
        Teleport = 6,
        CameraSnap = 7,
        Custom = 8,
    }

    public enum CutsceneResult
    {
        None = 0,
        Completed = 1,
        /// <summary>확정 전 실패: 진행 상태는 그대로, 화면·입력을 되돌리고 다시 시도할 수 있다.</summary>
        FailedBeforeCommit = 2,
        /// <summary>확정 뒤 실패: 진행 상태는 유지하고 표시·필수 작업을 멱등 복구한 뒤 남은 연출을 건너뛰고 화면·입력을 되돌린다.</summary>
        FailedAfterCommit = 3,
        /// <summary>러너 비활성화·파괴로 중단(조용히 정리, 콜백 없음).</summary>
        Aborted = 4,
    }

    /// <summary>연출 한 단계(데이터). 생성 함수로 만든다.</summary>
    public sealed class CutsceneStep
    {
        public CutsceneStepKind Kind { get; private set; }
        public DialogueSequence Sequence { get; private set; }
        public float Seconds { get; private set; }
        /// <summary>FadeOut: 완료를 기다리는지(false면 다음 단계와 동시에 진행, 다음 Hold가 완료를 기다린다).</summary>
        public bool Wait { get; private set; } = true;
        public Action CommitAction { get; private set; }
        public string Text { get; private set; }
        /// <summary>알림 옆 그림(아이템 식별자 등, 없으면 null).</summary>
        public string Icon { get; private set; }
        public Vector3 Position { get; private set; }
        public float Yaw { get; private set; }
        public Func<CutsceneContext, IEnumerator> CustomRoutine { get; private set; }
        public Func<float> YawProvider { get; private set; }
        public string Label { get; private set; }

        public static CutsceneStep Dialogue(DialogueSequence sequence) => new() { Kind = CutsceneStepKind.Dialogue, Sequence = sequence, Label = sequence != null ? sequence.sequenceId : "dialogue" };
        public static CutsceneStep FadeOut(float seconds, bool wait = true) => new() { Kind = CutsceneStepKind.FadeOut, Seconds = seconds, Wait = wait, Label = "fade out" };
        public static CutsceneStep Hold(float seconds) => new() { Kind = CutsceneStepKind.Hold, Seconds = seconds, Label = "hold" };
        public static CutsceneStep FadeIn(float seconds) => new() { Kind = CutsceneStepKind.FadeIn, Seconds = seconds, Label = "fade in" };
        public static CutsceneStep Commit(string label, Action commit) => new() { Kind = CutsceneStepKind.Commit, CommitAction = commit, Label = label };
        public static CutsceneStep Notice(string text, float seconds, string icon = null) => new() { Kind = CutsceneStepKind.Notice, Text = text, Icon = icon, Seconds = seconds, Label = "notice" };
        public static CutsceneStep Teleport(Vector3 position, float yaw) => new() { Kind = CutsceneStepKind.Teleport, Position = position, Yaw = yaw, Label = "teleport" };
        /// <summary>카메라를 yaw 방향(플레이어 뒤에서 그 방향을 봄)으로 즉시 돌린다. 값은 실행 시점에 구한다.</summary>
        public static CutsceneStep CameraSnap(Func<float> yaw) => new() { Kind = CutsceneStepKind.CameraSnap, YawProvider = yaw, Label = "camera snap" };
        public static CutsceneStep Custom(string label, Func<CutsceneContext, IEnumerator> routine) => new() { Kind = CutsceneStepKind.Custom, CustomRoutine = routine, Label = label };
    }

    /// <summary>연출 대본: 단계 목록과 실패·종료 처리기.</summary>
    public sealed class CutsceneScript
    {
        public string Id { get; }
        public List<CutsceneStep> Steps { get; } = new();
        /// <summary>확정 뒤 실패 때 한 번 부른다: 표시(View.Apply)와 필수 작업을 멱등으로 맞춘다(예: 인벤토리 추가·물체 숨김).</summary>
        public Action AfterCommitFailure { get; set; }
        /// <summary>정상 종료·실패 정리 뒤(입력 제한 해제 직전) 한 번. 중단(Aborted)에는 부르지 않는다.</summary>
        public Action<CutsceneResult> Finished { get; set; }

        public CutsceneScript(string id) => Id = id;

        public CutsceneScript Add(CutsceneStep step)
        {
            if (step != null) Steps.Add(step);
            return this;
        }

        public bool HasCommit
        {
            get
            {
                foreach (var s in Steps) if (s.Kind == CutsceneStepKind.Commit) return true;
                return false;
            }
        }

        public override string ToString() => Id;
    }

    /// <summary>사용자 정의 단계에 넘기는 실행 문맥.</summary>
    public sealed class CutsceneContext
    {
        readonly StageCutsceneRunner runner;
        readonly int generation;

        internal CutsceneContext(StageCutsceneRunner owner, int gen, CutsceneScript script, object token)
        {
            runner = owner;
            generation = gen;
            Script = script;
            Token = token;
        }

        public CutsceneScript Script { get; }
        /// <summary>이 실행의 소유 토큰(입력 제한·복구 중지·알림 소유자).</summary>
        public object Token { get; }
        public StageCutsceneRunner Runner => runner;
        public bool IsCurrent => runner != null && runner.IsCurrentGeneration(generation);
        public bool Committed => runner != null && runner.Committed;
        /// <summary>단계가 실패를 알린다(다음 프레임 검사에서 실패 처리).</summary>
        public string Issue { get; private set; }
        /// <summary>이 단계가 스테이지 이탈(디렉터 로드)을 요청했다: 이탈 중을 실패로 보지 않는다(씬 언로드가 정리한다).</summary>
        public bool ExpectsStageLeave { get; set; }
        public void Fail(string issue) => Issue ??= issue;
        /// <summary>실패·중단 때 이 실행이 만든 연출 상태(위치·표시)를 되돌리는 처리. 여러 번 등록하면 역순으로 부른다.</summary>
        internal readonly List<Action> undo = new();
        public void RegisterUndo(Action action) { if (action != null) undo.Add(action); }
    }
}
