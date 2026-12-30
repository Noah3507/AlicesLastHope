using AlicesLastHope.Dialogue;
using AlicesLastHope.Interaction;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 챕터 0 목표 안내와 이동 튜토리얼 표시를 조정한다(4단계). 진행 상태의 단일 기준은 <see cref="Chapter0MeadowProgress"/>
    /// (CurrentObjectiveId, MoveTutorialDone)이고, 이 컴포넌트는 그 값과 입력 제한 상태를 화면(ObjectiveView, MovementTutorialView)에 반영한다.
    /// <para>표시 조건(자유 조작): 게임플레이 시작됨, 디렉터 활성, 재시작·로드 요청 아님, 입력 제한 없음, HUD 활성.
    /// 조건이 깨지면(컷신 대사·낙하 복구·재시작 등) 목표와 튜토리얼을 즉시 숨기고 목표 타이머를 끝낸다.
    /// 게임플레이 대사는 입력을 막지 않으므로 목표·T 재표시·상호작용 안내를 유지한다.</para>
    /// <para>게임플레이 대사 중 설명 튜토리얼 숨김(사용자 승인 2026-12-19, DD-066): 이동 가능한 자동 대사가 실제로 진행 중이면
    /// (<see cref="DialogueRunner.IsPlaying"/> 그리고 <see cref="DialogueRunner.CurrentMode"/> = Gameplay) 이동 튜토리얼 전체와
    /// F 안내 아래 최초 상호작용 튜토리얼 줄만 숨긴다. 입력 제한을 걸지 않고 표시 가능 조건(<see cref="CanShowHud"/>, <see cref="CanInteract"/>)도 바꾸지 않는다.
    /// 완료 상태는 바꾸지 않으며(대사 중 종료선 통과·첫 성공은 정상 완료), 대사가 끝나면(정상 종료·중단·교체 뒤 종료) 아직 완료하지 않은 튜토리얼만 다시 보인다.
    /// 매 프레임 실행기 상태를 읽으므로 이벤트 순서와 무관하다.</para>
    /// <para>목표: 게임플레이가 시작되면 목표가 없을 때만 첫 목표(직렬화 값, 초원 ChaseRabbit)를 설정하고 3초 표시한다. T(Player/ShowObjective)는 자유 조작 중에만
    /// 현재 목표를 다시 3초 표시한다. 제한이 풀려도 이전 목표를 자동으로 다시 보이지 않는다. 제한 중에 바뀐 새 목표는 보류했다가(최신 하나) 풀린 뒤 보인다.
    /// 제한 중 T는 저장하지 않고, 제한을 지나 누르고 있던 T와 해제 프레임의 T는 무시한다(떼고 다시 눌러야 함).</para>
    /// <para>튜토리얼: 완료 전에는 자유 조작 중 항상 보이고, 완료되면 짧게 페이드 아웃한 뒤 다시 나오지 않는다. 재시작은 새 진행 상태로 처음부터.</para>
    /// <para>공통 상호작용 연결(5단계, DD-062): <see cref="IInteractionContext"/>로 같은 자유 조작 조건을 <see cref="PlayerInteractor"/>에 알려 주고,
    /// 최초 상호작용 튜토리얼 상태(<see cref="Chapter0MeadowProgress.InteractTutorialDone"/>)를 읽고 바꾼다. 목표·이동 튜토리얼 동작은 바뀌지 않는다.</para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0HudPresenter : MonoBehaviour, IInteractionContext
    {
        public const string ShowObjectiveActionPath = "Player/ShowObjective";

        [SerializeField] Chapter0Director director;
        [SerializeField] GameHud hud;
        [SerializeField] ObjectiveView objectiveView;
        [SerializeField] MovementTutorialView tutorialView;
        [SerializeField] ObjectiveHudTuning tuning;
        [Tooltip("게임플레이 대사 중 설명 튜토리얼을 숨기는 데 쓰는 대사 실행기. 없으면 숨기지 않는다(기존 동작).")]
        [SerializeField] DialogueRunner dialogueRunner;
        [Tooltip("게임플레이 시작 때 목표가 없으면 설정할 첫 목표 식별자(Chapter0ObjectiveIds). 초원 ChaseRabbit, 거인의 방 GiantRoomOpenDoor(7단계).")]
        [SerializeField] string initialObjectiveId = Chapter0ObjectiveIds.ChaseRabbit;
        [Tooltip("짧은 안내 문구 채널(7-2 거인의 방). 없으면 ShowNotice는 아무것도 하지 않는다.")]
        [SerializeField] StageNoticeView noticeView;

        ObjectiveDisplayTimeline timeline;
        ObjectiveHudTuning runtimeTuning;
        InputAction showObjective;
        JumpReleaseGuard recallGuard;
        int lastRecallFrame = -1;
        bool gameplaySeen;
        bool pendingShow;
        bool inventoryHold;
        float tutorialAlpha;
        Chapter0Director subscribedDirector;
        GameplayInputGate subscribedGate;
        Chapter0MeadowProgress subscribedProgress;

        public ObjectiveDisplayTimeline Timeline => timeline ??= CreateTimeline();
        public ObjectiveView ObjectiveView => objectiveView;
        public MovementTutorialView TutorialView => tutorialView;
        public Chapter0Director Director => director;
        /// <summary>인벤토리가 열려 목표·튜토리얼을 잠시 숨기고 남은 시간을 붙잡고 있는지.</summary>
        public bool IsInventoryHeld => inventoryHold;

        /// <summary>
        /// 인벤토리를 여는 동안만 목표와 튜토리얼을 숨기고 남은 표시 시간을 보존한다(Step 15, DD-140). 인벤토리가 입력을 막기 <b>전에</b> 불러야 한다.
        /// 대사·컷신·낙하 복구의 "제한이 시작되면 표시를 끝낸다"는 규칙은 그대로다.
        /// </summary>
        public void BeginInventoryHold()
        {
            if (inventoryHold) return;
            inventoryHold = true;
            Apply();
        }

        /// <summary>보류를 끝낸다. resume이면 남은 시간부터 이어서 보이고, 아니면(강제 종료) 표시를 끝낸다.</summary>
        public void EndInventoryHold(bool resume)
        {
            if (!inventoryHold) return;
            inventoryHold = false;
            if (resume) Apply();
            else HideNow();
        }

        /// <summary>다음에 표시할 수 있을 때 보여 줄 목표가 보류돼 있는지(진단·테스트용).</summary>
        public bool HasPendingObjective => pendingShow;
        /// <summary>제한을 지나 눌려 있던 T를 떼기를 기다리는 중인지(진단·테스트용).</summary>
        public bool RecallSuppressed => recallGuard.Armed;
        /// <summary>이번 프레임 기준 자유 조작(표시 가능) 상태인지.</summary>
        public bool CanShowHud => EvaluateCanShow();
        public float TutorialAlpha => tutorialAlpha;
        public DialogueRunner DialogueRunner => dialogueRunner;
        public string InitialObjectiveId => initialObjectiveId;
        /// <summary>첫 목표를 바꾼다(테스트·수동 구성용, 빌더는 직렬화 값으로 연결). 게임플레이 시작 전에 불러야 한다.</summary>
        public void SetInitialObjective(string objectiveId) => initialObjectiveId = objectiveId;

        /// <summary>이동 가능한 게임플레이 대사가 지금 실제로 진행 중인지(모드만이 아니라 재생 중인지도 본다).</summary>
        public bool IsGameplayDialogueActive =>
            dialogueRunner != null && dialogueRunner.IsPlaying && dialogueRunner.CurrentMode == DialoguePlayMode.Gameplay;

        /// <summary>상호작용 안내·입력 허용(5단계): 목표·튜토리얼과 같은 자유 조작 조건.</summary>
        public bool CanInteract => isActiveAndEnabled && EvaluateCanShow();
        /// <summary>최초 상호작용 성공 전이면 안내 아래 튜토리얼 문구를 보인다. 게임플레이 대사 중에는 문구 줄만 숨긴다(안내·실행은 유지).</summary>
        public bool ShowFirstUseTutorial
        {
            get
            {
                var progress = director != null ? director.Progress : null;
                return progress != null && !progress.InteractTutorialDone && !IsGameplayDialogueActive;
            }
        }

        /// <summary>게임플레이 대사 판정에 쓸 실행기를 바꾼다(테스트·수동 구성용, 빌더는 직렬화 참조로 연결).</summary>
        public void SetDialogueRunner(DialogueRunner runner) => dialogueRunner = runner;
        public StageNoticeView NoticeView => noticeView;
        public void SetNoticeView(StageNoticeView view) => noticeView = view;

        /// <summary>
        /// 짧은 안내 문구(목표 양피지 형식, 화면 중앙 상단)를 seconds초 보인다(7-2). 요청한 연출(owner)이 소유하고, 컷신 대사·암전 중에는 숨는다.
        /// 채널이 없으면 false.
        /// </summary>
        public bool ShowNotice(object owner, string text, float seconds)
        {
            if (noticeView == null) return false;
            noticeView.ShowNotice(owner, text, seconds);
            return true;
        }

        /// <summary>대상이 수락한 상호작용 뒤 최초 튜토리얼을 완료한다(재시작 시 새 진행 상태로 초기화).</summary>
        public void NotifyInteractionSucceeded(Interactable target)
        {
            var progress = director != null ? director.Progress : null;
            progress?.MarkInteractTutorialDone();
        }
        ObjectiveHudTuning Tuning => tuning != null ? tuning : runtimeTuning ??= ObjectiveHudTuning.CreateDefault();
        GameplayInputGate Gate => director != null ? director.InputGate : null;

        public void Configure(Chapter0Director stageDirector, GameHud gameHud, ObjectiveView objective, MovementTutorialView tutorial, ObjectiveHudTuning hudTuning)
        {
            bool active = isActiveAndEnabled;
            if (active) Unsubscribe();
            director = stageDirector;
            hud = gameHud;
            objectiveView = objective;
            tutorialView = tutorial;
            tuning = hudTuning;
            timeline = CreateTimeline();
            if (active) { Subscribe(); SyncOnEnable(); }
        }

        ObjectiveDisplayTimeline CreateTimeline()
        {
            var t = Tuning;
            return new ObjectiveDisplayTimeline(t.objectiveFadeInSeconds, t.objectiveHoldSeconds, t.objectiveFadeOutSeconds);
        }

        void Awake()
        {
            var actions = InputSystem.actions;
            showObjective = actions != null ? actions.FindAction(ShowObjectiveActionPath, false) : null;
            if (showObjective == null) Debug.LogError("[Chapter0HudPresenter] Input action " + ShowObjectiveActionPath + " not found; T recall disabled.", this);
            if (objectiveView != null) objectiveView.SetHint(Chapter0ObjectiveTexts.RecallHint);
            ApplyHidden();
        }

        void OnEnable()
        {
            Subscribe();
            SyncOnEnable();
        }

        void OnDisable()
        {
            Unsubscribe();
            Timeline.Hide();
            tutorialAlpha = 0f;
            pendingShow = false;
            inventoryHold = false;
            Apply();
        }

        void OnDestroy()
        {
            if (runtimeTuning != null) Destroy(runtimeTuning);
        }

        /// <summary>늦게 켜졌거나 다시 켜졌을 때: 이미 게임플레이가 시작됐으면 시작 처리를 (처음이면) 한다. 다시 켜짐은 이전 목표를 다시 띄우지 않는다.</summary>
        void SyncOnEnable()
        {
            recallGuard.Arm(); // 켜지기 전부터 눌려 있던 T는 쓰지 않는다
            if (director != null && director.HasGameplayStarted) OnGameplayStarted();
            Apply();
        }

        void Subscribe()
        {
            Unsubscribe();
            if (director == null) return;
            subscribedDirector = director;
            director.GameplayStarted += OnGameplayStarted;
            director.RestartStarted += OnRestartStarted;
            SubscribeGate(director.InputGate);
            SubscribeProgress(director.Progress);
        }

        void Unsubscribe()
        {
            if (subscribedDirector != null)
            {
                subscribedDirector.GameplayStarted -= OnGameplayStarted;
                subscribedDirector.RestartStarted -= OnRestartStarted;
            }
            subscribedDirector = null;
            SubscribeGate(null);
            SubscribeProgress(null);
        }

        void SubscribeGate(GameplayInputGate gate)
        {
            if (subscribedGate == gate) return;
            if (subscribedGate != null)
            {
                subscribedGate.BlockStarted -= OnBlockStarted;
                subscribedGate.Released -= OnReleased;
            }
            subscribedGate = gate;
            if (gate != null)
            {
                gate.BlockStarted += OnBlockStarted;
                gate.Released += OnReleased;
            }
        }

        void SubscribeProgress(Chapter0MeadowProgress progress)
        {
            if (subscribedProgress == progress) return;
            if (subscribedProgress != null) subscribedProgress.ObjectiveChanged -= OnObjectiveChanged;
            subscribedProgress = progress;
            if (progress != null) progress.ObjectiveChanged += OnObjectiveChanged;
        }

        void OnGameplayStarted()
        {
            if (gameplaySeen) return;
            gameplaySeen = true;
            var progress = director != null ? director.Progress : null;
            if (progress == null) return;
            if (progress.CurrentObjectiveId == Chapter0ObjectiveIds.None)
                progress.SetObjective(initialObjectiveId); // ObjectiveChanged → 보류 표시(초원 ChaseRabbit, 거인의 방 GiantRoomOpenDoor)
            else
                pendingShow = true; // 이미 목표가 있으면(늦게 켜짐 등) 시작 안내로 한 번 보인다
        }

        void OnObjectiveChanged(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                pendingShow = false;
                Timeline.Hide();
                Apply();
                return;
            }
            if (!gameplaySeen) return; // 게임플레이 시작 전 설정은 시작 때 한 번 보인다
            if (inventoryHold) Timeline.Hide(); // 보류하던 이전 목표 문구를 되살리지 않는다
            pendingShow = true; // 표시 가능하면 이번(또는 다음) Update에서, 아니면 제한이 풀린 뒤 최신 목표로
            if (EvaluateCanShow()) ShowPending();
        }

        void OnBlockStarted()
        {
            recallGuard.Arm();
            if (!inventoryHold) HideNow();
        }

        void OnReleased() => recallGuard.Arm();

        void OnRestartStarted()
        {
            pendingShow = false;
            inventoryHold = false;
            recallGuard.Arm();
            HideNow();
        }

        void HideNow()
        {
            Timeline.Hide();
            tutorialAlpha = 0f;
            Apply();
        }

        bool EvaluateCanShow()
        {
            if (director == null || !director.isActiveAndEnabled) return false;
            if (!director.HasGameplayStarted || director.IsRestarting || director.IsLoadRequested) return false;
            if (hud != null && !hud.isActiveAndEnabled) return false;
            var gate = Gate;
            if (gate != null && gate.IsBlocked) return false; // 파괴된 소유자 정리로 Released가 여기서 날 수 있다(OnReleased는 가드만 건다)
            return true;
        }

        void Update()
        {
            if (director != null)
            {
                // 디렉터가 게이트·진행 상태를 바꿨으면 구독을 옮긴다(재시작은 씬을 새로 만들므로 보통은 같다).
                if (subscribedDirector != director) Subscribe();
                SubscribeGate(director.InputGate);
                SubscribeProgress(director.Progress);
            }

            float dt = GamePause.UnscaledDeltaTime;
            if (!EvaluateCanShow())
            {
                recallGuard.Arm();
                if (inventoryHold) return; // 남은 시간을 줄이지 않는다
                if (Timeline.IsShowing || tutorialAlpha > 0f) HideNow();
                return;
            }

            if (GamePause.IsPaused)
            {
                recallGuard.Arm(); // 일시 정지 메뉴에서 누른 T는 쓰지 않는다. 남은 시간은 dt가 0이라 그대로다
                return;
            }

            if (pendingShow) ShowPending();
            else if (ConsumeRecall()) ShowCurrent();
            else Timeline.Tick(dt);

            var progress = director.Progress;
            bool done = progress == null || progress.MoveTutorialDone;
            if (IsGameplayDialogueActive) tutorialAlpha = 0f; // 대사 중에는 숨기기만 한다(완료 상태는 그대로, 끝나면 미완료일 때만 다시 보임)
            else if (!done) tutorialAlpha = 1f;
            else if (tutorialAlpha > 0f)
            {
                float fade = Tuning.tutorialFadeOutSeconds;
                tutorialAlpha = fade <= 0f ? 0f : Mathf.Max(0f, tutorialAlpha - dt / fade);
            }
            Apply();
        }

        void ShowPending()
        {
            pendingShow = false;
            ShowCurrent();
        }

        void ShowCurrent()
        {
            var progress = director != null ? director.Progress : null;
            var id = progress != null ? progress.CurrentObjectiveId : Chapter0ObjectiveIds.None;
            if (string.IsNullOrEmpty(id)) { Timeline.Hide(); Apply(); return; }
            if (objectiveView != null) objectiveView.SetText(Chapter0ObjectiveTexts.Get(id));
            Timeline.Show();
            Apply();
        }

        /// <summary>
        /// 이번 프레임에 유효한 T 입력이 있는지. 누른 프레임에만 한 번(누르고 있어도 반복 없음), 같은 프레임 두 번 소비 없음.
        /// 제한·비표시 상태를 지나 누르고 있던 입력과 해제 프레임의 입력은 무시한다.
        /// </summary>
        bool ConsumeRecall()
        {
            if (showObjective == null) return false;
            bool accepted = recallGuard.Filter(showObjective.IsPressed(), showObjective.WasPressedThisFrame());
            if (!accepted) return false;
            if (Inventory.QuickSlotKeys.ModifierHeld) return false; // Ctrl·Alt 조합은 개발 단축키 몫이다
            var gate = Gate;
            if (gate != null && gate.LastReleaseFrame == Time.frameCount) return false;
            if (lastRecallFrame == Time.frameCount) return false;
            lastRecallFrame = Time.frameCount;
            var progress = director != null ? director.Progress : null;
            return progress != null && !string.IsNullOrEmpty(progress.CurrentObjectiveId);
        }

        void ApplyHidden()
        {
            timeline ??= CreateTimeline();
            timeline.Hide();
            tutorialAlpha = 0f;
            Apply();
        }

        void Apply()
        {
            if (objectiveView != null) objectiveView.SetAlpha(inventoryHold ? 0f : Timeline.Alpha);
            if (tutorialView != null) tutorialView.SetAlpha(inventoryHold ? 0f : tutorialAlpha);
        }
    }
}
