using System;
using System.Collections;
using AlicesLastHope.Dialogue;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>오프닝 진행 상태(진단·테스트용).</summary>
    public enum Chapter0OpeningState
    {
        /// <summary>준비 전. 오프닝을 보지 않는 시작(Direct)이면 계속 이 상태다.</summary>
        Idle = 0,
        /// <summary>암전·입력 제한·자동 복구 중지를 걸었고 시작을 기다린다.</summary>
        Prepared = 1,
        /// <summary>시작 때 이미 진행 중이던 낙하 복구가 끝나기를 기다린다(Q-067 A안).</summary>
        WaitingInitialRecovery = 2,
        /// <summary>대사 재생 중.</summary>
        Dialogue = 3,
        /// <summary>대사 뒤(또는 대사 중 외부 복구 뒤) 진행 중인 낙하 복구가 끝나기를 기다린다.</summary>
        WaitingRecovery = 4,
        /// <summary>게임 화면으로 페이드 인 중.</summary>
        FadingIn = 5,
        /// <summary>끝났다(결과는 <see cref="Chapter0OpeningResult.Completed"/> 또는 <see cref="Chapter0OpeningResult.Abnormal"/>).</summary>
        Completed = 6,
        /// <summary>비활성화·파괴·씬 언로드로 중단됐다. 다시 켜져도 재개하지 않는다.</summary>
        Aborted = 7,
    }

    /// <summary>오프닝 종료 결과.</summary>
    public enum Chapter0OpeningResult
    {
        None = 0,
        /// <summary>대사 정상 완료 + 자기 암전에서 정상 페이드 인 완료.</summary>
        Completed = 1,
        /// <summary>연출이 정상 유지되지 않았지만 입력 제한·자동 복구 중지를 안전하게 풀고 끝났다(시청 기록 대상 아님).</summary>
        Abnormal = 2,
        /// <summary>비활성화·파괴로 중단됐다(게임플레이 시작·시청 기록 없음).</summary>
        Aborted = 3,
    }

    /// <summary>
    /// 챕터 0 임시 오프닝(3단계, DD-048·DD-051): 검은 화면 → 오프닝 대사 19줄(기존 대사 UI) → 페이드 인 → 게임플레이.
    /// 오프닝 자체의 수명 주기·연출·소유권만 맡는다. 세션 시청 기록·시작 경로 선택·재시작·GameplayStarted는 <see cref="Chapter0Director"/>가 맡는다.
    /// 정식 컷신(Timeline)으로 바꿀 때 이 컴포넌트만 교체하면 되도록 디렉터와의 계약은 Prepare·Begin·종료 콜백뿐이다.
    ///
    /// 소유권: 이 컴포넌트를 소유자로 GameplayInputGate.Block·FallRecovery.Suspend를 걸고, 자기 암전 핸들(FadeHandle)만 정리한다.
    /// 다른 소유자의 입력 제한·복구 중지·화면(다른 페이드 요청)은 건드리지 않는다. 대사는 DialogueRunner.Play(Cutscene)로 재생하고
    /// 대사 실행기의 입력 처리·타이핑·자동 진행·UI는 다시 구현하지 않는다.
    /// 자기 대사 재생 식별: Play가 돌려준 직후의 <see cref="DialogueRunner.GateToken"/>(컷신 재생마다 새로 만드는 객체)로 판단한다.
    /// 같은 DialogueSequence 에셋이라는 이유만으로 다른 재생을 자기 재생으로 보지 않는다.
    ///
    /// 낙하 복구(Q-067 A안): 시작 때 복구가 진행 중이면 중지·입력 제한 소유권만 먼저 잡고, 복구의 페이드를 덮어쓰지 않은 채
    /// 복구가 끝난 뒤 암전하고 대사를 시작한다. 대사 중 외부 RequestRecovery(중지를 무시)가 일어나면 자기 대사를 중단하고 복구 종료를 기다린 뒤
    /// Abnormal로 끝낸다. 복구 종료 판단은 IsRecovering과 객체 수명이다(isActiveAndEnabled만으로 판단하지 않음: 꺼진 FallRecovery도 외부 요청으로 복구할 수 있다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0Opening : MonoBehaviour
    {
        [Tooltip("오프닝 대사를 재생할 실행기.")]
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("실제 오프닝 대사(C0-OPENING).")]
        [SerializeField] DialogueSequence sequence;
        [Tooltip("공통 화면 페이더(GameHud).")]
        [SerializeField] ScreenFader fader;
        [Tooltip("페이드 시간(임시 Q-066). 비우면 기본값.")]
        [SerializeField] FadeTuning fadeTuning;
        [Tooltip("게임플레이 입력 제한(플레이어).")]
        [SerializeField] GameplayInputGate inputGate;
        [Tooltip("낙하 복구. 오프닝 동안 자동 복구를 멈춘다.")]
        [SerializeField] FallRecovery recovery;
        [Tooltip("페이드 인 직전 등 뒤 시점으로 맞출 카메라.")]
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PlayerController player;
        [Tooltip("준비 때 기존 락온을 해제한다.")]
        [SerializeField] PlayerLockOn lockOn;
        [Tooltip("켜면 준비된 암전에서 먼저 페이드 인한 뒤 컷신 대사를 재생하고, 대사가 끝나면 게임플레이를 시작한다(7단계 거인의 방 도착, U-12 임시 연출). 끄면 기존 오프닝(대사 뒤 페이드 인).")]
        [SerializeField] bool fadeInBeforeDialogue;
        [Tooltip("시작(Begin) 직후 재생할 효과음(착지음 연결 지점). 비우면 무시한다.")]
        [SerializeField] AudioClip landingClip;
        [Tooltip("효과음 재생용 2D AudioSource. 비우면 효과음을 재생하지 않는다.")]
        [SerializeField] AudioSource sfxSource;

        FadeTuning runtimeTuning;
        int generation; // 준비·종료·중단마다 바뀐다. 오래된 루틴·콜백은 이 값으로 무시한다
        Coroutine routine;
        Action<Chapter0OpeningResult> onFinished;
        bool holdsGate, holdsSuspend;
        FadeHandle blackout; // 자기 암전 요청
        FadeHandle fadeIn;   // 자기 페이드 인 요청
        object dialogueToken; // 자기 대사 재생의 컷신 토큰(식별용)
        string fadeIssue;     // FadeInPhase 결과(null = 정상)
        bool dialogueEnded;
        DialogueEndReason dialogueEndReason;

        public Chapter0OpeningState State { get; private set; } = Chapter0OpeningState.Idle;
        public Chapter0OpeningResult Result { get; private set; } = Chapter0OpeningResult.None;
        /// <summary>Abnormal·Aborted 이유(진단용). 정상이면 null.</summary>
        public string LastIssue { get; private set; }
        /// <summary>준비부터 종료 처리까지(입력 제한·자동 복구 중지를 소유하는 동안).</summary>
        public bool IsRunning => State >= Chapter0OpeningState.Prepared && State <= Chapter0OpeningState.FadingIn;
        public bool HoldsInputBlock => holdsGate;
        public bool HoldsRecoverySuspend => holdsSuspend;
        /// <summary>자기 암전 요청(진단·테스트용). 없으면 null.</summary>
        public FadeHandle Blackout => blackout;
        /// <summary>자기 페이드 인 요청(진단·테스트용). 없으면 null.</summary>
        public FadeHandle FadeInHandle => fadeIn;
        public DialogueSequence Sequence => sequence;
        public bool FadeInBeforeDialogue => fadeInBeforeDialogue;

        /// <summary>도착 연출: 페이드 인 전에 완전 암전으로 유지하는 프레임 수 [임시, Q-085].</summary>
        public const int ArrivalBlackHoldFrames = 2;
        public AudioClip LandingClip => landingClip;
        /// <summary>Begin에서 착지 효과음 재생을 시작했는지(진단·테스트용).</summary>
        public bool LandingClipPlayed { get; private set; }
        public DialogueRunner Runner => dialogueRunner;
        public ScreenFader Fader => fader;
        public FadeTuning Tuning => fadeTuning != null ? fadeTuning : runtimeTuning != null ? runtimeTuning : (runtimeTuning = FadeTuning.CreateDefault());
        /// <summary>현재 재생 중인 대사가 이 오프닝의 재생인지.</summary>
        public bool OwnsCurrentDialogue => dialogueToken != null && RunnerAlive && dialogueRunner.IsPlaying && ReferenceEquals(dialogueRunner.GateToken, dialogueToken);

        bool RunnerAlive => dialogueRunner != null;
        bool RecoveryInProgress => recovery != null && recovery.IsRecovering;

        internal void Configure(DialogueRunner runner, DialogueSequence opening, ScreenFader screenFader, FadeTuning tuning, GameplayInputGate gate,
            FallRecovery fallRecovery, PlayerCameraController cameraController, PlayerController playerController, PlayerLockOn playerLockOn)
        {
            dialogueRunner = runner;
            sequence = opening;
            fader = screenFader;
            fadeTuning = tuning;
            inputGate = gate;
            recovery = fallRecovery;
            playerCamera = cameraController;
            player = playerController;
            lockOn = playerLockOn;
        }

        /// <summary>도착 연출 설정(7단계, 테스트·수동 구성용. 빌더는 직렬화 값으로 연결).</summary>
        internal void ConfigureArrival(bool fadeInFirst, AudioClip landing, AudioSource source)
        {
            fadeInBeforeDialogue = fadeInFirst;
            landingClip = landing;
            sfxSource = source;
        }

        /// <summary>
        /// 오프닝을 준비한다(디렉터의 Awake에서, 첫 렌더링 전에): 자동 복구 중지 → 입력 제한 → 기존 락온 해제 → 복구 중이 아니면 즉시 암전.
        /// 복구가 진행 중이면 그 복구의 페이드를 덮어쓰지 않고 암전은 복구가 끝난 뒤(Begin 이후) 건다. Idle일 때만 받아들인다(한 번만).
        /// 입력 제한(게이트 BlockStarted)·락온 해제(LockReleased)는 처리기를 동기 호출한다. 처리기가 이 오프닝을 끄면(Aborted) 준비를 멈추고 false:
        /// 암전·대사·소유권 획득 없이, Abort가 이미 이 오프닝의 소유권만 정리했다. 디렉터는 상태 Aborted를 보고 게임플레이를 시작하지 않는다.
        /// </summary>
        public bool Prepare()
        {
            if (State != Chapter0OpeningState.Idle) return false;
            if (!isActiveAndEnabled)
            {
                LastIssue = "Prepare ignored: opening component is inactive";
                Debug.LogWarning("[Chapter0Opening] " + LastIssue, this);
                return false;
            }
            int gen = ++generation;
            State = Chapter0OpeningState.Prepared;
            Result = Chapter0OpeningResult.None;
            LastIssue = null;
            if (recovery != null) holdsSuspend = recovery.Suspend(this) || recovery.IsSuspendedBy(this);
            if (inputGate != null)
            {
                // Block은 소유자를 등록한 뒤 BlockStarted를 동기 호출한다. 그 처리기가 이 오프닝을 끄면 Abort가 이 제한을 풀 수 있도록
                // 호출 전에 소유 표시를 켜고, 호출 뒤 실제 상태와 맞춘다.
                holdsGate = true;
                inputGate.Block(this);
                if (AbortedDuringPrepare(gen)) return false;
                holdsGate = inputGate.IsBlockedBy(this);
            }
            if (lockOn != null && lockOn.IsLocked)
            {
                lockOn.ReleaseLock(LockOnReleaseReason.Blocked); // LockReleased 처리기를 동기 호출한다
                if (AbortedDuringPrepare(gen)) return false;
            }
            if (!RecoveryInProgress) TryBlackout();
            return true;
        }

        /// <summary>Prepare 도중 동기 처리기가 이 준비를 끝냈는지. 꺼졌는데 아직 중단되지 않았으면 여기서 중단해 소유권을 정리한다.</summary>
        bool AbortedDuringPrepare(int gen)
        {
            if (gen == generation && State == Chapter0OpeningState.Prepared && isActiveAndEnabled) return false;
            if (gen == generation) Abort("opening became inactive during prepare");
            return true;
        }

        /// <summary>
        /// 준비된 오프닝을 시작한다(디렉터의 Start에서, 대사 실행기 초기화 이후). 종료 콜백은 Completed·Abnormal일 때 한 번 호출되고,
        /// 중단(Aborted)에는 호출되지 않는다. Prepared가 아니면 false.
        /// </summary>
        public bool Begin(Action<Chapter0OpeningResult> finished)
        {
            if (State != Chapter0OpeningState.Prepared || !isActiveAndEnabled) return false;
            onFinished = finished;
            routine = StartCoroutine(Run(generation));
            PlayLandingClip();
            return true;
        }

        bool TryBlackout()
        {
            if (fader == null)
            {
                LastIssue = "no ScreenFader assigned";
                return false;
            }
            var handle = fader.SetAlpha(1f);
            if (handle.Status != FadeStatus.Completed)
            {
                LastIssue = $"blackout request was {handle.Status} (fader active={fader.isActiveAndEnabled})";
                return false;
            }
            blackout = handle;
            return true;
        }

        void PlayLandingClip()
        {
            if (landingClip == null || sfxSource == null) return;
            try { sfxSource.PlayOneShot(landingClip); LandingClipPlayed = true; }
            catch (Exception e) { Debug.LogException(e, this); } // 효과음 실패는 연출 진행을 막지 않는다
        }

        bool BlackoutIsCurrent => fader != null && blackout != null && fader.Current == blackout;

        IEnumerator Run(int gen)
        {
            string issue = null;

            // 1. 시작 때 진행 중이던 복구가 끝나기를 기다린다(Q-067 A안). 복구의 페이드는 건드리지 않는다.
            if (RecoveryInProgress)
            {
                State = Chapter0OpeningState.WaitingInitialRecovery;
                while (RecoveryInProgress) yield return null;
                if (gen != generation) yield break;
            }

            // 2. 자기 암전(정상 최초 로드에서는 Prepare에서 이미 걸었다).
            //    Prepare 때 페이더가 아직 켜지기 전이었으면 여기서 다시 건다(Start는 첫 렌더링 전이다).
            if (blackout == null)
            {
                if (!TryBlackout())
                {
                    Debug.LogWarning("[Chapter0Opening] Initial blackout failed: " + LastIssue + ". Ending the opening as Abnormal without dialogue.", this);
                    Finish(gen, Chapter0OpeningResult.Abnormal, "initial blackout failed: " + LastIssue);
                    yield break;
                }
                LastIssue = null;
            }

            // 2-1. 도착 연출(fadeInBeforeDialogue): 대사 전에 게임 화면으로 페이드 인한다. 실패하면 대사 없이 Abnormal.
            if (fadeInBeforeDialogue)
            {
                // 씬 로드 직후 첫 프레임은 unscaledDeltaTime이 커서(로드 지연) 페이드가 한 번에 건너뛸 수 있다.
                // 완전 암전 프레임을 보여 준 뒤 시작한다 [임시, Q-085: 착지 사운드 길이에 맞춘 암전 유지 시간 미정].
                for (int i = 0; i < ArrivalBlackHoldFrames; i++)
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
                yield return FadeInPhase(gen);
                if (gen != generation) yield break;
                if (fadeIssue != null)
                {
                    Finish(gen, Chapter0OpeningResult.Abnormal, fadeIssue);
                    yield break;
                }
            }

            // 3. 대사.
            State = Chapter0OpeningState.Dialogue;
            dialogueEnded = false;
            dialogueEndReason = DialogueEndReason.None;
            bool played = RunnerAlive && sequence != null && dialogueRunner.Play(sequence, DialoguePlayMode.Cutscene, reason => OnDialogueEnded(gen, reason));
            if (gen != generation) yield break; // 시작 이벤트 처리기 등이 오프닝을 중단시켰다
            if (!played)
            {
                issue = "dialogue Play was rejected: " + (RunnerAlive ? dialogueRunner.LastError : "no DialogueRunner") + (sequence == null ? " (no sequence)" : "");
            }
            else if (!dialogueEnded)
            {
                dialogueToken = dialogueRunner.GateToken;
                if (!OwnsCurrentDialogue) issue = "dialogue playback was replaced as it started";
            }
            while (issue == null && !dialogueEnded)
            {
                yield return null;
                if (gen != generation) yield break;
                if (dialogueEnded) break;
                if (RecoveryInProgress)
                {
                    issue = "fall recovery started during the opening (external RequestRecovery)";
                    if (OwnsCurrentDialogue) dialogueRunner.Interrupt();
                    if (gen != generation) yield break;
                }
                else if (!OwnsCurrentDialogue && !dialogueEnded)
                {
                    // 종료 이벤트 없이 끝나는 경로(실행기 비활성화·파괴·Shutdown) 또는 교체 감시.
                    issue = !RunnerAlive ? "DialogueRunner was destroyed" : !dialogueRunner.isActiveAndEnabled ? "DialogueRunner was disabled" : "dialogue playback is no longer the opening's";
                }
            }
            dialogueToken = null;
            if (issue == null && dialogueEndReason != DialogueEndReason.Completed)
                issue = "dialogue ended with " + dialogueEndReason + " (interrupted or replaced)";

            // 4. 진행 중인 복구가 끝나기를 기다린다(복구 종료 전에는 게임플레이를 시작하지 않는다).
            if (RecoveryInProgress)
            {
                State = Chapter0OpeningState.WaitingRecovery;
                while (RecoveryInProgress) yield return null;
                if (gen != generation) yield break;
            }

            // 5. 기존 오프닝: 대사 뒤 페이드 인(도착 연출은 이미 2-1에서 했다).
            if (!fadeInBeforeDialogue)
            {
                yield return FadeInPhase(gen);
                if (gen != generation) yield break;
                issue ??= fadeIssue;
            }

            Finish(gen, issue == null ? Chapter0OpeningResult.Completed : Chapter0OpeningResult.Abnormal, issue);
        }

        /// <summary>
        /// 등 뒤 시점으로 맞추고, 자기 암전이 아직 화면을 맡고 있을 때만 페이드 인한다. 결과는 fadeIssue(정상 null).
        /// 세대가 바뀌면(중단) 그냥 끝나므로 호출한 쪽이 세대를 다시 확인한다.
        /// </summary>
        IEnumerator FadeInPhase(int gen)
        {
            fadeIssue = null;
            State = Chapter0OpeningState.FadingIn;
            if (playerCamera != null && player != null) playerCamera.SnapBehind(player.FacingYaw);
            if (BlackoutIsCurrent)
            {
                fadeIn = fader.FadeIn(Tuning.fadeInSeconds);
                while (!fadeIn.IsDone) // 완료·대체·취소 중 하나로 반드시 끝난다
                {
                    yield return null;
                    if (gen != generation) yield break;
                }
                if (fadeIn.Status == FadeStatus.Replaced)
                {
                    // 다른 소유자(예: 낙하 복구)가 화면을 맡았다. 그 화면은 건드리지 않고, 진행 중인 복구라면 끝나기를 기다린다.
                    fadeIssue = "fade-in was replaced by another screen owner";
                    if (RecoveryInProgress)
                    {
                        State = Chapter0OpeningState.WaitingRecovery;
                        while (RecoveryInProgress) yield return null;
                        if (gen != generation) yield break;
                    }
                }
                else if (fadeIn.Status == FadeStatus.Cancelled)
                {
                    fadeIssue = "fade-in was cancelled";
                    if (fader != null) fader.ReleaseIfCurrent(fadeIn); // 자기 요청이 아직 현재면 화면을 투명하게(검은 화면이 남지 않게)
                }
            }
            else
            {
                // 자기 암전을 잃었다(다른 요청이 화면을 맡음). 다른 소유자의 화면은 덮어쓰지 않는다.
                fadeIssue = fader == null ? "no ScreenFader assigned" : "blackout ownership was lost before the fade-in";
            }
        }

        void OnDialogueEnded(int gen, DialogueEndReason reason)
        {
            if (gen != generation || State != Chapter0OpeningState.Dialogue || dialogueEnded) return; // 오래된 요청·중복 종료 무시
            dialogueEnded = true;
            dialogueEndReason = reason;
        }

        /// <summary>
        /// 정상·Abnormal 종료. 상태와 세대를 먼저 바꿔(동기 이벤트 재진입으로 인한 중복 종료 방지) 자기 소유권을 풀고 결과를 알린다.
        /// GameplayInputGate.Unblock은 Released를 동기 호출하고 그 처리기가 무엇을 하든(재시작·비활성화) 이 종료는 한 번만 처리된다.
        /// </summary>
        void Finish(int gen, Chapter0OpeningResult result, string issue)
        {
            if (gen != generation) return;
            generation++;
            State = Chapter0OpeningState.Completed;
            Result = result;
            LastIssue = issue;
            routine = null;
            dialogueToken = null;
            var callback = onFinished;
            onFinished = null;
            if (result == Chapter0OpeningResult.Abnormal) Debug.LogWarning("[Chapter0Opening] Ended abnormally: " + issue, this);
            ReleaseOwnership();
            if (callback == null) return;
            try { callback(result); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        void ReleaseOwnership()
        {
            if (holdsSuspend)
            {
                holdsSuspend = false;
                if (recovery != null) recovery.Resume(this);
            }
            if (holdsGate)
            {
                holdsGate = false;
                if (inputGate != null) inputGate.Unblock(this); // 마지막: Released가 동기 호출될 수 있다
            }
        }

        void OnDisable() => Abort("opening component disabled");

        void OnDestroy() => Abort("opening component destroyed");

        /// <summary>
        /// 생명주기 중단: 상태를 먼저 Aborted로 바꾸고, 자기 루틴·자기 대사 재생·자기 페이드 핸들·자기 소유권만 정리한다.
        /// 종료 콜백(시청 기록·GameplayStarted)은 보내지 않는다. 여러 번 불러도 안전하고, 다시 켜져도 재개하지 않는다.
        /// </summary>
        void Abort(string why)
        {
            if (!IsRunning) return;
            generation++;
            State = Chapter0OpeningState.Aborted;
            Result = Chapter0OpeningResult.Aborted;
            LastIssue = why;
            onFinished = null;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            if (OwnsCurrentDialogue) dialogueRunner.Interrupt(); // 콜백은 세대가 바뀌어 무시된다
            dialogueToken = null;
            if (fader != null)
            {
                if (fadeIn != null) fader.ReleaseIfCurrent(fadeIn);
                if (blackout != null) fader.ReleaseIfCurrent(blackout);
            }
            ReleaseOwnership();
        }
    }
}
