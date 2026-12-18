using System;
using System.Collections;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Interaction;
using AlicesLastHope.LockOn;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>토끼굴 진입 연출 상태(6단계, 진단·테스트용).</summary>
    public enum Chapter0RabbitHoleState
    {
        /// <summary>F 요청을 기다린다(대상이 켜져 있으면 안내가 보인다).</summary>
        Idle = 0,
        /// <summary>수락 때 진행 중이던 낙하 복구가 끝나기를 기다린다(방어용).</summary>
        WaitingInitialRecovery = 1,
        /// <summary>토끼굴 대사(RH-01·RH-02) 재생 중. RH-02 시작에 페이드 아웃을 건다.</summary>
        Dialogue = 2,
        /// <summary>대사 정상 종료 뒤 자기 암전(페이드 아웃)이 끝나기를 기다린다.</summary>
        WaitingBlackout = 3,
        /// <summary>완전 암전 유지(3초).</summary>
        Holding = 4,
        /// <summary>스테이지 전환을 요청했고 실제 씬 로드를 기다린다(6단계 임시: 초원 재시작, D-1).</summary>
        TransitionPending = 5,
        /// <summary>비정상 종료·전환 실패: 화면·입력을 되돌리는 중(D-4).</summary>
        Restoring = 6,
        /// <summary>비활성화·파괴로 중단됐다. 다시 켜지면 새 Idle로 시작한다(이전 연출은 재개하지 않음).</summary>
        Aborted = 7,
    }

    /// <summary>토끼굴 진입 연출 결과.</summary>
    public enum Chapter0RabbitHoleResult
    {
        None = 0,
        /// <summary>대사·암전·유지를 마치고 전환 요청이 받아들여졌다.</summary>
        TransitionRequested = 1,
        /// <summary>연출이 정상 유지되지 않았거나 전환이 실패해 화면·입력을 되돌렸다(재시도 가능).</summary>
        Abnormal = 2,
        /// <summary>비활성화·파괴로 중단됐다(콜백·진행 기록 없음).</summary>
        Aborted = 3,
    }

    /// <summary>
    /// 챕터 0 토끼굴 진입 연출(6단계, DD-034·DD-065·T-10): F 수락 → 입력 제한 → C0-RH-01(자동) → C0-RH-02(자동)와 동시에 페이드 아웃
    /// → 대사 종료·암전 완료 뒤 완전 암전 3초 → 스테이지 전환 요청(<see cref="Chapter0Director.RequestRabbitHoleTransition"/>).
    /// 6단계 임시 [D-1]: 전환은 같은 초원 스테이지 재시작이다. 7단계에서 거인의 방 로드로 교체한다.
    ///
    /// 구조는 <see cref="Chapter0Opening"/>을 따른다(세대 번호, 자기 핸들만 정리, 소유권 해제는 마지막 외부 호출). 오프닝 자체는 바꾸지 않는다.
    /// 소유권: 이 컴포넌트를 소유자로 GameplayInputGate.Block·FallRecovery.Suspend를 걸고, 자기 암전(blackout)·복원 페이드(restoreHandle)만 정리한다.
    /// 다른 소유자의 입력 제한·복구 중지·대사·화면은 건드리지 않는다.
    /// 자기 대사 식별: Play 직후의 <see cref="DialogueRunner.GateToken"/>(컷신 재생마다 새 객체). 같은 시퀀스 에셋이라는 이유로 남의 재생을 자기 것으로 보지 않는다.
    ///
    /// 대상 제어: 토끼굴 <see cref="Interactable"/>은 singleUse를 쓰지 않는다. 이 컴포넌트가 처리기(RequestHandler)를 등록한 뒤에만 대상을 켜고,
    /// 수락하면 끄고, 비정상 종료 뒤 같은 씬에서 유효하면 다시 켠다(D-4 재시도). 씬 기본값은 꺼짐(처리기 없는 대상은 수락하기 때문).
    /// 진행 기록: RabbitHoleEntered는 전환 요청 뒤 디렉터가 실제 씬 로드를 요청한 것(IsLoadRequested, 취소 불가)을 본 시점에만 한 번 기록한다.
    /// 로드 전 실패·취소는 값을 바꾸지 않는다(개발 도구로 이미 true인 값도 그대로).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0RabbitHoleEntry : MonoBehaviour
    {
        public const string DefaultFadeStartLineId = "C0-RH-02";

        [Tooltip("토끼굴 상호작용 대상(GameFlow/RabbitHoleInteraction).")]
        [SerializeField] Interactable interactable;
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("토끼굴 대사(C0-RABBITHOLE).")]
        [SerializeField] DialogueSequence sequence;
        [Tooltip("공통 화면 페이더(GameHud).")]
        [SerializeField] ScreenFader fader;
        [Tooltip("복원 페이드 인 시간. 비우면 기본값.")]
        [SerializeField] FadeTuning fadeTuning;
        [SerializeField] GameplayInputGate inputGate;
        [Tooltip("낙하 복구. 연출 동안 자동 복구를 멈춘다.")]
        [SerializeField] FallRecovery recovery;
        [Tooltip("수락 때 기존 락온을 해제한다.")]
        [SerializeField] PlayerLockOn lockOn;
        [SerializeField] Chapter0Director director;
        [Tooltip("이 줄이 시작될 때 페이드 아웃을 건다(비명 C0-RH-02, T-10).")]
        [SerializeField] string fadeStartLineId = DefaultFadeStartLineId;
        [Tooltip("RH-02 페이드 아웃 시간 s [임시 D-3].")]
        [SerializeField, Min(0f)] float fallFadeOutSeconds = 1f;
        [Tooltip("대사 종료·암전 완료 뒤 완전 암전 유지 시간 s(기획 \"3초 후\", unscaled).")]
        [SerializeField, Min(0f)] float blackoutHoldSeconds = 3f;

        FadeTuning runtimeTuning;
        int generation;        // 수락·종료·중단마다 바뀐다. 오래된 루틴·콜백·이벤트는 이 값으로 무시한다
        Coroutine routine;
        bool holdsGate, holdsSuspend;
        FadeHandle blackout;     // 자기 암전 요청(RH-02 시작)
        FadeHandle restoreHandle; // 비정상 종료 때 자기 복원 페이드 인
        object dialogueToken;    // 자기 대사 재생의 컷신 토큰
        bool inPlayCall;         // 자기 Play 호출 중(토큰 확보 전 줄 이벤트 식별용)
        bool dialogueEnded;
        DialogueEndReason dialogueEndReason;
        bool fadeStarted;
        int fadeLineIndex = -1;
        DialogueRunner subscribedRunner;
        Func<Interactable, bool> handler;

        public Chapter0RabbitHoleState State { get; private set; } = Chapter0RabbitHoleState.Idle;
        public Chapter0RabbitHoleResult Result { get; private set; } = Chapter0RabbitHoleResult.None;
        /// <summary>Abnormal·Aborted·거절 이유(진단용).</summary>
        public string LastIssue { get; private set; }
        /// <summary>수락부터 종료 처리까지(입력 제한·자동 복구 중지를 소유하는 동안). Idle·Aborted 제외.</summary>
        public bool IsRunning => State != Chapter0RabbitHoleState.Idle && State != Chapter0RabbitHoleState.Aborted;
        public bool HoldsInputBlock => holdsGate;
        public bool HoldsRecoverySuspend => holdsSuspend;
        /// <summary>자기 암전 요청(진단·테스트용). 없으면 null.</summary>
        public FadeHandle Blackout => blackout;
        /// <summary>비정상 종료 때의 자기 복원 페이드(진단·테스트용). 없으면 null.</summary>
        public FadeHandle RestoreHandle => restoreHandle;
        /// <summary>전환 요청 횟수(진단·테스트용).</summary>
        public int TransitionRequestCount { get; private set; }
        /// <summary>수락 횟수(진단·테스트용).</summary>
        public int BeginCount { get; private set; }
        public Interactable Target => interactable;
        public DialogueSequence Sequence => sequence;
        public float FallFadeOutSeconds { get => fallFadeOutSeconds; set => fallFadeOutSeconds = Mathf.Max(0f, value); }
        public float BlackoutHoldSeconds { get => blackoutHoldSeconds; set => blackoutHoldSeconds = Mathf.Max(0f, value); }
        public string FadeStartLineId => fadeStartLineId;
        public FadeTuning Tuning => fadeTuning != null ? fadeTuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = FadeTuning.CreateDefault());
        /// <summary>현재 재생 중인 대사가 이 연출의 재생인지.</summary>
        public bool OwnsCurrentDialogue => dialogueToken != null && dialogueRunner != null && dialogueRunner.IsPlaying && ReferenceEquals(dialogueRunner.GateToken, dialogueToken);
        /// <summary>테스트 전용 예외 주입: 수락 처리 중(소유권 획득 뒤, 코루틴 시작 전) 호출한다.</summary>
        internal Action AcceptFaultForTests;

        bool RecoveryInProgress => recovery != null && recovery.IsRecovering;
        bool DirectorLeaving => director != null && (director.IsRestarting || director.IsLoadRequested);

        internal void Configure(Interactable target, DialogueRunner runner, DialogueSequence rabbitHole, ScreenFader screenFader, FadeTuning tuning,
            GameplayInputGate gate, FallRecovery fallRecovery, PlayerLockOn playerLockOn, Chapter0Director stageDirector)
        {
            bool wasEnabled = isActiveAndEnabled;
            if (wasEnabled) Unregister();
            interactable = target;
            dialogueRunner = runner;
            sequence = rabbitHole;
            fader = screenFader;
            fadeTuning = tuning;
            inputGate = gate;
            recovery = fallRecovery;
            lockOn = playerLockOn;
            director = stageDirector;
            if (wasEnabled) Register();
        }

        void OnEnable()
        {
            if (State == Chapter0RabbitHoleState.Aborted)
            {
                // 이전 연출은 재개하지 않는다. 같은 씬에서 다시 켜졌으면 새 Idle로 F 요청을 다시 받는다.
                State = Chapter0RabbitHoleState.Idle;
            }
            Register();
        }

        void OnDisable()
        {
            Abort("rabbit hole entry disabled");
            Unregister();
        }

        void OnDestroy()
        {
            Abort("rabbit hole entry destroyed");
            Unregister();
        }

        void Register()
        {
            if (interactable == null) return;
            handler ??= TryBegin;
            interactable.RequestHandler = handler;
            if (State == Chapter0RabbitHoleState.Idle && CanOfferInteraction) interactable.SetInteractable(true);
        }

        void Unregister()
        {
            if (interactable == null) return;
            interactable.SetInteractable(false);
            if (handler != null && interactable.RequestHandler == handler) interactable.RequestHandler = null;
        }

        /// <summary>대상을 켜도 되는지: 참조가 있고 이 씬을 떠나는 중(로드 요청)이 아니다.</summary>
        bool CanOfferInteraction => isActiveAndEnabled && interactable != null && dialogueRunner != null && sequence != null && fader != null && inputGate != null
                                    && !(director != null && director.IsLoadRequested);

        /// <summary>
        /// 상호작용 요청 처리기(Interactable.RequestHandler). 동기·예외 안전: 받아들이면 입력 제한·복구 중지를 잡고 코루틴을 시작한 뒤 true.
        /// 거절이면 false(상태·튜토리얼·대상 불변). RabbitHoleEntered 값으로는 거절하지 않는다(Ctrl+F9 개발 설정과 충돌).
        /// </summary>
        public bool TryBegin(Interactable target)
        {
            string refuse =
                State != Chapter0RabbitHoleState.Idle ? "not idle (" + State + ")" :
                !isActiveAndEnabled ? "inactive" :
                director == null ? "no director" :
                !director.isActiveAndEnabled ? "director inactive" :
                !director.HasGameplayStarted ? "gameplay not started" :
                DirectorLeaving ? "director restarting or loading" :
                dialogueRunner == null ? "no DialogueRunner" :
                sequence == null ? "no sequence" :
                fader == null ? "no ScreenFader" :
                inputGate == null ? "no GameplayInputGate" : null;
            if (refuse != null)
            {
                LastIssue = "request refused: " + refuse;
                return false;
            }

            int gen = ++generation;
            try
            {
                State = Chapter0RabbitHoleState.Dialogue;
                Result = Chapter0RabbitHoleResult.None;
                LastIssue = null;
                fadeStarted = false;
                blackout = null;
                restoreHandle = null;
                dialogueToken = null;
                interactable.SetInteractable(false);

                if (recovery != null)
                {
                    recovery.Suspend(this);
                    holdsSuspend = recovery.IsSuspendedBy(this);
                }
                // Block은 BlockStarted를 동기 호출한다. 그 처리기가 이 연출을 끄면 Abort가 이 제한을 풀 수 있도록 호출 전에 소유 표시를 켜고, 뒤에 실제 상태와 맞춘다.
                holdsGate = true;
                inputGate.Block(this);
                if (SupersededDuringAccept(gen)) return false;
                holdsGate = inputGate.IsBlockedBy(this);

                if (lockOn != null && lockOn.IsLocked)
                {
                    lockOn.ReleaseLock(LockOnReleaseReason.Blocked); // LockReleased 처리기를 동기 호출한다
                    if (SupersededDuringAccept(gen)) return false;
                }

                // 숲 대사(게임플레이) 등 재생 중인 게임플레이 대사는 즉시 끝낸다(DD-037). 컷신 대사는 게이트 때문에 여기 올 수 없다.
                if (dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Gameplay)
                {
                    dialogueRunner.Interrupt(); // SequenceEnded·onEnded·게이트 이벤트를 동기 호출한다
                    if (SupersededDuringAccept(gen)) return false;
                }

                AcceptFaultForTests?.Invoke();
                BeginCount++;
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

        /// <summary>수락 중 동기 처리기가 이 연출을 끄거나 디렉터가 재시작·로드를 시작했는지. 그렇다면 자기 소유권을 정리했고 true.</summary>
        bool SupersededDuringAccept(int gen)
        {
            if (gen != generation) return true; // 처리기 안에서 이미 중단(Abort)됐다
            if (!isActiveAndEnabled)
            {
                Abort("rabbit hole entry became inactive while accepting");
                return true;
            }
            if (DirectorLeaving || director == null || !director.isActiveAndEnabled)
            {
                RollbackAccept(gen, "director started restarting or became inactive while accepting");
                return true;
            }
            return false;
        }

        /// <summary>수락을 되돌린다(Idle, 자기 소유권만 해제, 유효하면 대상 다시 켬). 진행 기록은 바꾸지 않는다.</summary>
        void RollbackAccept(int gen, string issue)
        {
            if (gen != generation) return;
            generation++;
            LastIssue = issue;
            Debug.LogWarning("[Chapter0RabbitHoleEntry] " + issue, this);
            if (routine != null) StopCoroutine(routine);
            routine = null;
            State = Chapter0RabbitHoleState.Idle;
            Result = Chapter0RabbitHoleResult.None;
            ReleaseOwnershipLast(true);
        }

        IEnumerator Run(int gen)
        {
            yield return null; // 대사 시작은 상호작용 실행 호출 스택 밖에서
            if (gen != generation) yield break;
            string issue = null;

            // 1. 방어용: 진행 중인 복구가 끝나기를 기다린다(복구의 페이드는 건드리지 않음).
            if (RecoveryInProgress)
            {
                State = Chapter0RabbitHoleState.WaitingInitialRecovery;
                while (RecoveryInProgress)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
            }

            // 2. 대사.
            State = Chapter0RabbitHoleState.Dialogue;
            fadeLineIndex = FindLineIndex(fadeStartLineId);
            if (fadeLineIndex < 0)
            {
                Restore(gen, $"fade start line '{fadeStartLineId}' is not in the rabbit hole sequence");
                yield break;
            }
            dialogueEnded = false;
            dialogueEndReason = DialogueEndReason.None;
            fadeStarted = false;
            SubscribeLines();
            bool played;
            inPlayCall = true;
            try
            {
                played = dialogueRunner != null && dialogueRunner.Play(sequence, DialoguePlayMode.Cutscene, reason => OnDialogueEnded(gen, reason));
            }
            finally { inPlayCall = false; }
            if (gen != generation) yield break; // 시작 이벤트 처리기 등이 연출을 중단했다
            if (!played)
            {
                issue = "dialogue Play was rejected: " + (dialogueRunner != null ? dialogueRunner.LastError : "no DialogueRunner");
            }
            else if (!dialogueEnded && dialogueRunner.CurrentSequence == sequence && dialogueRunner.CurrentMode == DialoguePlayMode.Cutscene)
            {
                dialogueToken = dialogueRunner.GateToken;
                if (!OwnsCurrentDialogue) issue = "dialogue playback was replaced as it started";
            }
            else if (!dialogueEnded)
            {
                issue = "dialogue playback was replaced as it started";
            }
            while (issue == null && !dialogueEnded)
            {
                yield return null;
                if (gen != generation) yield break;
                if (dialogueEnded) break;
                if (RecoveryInProgress)
                {
                    issue = "fall recovery started during the rabbit hole sequence (external RequestRecovery)";
                    break;
                }
                if (!OwnsCurrentDialogue)
                {
                    issue = dialogueRunner == null ? "DialogueRunner was destroyed" : !dialogueRunner.isActiveAndEnabled ? "DialogueRunner was disabled" : "dialogue playback is no longer the rabbit hole's";
                    break;
                }
                if (!fadeStarted && dialogueRunner.LineIndex >= fadeLineIndex) StartBlackout(gen); // 줄 이벤트를 놓친 경우의 보조 확인
                if (fadeStarted && BlackoutLost) { issue = "blackout was " + DescribeBlackoutLoss() + " during the dialogue"; break; }
            }
            UnsubscribeLines();
            if (issue == null && dialogueEndReason != DialogueEndReason.Completed) issue = "dialogue ended with " + dialogueEndReason + " (interrupted or replaced)";
            if (issue == null && !fadeStarted) issue = "the blackout did not start with " + fadeStartLineId;
            if (issue != null)
            {
                Restore(gen, issue);
                yield break;
            }
            dialogueToken = null;

            // 3. 자기 암전이 끝나기를 기다린다.
            State = Chapter0RabbitHoleState.WaitingBlackout;
            while (blackout != null && !blackout.IsDone)
            {
                yield return null;
                if (gen != generation) yield break;
                if (RecoveryInProgress) { issue = "fall recovery started while fading out"; break; }
            }
            if (issue == null && (blackout == null || blackout.Status != FadeStatus.Completed || BlackoutLost))
                issue = "blackout was " + DescribeBlackoutLoss();
            if (issue != null)
            {
                Restore(gen, issue);
                yield break;
            }

            // 4. 완전 암전 유지(대사 정상 종료와 페이드 완료가 모두 끝난 뒤부터 unscaled 시간으로 센다).
            State = Chapter0RabbitHoleState.Holding;
            float holdStart = Time.unscaledTime;
            while (true)
            {
                if (BlackoutLost) { issue = "blackout was " + DescribeBlackoutLoss() + " while holding"; break; }
                if (RecoveryInProgress) { issue = "fall recovery started while holding the blackout"; break; }
                if (Time.unscaledTime - holdStart >= blackoutHoldSeconds) break;
                yield return null;
                if (gen != generation) yield break;
            }
            if (issue != null)
            {
                Restore(gen, issue);
                yield break;
            }

            // 5. 전환 요청(6단계 임시: 같은 초원 재시작, D-1). 게이트·복구 중지·암전은 계속 유지한다.
            State = Chapter0RabbitHoleState.TransitionPending;
            TransitionRequestCount++;
            bool accepted = director != null && director.isActiveAndEnabled && director.RequestRabbitHoleTransition();
            if (gen != generation) yield break; // 전환 요청 처리기가 이 연출을 껐다
            if (!accepted)
            {
                Restore(gen, "transition request was refused" + (director != null && director.LastRestartError != null ? ": " + director.LastRestartError : ""));
                yield break;
            }
            Result = Chapter0RabbitHoleResult.TransitionRequested;
            bool recorded = false;
            while (true)
            {
                if (director == null || !(director.IsRestarting || director.IsLoadRequested))
                {
                    // 실제 로드 전에 재시작이 실패·취소됐다(R-7). 진행 기록은 바꾸지 않는다.
                    issue = "restart failed or was cancelled before loading" + (director != null && director.LastRestartError != null ? ": " + director.LastRestartError : "");
                    break;
                }
                if (!recorded && director.IsLoadRequested)
                {
                    recorded = true;
                    director.Progress.MarkRabbitHoleEntered(); // 로드 요청 수락(취소 불가) 시점에 한 번
                }
                yield return null;
                if (gen != generation) yield break; // 씬 언로드(OnDisable·OnDestroy)가 조용히 정리한다
            }
            Restore(gen, issue);
        }

        int FindLineIndex(string id)
        {
            if (sequence == null || sequence.lines == null) return -1;
            for (int i = 0; i < sequence.lines.Count; i++)
                if (sequence.lines[i] != null && sequence.lines[i].id == id) return i;
            return -1;
        }

        // 페이더 비활성화는 완료된 암전의 상태를 바꾸지 않고 알파만 0으로 만든다(ScreenFader.OnDisable). 그래서 활성 여부도 함께 본다.
        bool BlackoutLost => fader == null || !fader.isActiveAndEnabled || blackout == null || fader.Current != blackout
                             || blackout.Status == FadeStatus.Replaced || blackout.Status == FadeStatus.Cancelled;

        string DescribeBlackoutLoss() =>
            fader == null ? "lost (no ScreenFader)" :
            !fader.isActiveAndEnabled ? "lost (ScreenFader inactive)" :
            blackout == null ? "never started" :
            blackout.Status == FadeStatus.Cancelled ? "cancelled" :
            blackout.Status == FadeStatus.Replaced || fader.Current != blackout ? "replaced by another screen owner" :
            blackout.Status.ToString();

        void SubscribeLines()
        {
            UnsubscribeLines();
            if (dialogueRunner == null) return;
            subscribedRunner = dialogueRunner;
            subscribedRunner.LineStarted += OnLineStarted;
        }

        void UnsubscribeLines()
        {
            if (subscribedRunner != null) subscribedRunner.LineStarted -= OnLineStarted;
            subscribedRunner = null;
        }

        /// <summary>RH-02 첫 시작에 자기 암전을 건다. 이 연출의 현재 세대·자기 대사·해당 시퀀스·줄 ID가 모두 맞을 때만.</summary>
        void OnLineStarted(DialogueSequence seq, int index)
        {
            if (State != Chapter0RabbitHoleState.Dialogue || fadeStarted || seq != sequence || index != fadeLineIndex) return;
            bool mine = dialogueToken != null ? OwnsCurrentDialogue : inPlayCall && dialogueRunner != null && dialogueRunner.CurrentSequence == sequence;
            if (!mine) return;
            var line = sequence.lines[index];
            if (line == null || line.id != fadeStartLineId) return;
            StartBlackout(generation);
        }

        void StartBlackout(int gen)
        {
            if (gen != generation || fadeStarted || State != Chapter0RabbitHoleState.Dialogue) return;
            if (RecoveryInProgress) return; // 외부 복구가 화면을 맡고 있다. 덮어쓰지 않고 대사 루프가 비정상 종료한다
            if (fader == null) return;
            fadeStarted = true;
            blackout = fader.FadeOut(fallFadeOutSeconds);
        }

        void OnDialogueEnded(int gen, DialogueEndReason reason)
        {
            if (gen != generation || dialogueEnded) return; // 오래된 요청·중복 종료 무시
            dialogueEnded = true;
            dialogueEndReason = reason;
        }

        /// <summary>
        /// 비정상 종료·전환 실패 복원(D-4): 자기 대사 중단 → 진행 중인 복구 종료 대기 → 자기 암전이 아직 현재면 페이드 인 → 소유권 해제 → 유효하면 Idle·대상 재활성.
        /// 다른 소유자의 입력 제한·복구 중지·대사·화면은 건드리지 않는다. 진행 기록(RabbitHoleEntered)은 바꾸지 않는다.
        /// </summary>
        void Restore(int gen, string issue)
        {
            if (gen != generation) return;
            UnsubscribeLines();
            State = Chapter0RabbitHoleState.Restoring;
            Result = Chapter0RabbitHoleResult.Abnormal;
            LastIssue = issue;
            Debug.LogWarning("[Chapter0RabbitHoleEntry] Ended abnormally: " + issue + ". Restoring screen and input; the rabbit hole can be retried.", this);
            routine = StartCoroutine(RestoreRoutine(gen));
        }

        IEnumerator RestoreRoutine(int gen)
        {
            // 1. 자기 대사가 아직 재생 중이면 중단한다(콜백은 아래 세대 비교로 무시된다).
            if (OwnsCurrentDialogue)
            {
                dialogueRunner.Interrupt();
                if (gen != generation) yield break;
            }
            dialogueToken = null;

            // 2. 진행 중인 복구가 끝나기를 기다린다(복구 화면은 복구가 정리한다).
            while (RecoveryInProgress)
            {
                yield return null;
                if (gen != generation) yield break;
            }

            // 3. 자기 암전이 아직 화면을 맡고 있으면 페이드 인으로 되돌린다.
            if (fader != null && blackout != null && fader.Current == blackout)
            {
                restoreHandle = fader.ReleaseIfCurrent(blackout, Tuning.fadeInSeconds);
                while (restoreHandle != null && !restoreHandle.IsDone)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
                // 취소됐는데 아직 현재 요청이면 검은 화면이 남지 않게 즉시 투명하게 한다. 대체됐으면 새 소유자의 화면을 유지한다.
                if (restoreHandle != null && restoreHandle.Status == FadeStatus.Cancelled && fader != null) fader.ReleaseIfCurrent(restoreHandle);
                while (RecoveryInProgress)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
            }

            // 4. 상태·진단을 먼저 정리하고, 소유권 해제는 마지막 외부 호출로 한다(Released 동기 재진입).
            generation++;
            routine = null;
            blackout = null;
            restoreHandle = null;
            State = Chapter0RabbitHoleState.Idle;
            ReleaseOwnershipLast(true);
        }

        /// <summary>
        /// 자기 소유권 해제(복구 중지 → 입력 제한 순서, 입력 제한 해제가 마지막). reoffer면 유효할 때 대상을 다시 켠다(외부 호출 전에).
        /// 해제 중 동기 처리기가 새 시도를 시작해도 이 메서드는 이후 상태를 건드리지 않는다.
        /// </summary>
        void ReleaseOwnershipLast(bool reoffer)
        {
            bool releaseSuspend = holdsSuspend, releaseGate = holdsGate;
            holdsSuspend = false;
            holdsGate = false;
            if (reoffer && State == Chapter0RabbitHoleState.Idle && CanOfferInteraction) interactable.SetInteractable(true);
            if (releaseSuspend && recovery != null) recovery.Resume(this);
            if (releaseGate && inputGate != null) inputGate.Unblock(this);
        }

        /// <summary>
        /// 생명주기 중단(OnDisable·OnDestroy): 상태를 먼저 Aborted로 바꾸고 세대를 올린 뒤 자기 루틴·대사·페이드 핸들·소유권만 정리한다.
        /// 디렉터 콜백·진행 기록은 하지 않는다. 여러 번 불러도 안전하고, 다시 켜져도 이전 연출을 재개하지 않는다.
        /// </summary>
        void Abort(string why)
        {
            if (!IsRunning) return;
            generation++;
            State = Chapter0RabbitHoleState.Aborted;
            Result = Chapter0RabbitHoleResult.Aborted;
            LastIssue = why;
            if (interactable != null) interactable.SetInteractable(false);
            UnsubscribeLines();
            if (routine != null) StopCoroutine(routine);
            routine = null;
            // 소유 참조를 먼저 분리한 뒤 외부 호출을 한다.
            var token = dialogueToken;
            bool startingMine = inPlayCall && dialogueRunner != null && dialogueRunner.CurrentSequence == sequence;
            var ownBlackout = blackout;
            var ownRestore = restoreHandle;
            dialogueToken = null;
            blackout = null;
            restoreHandle = null;
            if (dialogueRunner != null && dialogueRunner.IsPlaying && (token != null ? ReferenceEquals(dialogueRunner.GateToken, token) : startingMine))
                dialogueRunner.Interrupt(); // 콜백은 세대가 바뀌어 무시된다
            if (fader != null)
            {
                if (ownRestore != null) fader.ReleaseIfCurrent(ownRestore);
                if (ownBlackout != null) fader.ReleaseIfCurrent(ownBlackout);
            }
            ReleaseOwnershipLast(false);
        }
    }
}
