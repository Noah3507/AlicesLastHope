using System;
using System.Collections;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.Inventory;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    public enum StageCutsceneState
    {
        Idle = 0,
        Running = 1,
        Restoring = 2,
        Aborted = 3,
    }

    /// <summary>
    /// 스테이지 연출 실행기(7-2). 대본(<see cref="CutsceneScript"/>)의 단계(대사·암전·유지·확정·알림·순간이동·카메라·사용자 정의)를 차례로 실행한다.
    /// 소유권 계약은 <see cref="Chapter0RabbitHoleEntry"/>·<see cref="Chapter0Opening"/>과 같다:
    /// 수락 때 낙하 복구 중지 → 입력 제한 → 락온 해제 → 게임플레이 대사 중단, 단계는 다음 프레임부터. 자기 대사는 GateToken으로 식별하고
    /// 매 프레임 낙하 복구·디렉터 이탈·자기 대사·자기 암전을 확인한다. 확정 전 실패는 되돌리고 재시도를 허용하고, 확정 뒤 실패는 상태를 유지한 채
    /// 표시·필수 작업을 멱등 복구하고 남은 연출을 건너뛴다. 입력 제한 해제(Unblock)는 항상 마지막. 실행 중·인벤토리 열림·디렉터 재시작/로드 중에는 거절한다.
    /// 실행마다 새 소유 토큰을 써서 종료 처리기가 다음 연출을 바로 시작해도 소유권이 섞이지 않는다.
    /// Step 11(Q-118, D11): 실행 중에는 적 AI(<see cref="EnemyActivity"/>)를 멈추고 플레이어 피해를 억제(<see cref="PlayerHealth.SuppressDamage"/>)하며,
    /// 정상 종료·확정 전/뒤 실패·수락 롤백·중단(비활성·파괴·씬 언로드) 모든 경로에서 같은 토큰으로 푼다. 플레이어가 죽어 있으면 새 연출을 거절한다.
    /// 인벤토리·게임플레이 대사·입력 제한만으로는 적용하지 않는다(이 실행기를 거치는 연출만).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageCutsceneRunner : MonoBehaviour
    {
        sealed class OwnerToken
        {
            readonly string label;
            public OwnerToken(string label) => this.label = label;
            public override string ToString() => label;
        }

        [SerializeField] Chapter0Director director;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerLockOn lockOn;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] ScreenFader fader;
        [SerializeField] FadeTuning fadeTuning;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] StageNoticeView noticeView;
        [SerializeField] InventoryController inventory;

        int generation;
        Coroutine routine;
        CutsceneScript script;
        CutsceneContext context;
        OwnerToken token;
        bool holdsGate, holdsSuspend, holdsEnemies, holdsDamage;
        PlayerHealth health;
        FadeHandle blackout, restoreHandle;
        object dialogueToken;
        bool dialogueEnded;
        DialogueEndReason dialogueEndReason;
        FadeTuning runtimeTuning;

        public StageCutsceneState State { get; private set; } = StageCutsceneState.Idle;
        public CutsceneResult LastResult { get; private set; }
        public string LastIssue { get; private set; }
        public string LastRefusal { get; private set; }
        public string CurrentId => IsRunning && script != null ? script.Id : null;
        public string LastId { get; private set; }
        public string CurrentStepLabel { get; private set; }
        public bool Committed { get; private set; }
        public bool IsRunning => State == StageCutsceneState.Running || State == StageCutsceneState.Restoring;
        public bool HoldsInputBlock => holdsGate;
        public bool HoldsRecoverySuspend => holdsSuspend;
        /// <summary>이 실행이 적 AI를 멈추고 있는지(Q-118).</summary>
        public bool HoldsEnemySuspend => holdsEnemies;
        /// <summary>이 실행이 플레이어 피해를 억제하고 있는지(Q-118).</summary>
        public bool HoldsDamageSuppression => holdsDamage;
        public PlayerHealth PlayerHealth => health != null ? health : (health = player != null ? player.GetComponent<PlayerHealth>() : null);
        public object Token => token;
        public FadeHandle Blackout => blackout;
        public int RunCount { get; private set; }
        public Chapter0Director Director => director;
        public DialogueRunner DialogueRunner => dialogueRunner;
        public ScreenFader Fader => fader;
        public PlayerController Player => player;
        public PlayerCameraController PlayerCamera => playerCamera;
        public StageNoticeView NoticeView => noticeView;
        public InventoryController Inventory => inventory;
        public FallRecovery Recovery => recovery;
        public FadeTuning Tuning => fadeTuning != null ? fadeTuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = FadeTuning.CreateDefault());
        public bool OwnsCurrentDialogue => dialogueToken != null && dialogueRunner != null && dialogueRunner.IsPlaying && ReferenceEquals(dialogueRunner.GateToken, dialogueToken);
        /// <summary>테스트: 수락 처리 중 예외를 일으킨다(롤백 확인).</summary>
        internal Action AcceptFaultForTests;

        bool RecoveryInProgress => recovery != null && recovery.IsRecovering;
        bool DirectorLeaving => director != null && (director.IsRestarting || director.IsLoadRequested);
        GameplayInputGate Gate => director != null ? director.InputGate : null;

        internal void Configure(Chapter0Director stageDirector, FallRecovery fallRecovery, PlayerLockOn playerLockOn, DialogueRunner runner, ScreenFader screenFader,
            FadeTuning tuning, PlayerController playerController, PlayerCameraController cameraController, StageNoticeView notices, InventoryController inventoryController)
        {
            director = stageDirector;
            recovery = fallRecovery;
            lockOn = playerLockOn;
            dialogueRunner = runner;
            fader = screenFader;
            fadeTuning = tuning;
            player = playerController;
            playerCamera = cameraController;
            noticeView = notices;
            inventory = inventoryController;
        }

        internal bool IsCurrentGeneration(int gen) => gen == generation && IsRunning;

        void OnEnable()
        {
            if (State == StageCutsceneState.Aborted) State = StageCutsceneState.Idle;
        }

        void OnDisable() => Abort("cutscene runner disabled");
        void OnDestroy() => Abort("cutscene runner destroyed");

        /// <summary>지금 시작할 수 없는 이유(시작할 수 있으면 null).</summary>
        public string RefuseReason()
        {
            if (IsRunning) return "already running (" + CurrentId + ")";
            if (!isActiveAndEnabled) return "inactive";
            if (director == null || !director.isActiveAndEnabled) return "no director";
            if (!director.HasGameplayStarted) return "gameplay not started";
            if (DirectorLeaving) return "director restarting or loading";
            if (Gate == null) return "no GameplayInputGate";
            if (RecoveryInProgress) return "fall recovery in progress";
            if (PlayerHealth != null && !PlayerHealth.IsAlive) return "player is dead";
            if (inventory != null && inventory.IsOpen) return "inventory is open";
            if (dialogueRunner == null) return "no DialogueRunner";
            if (fader == null) return "no ScreenFader";
            return null;
        }

        /// <summary>연출을 시작한다. 거절이면 false(진행 상태·화면·입력 변화 없음).</summary>
        public bool TryRun(CutsceneScript cutscene)
        {
            string refuse = cutscene == null ? "no script" : RefuseReason();
            if (refuse != null)
            {
                LastRefusal = (cutscene != null ? cutscene.Id + ": " : "") + refuse;
                return false;
            }

            int gen = ++generation;
            try
            {
                script = cutscene;
                token = new OwnerToken("Cutscene " + cutscene.Id);
                context = new CutsceneContext(this, gen, cutscene, token);
                State = StageCutsceneState.Running;
                LastResult = CutsceneResult.None;
                LastIssue = null;
                LastRefusal = null;
                Committed = false;
                blackout = null;
                restoreHandle = null;
                dialogueToken = null;
                CurrentStepLabel = "accept";

                if (recovery != null)
                {
                    recovery.Suspend(token);
                    holdsSuspend = recovery.IsSuspendedBy(token);
                }
                holdsEnemies = EnemyActivity.Suspend(token);
                if (PlayerHealth != null) holdsDamage = PlayerHealth.SuppressDamage(token);
                holdsGate = true;
                Gate.Block(token);
                if (SupersededDuringAccept(gen)) return false;
                holdsGate = Gate.IsBlockedBy(token);

                if (lockOn != null && lockOn.IsLocked)
                {
                    lockOn.ReleaseLock(LockOnReleaseReason.Blocked);
                    if (SupersededDuringAccept(gen)) return false;
                }
                if (dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Gameplay)
                {
                    dialogueRunner.Interrupt();
                    if (SupersededDuringAccept(gen)) return false;
                }
                AcceptFaultForTests?.Invoke();
                RunCount++;
                LastId = cutscene.Id;
                routine = StartCoroutine(Run(gen));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                if (gen == generation) RollbackAccept(gen, "accept failed with exception: " + e.Message);
                return false;
            }
        }

        bool SupersededDuringAccept(int gen)
        {
            if (gen != generation) return true;
            if (!isActiveAndEnabled)
            {
                Abort("runner became inactive while accepting");
                return true;
            }
            if (DirectorLeaving || director == null || !director.isActiveAndEnabled)
            {
                RollbackAccept(gen, "director started restarting or became inactive while accepting");
                return true;
            }
            return false;
        }

        void RollbackAccept(int gen, string issue)
        {
            if (gen != generation) return;
            generation++;
            LastIssue = issue;
            LastRefusal = issue;
            Debug.LogWarning("[StageCutsceneRunner] " + issue, this);
            if (routine != null) StopCoroutine(routine);
            routine = null;
            State = StageCutsceneState.Idle;
            script = null;
            context = null;
            ReleaseOwnershipLast();
        }

        string CommonFailure()
        {
            if (RecoveryInProgress) return "fall recovery started during the cutscene";
            if (DirectorLeaving && !(context != null && context.ExpectsStageLeave)) return "director started restarting or loading";
            if (director == null || !director.isActiveAndEnabled) return "director became inactive";
            if (context != null && context.Issue != null) return context.Issue;
            if (blackout != null && fader != null && fader.Current != blackout && restoreHandle == null) return "blackout was replaced or lost";
            if (blackout != null && fader != null && !fader.isActiveAndEnabled) return "ScreenFader became inactive";
            return null;
        }

        IEnumerator Run(int gen)
        {
            yield return null; // 단계 시작은 상호작용 실행 호출 스택 밖에서
            if (gen != generation) yield break;
            string issue = null;
            foreach (var step in script.Steps)
            {
                CurrentStepLabel = step.Label;
                issue = CommonFailure();
                if (issue != null) break;
                switch (step.Kind)
                {
                    case CutsceneStepKind.Dialogue:
                    {
                        var e = PlayDialogue(gen, step.Sequence);
                        while (e.MoveNext())
                        {
                            yield return e.Current;
                            if (gen != generation) yield break;
                        }
                        issue = stepIssue;
                        break;
                    }
                    case CutsceneStepKind.FadeOut:
                        blackout = fader.FadeOut(step.Seconds);
                        restoreHandle = null;
                        if (step.Wait)
                        {
                            while (!blackout.IsDone)
                            {
                                yield return null;
                                if (gen != generation) yield break;
                                if ((issue = CommonFailure()) != null) break;
                            }
                            if (issue == null && blackout.Status != FadeStatus.Completed) issue = "blackout was " + blackout.Status;
                        }
                        break;
                    case CutsceneStepKind.Hold:
                    {
                        // 앞의 비대기 페이드 아웃이 있으면 먼저 끝나기를 기다린 뒤부터 센다.
                        while (blackout != null && !blackout.IsDone)
                        {
                            yield return null;
                            if (gen != generation) yield break;
                            if ((issue = CommonFailure()) != null) break;
                        }
                        if (issue != null) break;
                        float start = Time.unscaledTime;
                        while (Time.unscaledTime - start < step.Seconds)
                        {
                            yield return null;
                            if (gen != generation) yield break;
                            if ((issue = CommonFailure()) != null) break;
                        }
                        break;
                    }
                    case CutsceneStepKind.FadeIn:
                        if (blackout == null || fader.Current != blackout) { issue = "fade in without own blackout"; break; }
                        restoreHandle = fader.ReleaseIfCurrent(blackout, step.Seconds);
                        while (restoreHandle != null && !restoreHandle.IsDone)
                        {
                            yield return null;
                            if (gen != generation) yield break;
                            if (RecoveryInProgress || DirectorLeaving) { issue = CommonFailure(); break; }
                        }
                        if (issue == null && restoreHandle != null && restoreHandle.Status == FadeStatus.Cancelled && fader.Current == restoreHandle) fader.ReleaseIfCurrent(restoreHandle);
                        blackout = null;
                        restoreHandle = null;
                        break;
                    case CutsceneStepKind.Commit:
                        Committed = true; // 처리기 예외가 나도 일부가 반영됐을 수 있으므로 먼저 확정으로 본다
                        try { step.CommitAction?.Invoke(); }
                        catch (Exception e) { Debug.LogException(e, this); issue = "commit '" + step.Label + "' threw: " + e.Message; }
                        if (gen != generation) yield break;
                        break;
                    case CutsceneStepKind.Notice:
                        if (noticeView != null) noticeView.ShowNotice(script, step.Text, step.Seconds, step.Icon);
                        break;
                    case CutsceneStepKind.Teleport:
                        if (player != null) player.Teleport(step.Position, step.Yaw);
                        if (playerCamera != null) playerCamera.SnapBehind(step.Yaw);
                        break;
                    case CutsceneStepKind.CameraSnap:
                        if (playerCamera != null && step.YawProvider != null) playerCamera.SnapBehind(step.YawProvider());
                        break;
                    case CutsceneStepKind.Custom:
                    {
                        IEnumerator e = null;
                        try { e = step.CustomRoutine?.Invoke(context); }
                        catch (Exception ex) { Debug.LogException(ex, this); issue = "custom step '" + step.Label + "' threw: " + ex.Message; }
                        while (issue == null && e != null)
                        {
                            bool moved;
                            try { moved = e.MoveNext(); }
                            catch (Exception ex) { Debug.LogException(ex, this); issue = "custom step '" + step.Label + "' threw: " + ex.Message; break; }
                            if (!moved) break;
                            yield return e.Current;
                            if (gen != generation) yield break;
                            issue = CommonFailure();
                        }
                        if (issue == null) issue = context.Issue;
                        break;
                    }
                }
                if (issue != null) break;
            }
            if (issue != null)
            {
                Restore(gen, issue);
                yield break;
            }

            // 정상 종료: 자기 암전이 남아 있으면(대본이 FadeIn 없이 끝남) 그대로 둔다 — 대본이 화면을 넘겨받는 경우(완료 화면 등).
            CurrentStepLabel = "done";
            Finish(gen, CutsceneResult.Completed);
        }

        string stepIssue;

        IEnumerator PlayDialogue(int gen, DialogueSequence sequence)
        {
            stepIssue = null;
            if (sequence == null) { stepIssue = "dialogue sequence missing"; yield break; }
            dialogueEnded = false;
            dialogueEndReason = DialogueEndReason.None;
            bool played = dialogueRunner != null && dialogueRunner.Play(sequence, DialoguePlayMode.Cutscene, reason => OnDialogueEnded(gen, reason));
            if (gen != generation) yield break;
            if (!played) { stepIssue = "dialogue Play was rejected: " + (dialogueRunner != null ? dialogueRunner.LastError : "no DialogueRunner"); yield break; }
            if (!dialogueEnded)
            {
                if (dialogueRunner.CurrentSequence == sequence && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene) dialogueToken = dialogueRunner.GateToken;
                if (!OwnsCurrentDialogue) { stepIssue = "dialogue playback was replaced as it started"; yield break; }
            }
            while (!dialogueEnded)
            {
                yield return null;
                if (gen != generation) yield break;
                if (dialogueEnded) break;
                string common = CommonFailure();
                if (common != null) { stepIssue = common; yield break; }
                if (!OwnsCurrentDialogue)
                {
                    stepIssue = dialogueRunner == null ? "DialogueRunner was destroyed" : !dialogueRunner.isActiveAndEnabled ? "DialogueRunner was disabled" : "dialogue playback is no longer the cutscene's";
                    yield break;
                }
            }
            dialogueToken = null;
            if (dialogueEndReason != DialogueEndReason.Completed) stepIssue = "dialogue ended with " + dialogueEndReason;
        }

        void OnDialogueEnded(int gen, DialogueEndReason reason)
        {
            if (gen != generation || dialogueEnded) return;
            dialogueEnded = true;
            dialogueEndReason = reason;
        }

        void Restore(int gen, string issue)
        {
            if (gen != generation) return;
            State = StageCutsceneState.Restoring;
            LastIssue = issue;
            var result = Committed ? CutsceneResult.FailedAfterCommit : CutsceneResult.FailedBeforeCommit;
            LastResult = result;
            Debug.LogWarning($"[StageCutsceneRunner] '{script?.Id}' ended abnormally ({result}) at '{CurrentStepLabel}': {issue}. Restoring screen and input.", this);
            if (Committed && script?.AfterCommitFailure != null)
            {
                // 연출 되돌리기를 먼저 하고 확정 상태를 마지막에 다시 적용한다(되돌리기가 확정 결과를 덮지 않게).
                RunUndo();
                try { script.AfterCommitFailure(); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
            int startGen = generation;
            var co = StartCoroutine(RestoreRoutine(gen, result));
            if (generation == startGen) routine = co; // 복원이 즉시 끝나 다음 연출이 시작됐으면 그 핸들을 덮지 않는다
        }

        IEnumerator RestoreRoutine(int gen, CutsceneResult result)
        {
            if (OwnsCurrentDialogue)
            {
                dialogueRunner.Interrupt();
                if (gen != generation) yield break;
            }
            dialogueToken = null;
            RunUndo();
            while (RecoveryInProgress)
            {
                yield return null;
                if (gen != generation) yield break;
            }
            if (fader != null && blackout != null && fader.Current == blackout)
            {
                restoreHandle = fader.ReleaseIfCurrent(blackout, Tuning.fadeInSeconds);
                while (restoreHandle != null && !restoreHandle.IsDone)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
                if (restoreHandle != null && restoreHandle.Status == FadeStatus.Cancelled && fader != null) fader.ReleaseIfCurrent(restoreHandle);
            }
            else if (fader != null && restoreHandle != null && fader.Current == restoreHandle && !restoreHandle.IsDone)
            {
                while (!restoreHandle.IsDone)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
            }
            if (noticeView != null && script != null) noticeView.HideAll(script);
            Finish(gen, result);
        }

        void RunUndo()
        {
            if (context == null) return;
            for (int i = context.undo.Count - 1; i >= 0; i--)
            {
                try { context.undo[i]?.Invoke(); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
            context.undo.Clear();
        }

        void Finish(int gen, CutsceneResult result)
        {
            if (gen != generation) return;
            generation++;
            routine = null;
            var finished = script;
            LastResult = result;
            State = StageCutsceneState.Idle;
            blackout = null;
            restoreHandle = null;
            script = null;
            context = null;
            var releaseToken = token;
            bool releaseSuspend = holdsSuspend, releaseGate = holdsGate;
            holdsSuspend = false;
            holdsGate = false;
            token = null;
            ReleaseCombatProtection(releaseToken); // 종료 처리기보다 먼저: 처리기가 바로 다음 연출을 시작해도 새 토큰과 섞이지 않는다
            try { finished?.Finished?.Invoke(result); }
            catch (Exception e) { Debug.LogException(e, this); }
            if (releaseSuspend && recovery != null) recovery.Resume(releaseToken);
            if (releaseGate && Gate != null) Gate.Unblock(releaseToken); // 마지막(Released 동기 재진입)
        }

        void ReleaseOwnershipLast()
        {
            var releaseToken = token;
            bool releaseSuspend = holdsSuspend, releaseGate = holdsGate;
            holdsSuspend = false;
            holdsGate = false;
            token = null;
            ReleaseCombatProtection(releaseToken);
            if (releaseSuspend && recovery != null) recovery.Resume(releaseToken);
            if (releaseGate && Gate != null) Gate.Unblock(releaseToken);
        }

        /// <summary>적 정지·피해 억제를 푼다(Q-118). 토큰별이라 다른 소유자의 정지·억제는 건드리지 않는다.</summary>
        void ReleaseCombatProtection(object releaseToken)
        {
            bool enemies = holdsEnemies, damage = holdsDamage;
            holdsEnemies = false;
            holdsDamage = false;
            if (releaseToken == null) return;
            if (enemies) EnemyActivity.Resume(releaseToken);
            if (damage && PlayerHealth != null) PlayerHealth.ReleaseDamageSuppression(releaseToken);
        }

        void Abort(string why)
        {
            if (!IsRunning) return;
            generation++;
            State = StageCutsceneState.Aborted;
            LastResult = CutsceneResult.Aborted;
            LastIssue = why;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            var dToken = dialogueToken;
            var ownBlackout = blackout;
            var ownRestore = restoreHandle;
            var aborted = script;
            dialogueToken = null;
            blackout = null;
            restoreHandle = null;
            if (dialogueRunner != null && dialogueRunner.IsPlaying && dToken != null && ReferenceEquals(dialogueRunner.GateToken, dToken)) dialogueRunner.Interrupt();
            RunUndo();
            if (fader != null)
            {
                if (ownRestore != null) fader.ReleaseIfCurrent(ownRestore);
                if (ownBlackout != null) fader.ReleaseIfCurrent(ownBlackout);
            }
            if (noticeView != null && aborted != null) noticeView.HideAll(aborted);
            script = null;
            context = null;
            ReleaseOwnershipLast();
        }
    }
}
