using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Forest;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.Arena
{
    /// <summary>
    /// 챕터 1-2 경기장 흐름(Step 19-2): 도착 연출 → 진입 → 유니콘 보스전(<see cref="ArenaBossStage"/>) → 북쪽 출구 임시 완료.
    /// <para>도착: Awake에서 첫 프레임부터 암전·입력 제한·낙하 복구 중지·피해 억제를 잡고 세션 인벤토리를 연결한다. 게임플레이 시작 뒤 페이드 인하고 소유권을 푼다.</para>
    /// <para>사망: 같은 씬을 세션 그대로 다시 불러온다. 관문 안쪽에 들어간 뒤라면 안쪽 바닥에서, 아니면 외부 도착 지점에서 시작한다.</para>
    /// <para>임시 완료: <see cref="finishTarget"/>은 보스를 정식으로 처치한 뒤에만 쓸 수 있다. 다음 스테이지가 생기면 완료 화면과 함께 교체한다. 시계 해금은 없다.</para>
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class ArenaFlow : MonoBehaviour, IDeathRestartHandler
    {
        public const string FinishPrompt = "프로토타입 마치기";
        public const string CompletionTitle = "프로토타입 완료";
        public const string CompletionBody = "경기장에서 흔들말을 진정시켰습니다.";
        public const string CompletionPrompt = "Enter 키를 눌러 새 게임을 시작하세요.";
        public const string RestartFailedTitle = "다시 시작하지 못했습니다";

        sealed class OwnerToken
        {
            public override string ToString() => "ArenaArrival";
        }

        [Header("시스템")]
        [SerializeField] Chapter0Director director;
        [SerializeField] StageCutsceneRunner cutscenes;
        [SerializeField] PlayerInventory inventory;
        [SerializeField] InventoryController inventoryController;
        [SerializeField] StageCompletionView completion;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PlayerHealth health;
        [SerializeField] ScreenFader fader;
        [Tooltip("세션 식별자로 복원할 수 있는 아이템 정의.")]
        [SerializeField] List<ItemDefinition> itemCatalog = new();

        [Header("씬")]
        [Tooltip("외부 도착 지점(남쪽 관문 앞).")]
        [SerializeField] Transform arrivalSpawn;
        [Tooltip("관문 안쪽 바닥. 들어간 뒤 사망하면 여기서 다시 시작한다.")]
        [SerializeField] Transform insideSpawn;
        [Tooltip("경기장 바닥 중심.")]
        [SerializeField] Transform arenaCenter;
        [Tooltip("중심에서 이 수평 거리 안이면 경기장 안으로 본다 m.")]
        [SerializeField, Min(1f)] float insideRadius = 41f;
        [Tooltip("임시 완료 상호작용(북쪽 출구). 다음 스테이지가 생기면 교체한다.")]
        [SerializeField] Interactable finishTarget;
        [SerializeField] string newGameScenePath = ForestFlow.MeadowScenePath;
        [Tooltip("유니콘 전투 한 판(Step 21-1).")]
        [SerializeField] ArenaBossFight bossFight;
        [Tooltip("정식 보스전 진행: 시작, 처치 기록, 승리(Step 21-2).")]
        [SerializeField] ArenaBossStage bossStage;

        [Header("연출 수치 [임시]")]
        [SerializeField, Min(0f)] float arrivalHoldSeconds = 0.6f;
        [SerializeField, Min(0f)] float arrivalFadeInSeconds = 1f;
        [SerializeField, Min(0f)] float finishFadeSeconds = 1f;

        readonly OwnerToken token = new();
        bool holdsGate, holdsSuspend, holdsDamage;
        FadeHandle blackout;
        bool gameplayStarted, restartPending, restartRetried;

        public Chapter0Director Director => director;
        public StageCutsceneRunner Cutscenes => cutscenes;
        public PlayerInventory PlayerInventory => inventory;
        public InventoryController InventoryController => inventoryController;
        public StageCompletionView Completion => completion;
        public PlayerController Player => player;
        public PlayerHealth Health => health;
        public Interactable FinishTarget => finishTarget;
        public ArenaBossFight BossFight => bossFight;
        public ArenaBossStage BossStage => bossStage;
        public Transform ArrivalSpawn => arrivalSpawn;
        public Transform InsideSpawn => insideSpawn;
        public Transform ArenaCenter => arenaCenter;
        public IReadOnlyList<ItemDefinition> ItemCatalog => itemCatalog;
        public bool ArrivalFinished { get; private set; }
        public Vector3 StartPosition { get; private set; }
        public bool WaitingForNewGame { get; private set; }
        /// <summary>사망 재시작이 두 번 실패해 Enter를 기다리는지.</summary>
        public bool WaitingForRestartRetry { get; private set; }

        // ------------------------------------------------------------------ 수명

        void Awake()
        {
            if (inventory != null) inventory.Bind(GameSessionState.Inventory, itemCatalog);
            var gate = director != null ? director.InputGate : null;
            if (gate != null) { gate.Block(token); holdsGate = gate.IsBlockedBy(token); }
            if (recovery != null) holdsSuspend = recovery.Suspend(token) || recovery.IsSuspendedBy(token);
            if (health != null) holdsDamage = health.SuppressDamage(token);
            if (fader != null) blackout = fader.FadeOut(0f);
        }

        void Start()
        {
            var spot = GameSessionState.ArenaEntered && insideSpawn != null ? insideSpawn : arrivalSpawn;
            if (spot != null)
            {
                StartPosition = spot.position;
                PlaceAt(spot);
                if (recovery != null) recovery.SetSpawnPoint(spot);
            }
            PrewarmGlyphs();
        }

        void OnEnable()
        {
            if (finishTarget != null) finishTarget.RequestHandler = RequestFinish;
            if (director == null) return;
            director.GameplayStarted += OnGameplayStarted;
            director.RestartFailed += OnRestartFailed;
            if (director.HasGameplayStarted) OnGameplayStarted();
        }

        void OnDisable()
        {
            if (finishTarget != null)
            {
                finishTarget.SetInteractable(false);
                finishTarget.RequestHandler = null;
            }
            if (director != null)
            {
                director.GameplayStarted -= OnGameplayStarted;
                director.RestartFailed -= OnRestartFailed;
            }
            StopAllCoroutines();
            ReleaseArrival(); // 비활성·파괴·씬 언로드 어느 경로든 소유권을 남기지 않는다
        }

        // ------------------------------------------------------------------ 도착

        void OnGameplayStarted()
        {
            if (gameplayStarted || !isActiveAndEnabled) return;
            gameplayStarted = true;
            StartCoroutine(Arrival());
        }

        IEnumerator Arrival()
        {
            for (float t = 0f; t < arrivalHoldSeconds; t += Time.unscaledDeltaTime) yield return null;
            if (fader != null && blackout != null && fader.Current == blackout)
            {
                var reveal = fader.ReleaseIfCurrent(blackout, arrivalFadeInSeconds);
                blackout = null;
                while (reveal != null && !reveal.IsDone) yield return null;
            }
            ReleaseArrival();
            ArrivalFinished = true;
        }

        void ReleaseArrival()
        {
            if (holdsDamage && health != null) health.ReleaseDamageSuppression(token);
            if (holdsSuspend && recovery != null) recovery.Resume(token);
            if (fader != null && blackout != null && fader.Current == blackout) fader.ReleaseIfCurrent(blackout);
            blackout = null;
            bool gate = holdsGate;
            holdsGate = holdsSuspend = holdsDamage = false;
            if (gate && director != null && director.InputGate != null) director.InputGate.Unblock(token); // 입력 해제는 마지막
        }

        /// <summary>지정한 자리에 세우고 낙하 복구의 안전 위치로 기록한다(도착·개발 도구 공용).</summary>
        public void PlaceAt(Transform spot)
        {
            float yaw = spot.eulerAngles.y;
            player.Teleport(spot.position, yaw);
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            if (recovery == null) return;
            recovery.ClearSafePosition();
            recovery.TryRecordSafePosition(spot.position, yaw);
        }

        // ------------------------------------------------------------------ 매 프레임

        bool Leaving => director == null || director.IsRestarting || director.IsLoadRequested;

        /// <summary>플레이어가 조작할 수 있는 평소 상태인지(상호작용·개발 이동 허용).</summary>
        public bool InFreePlay =>
            ArrivalFinished && !Leaving && cutscenes != null && !cutscenes.IsRunning
            && !(inventoryController != null && inventoryController.IsOpen) && health != null && health.IsAlive;

        /// <summary>북쪽 출구를 쓸 수 있는지: 보스를 정식으로 처치했고 다른 전투가 진행 중이 아니다.</summary>
        bool CanFinish => InFreePlay && GameSessionState.UnicornDefeated && !bossFight.IsActive && !bossStage.InVictory;

        void Update()
        {
            if (finishTarget != null) finishTarget.SetInteractable(CanFinish);
            if (!ArrivalFinished || player == null || arenaCenter == null) return;
            if (!GameSessionState.ArenaEntered && InFreePlay)
            {
                Vector3 d = player.transform.position - arenaCenter.position;
                if (Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude <= insideRadius) GameSessionState.MarkArenaEntered();
            }
            string objective = !GameSessionState.ArenaEntered ? Chapter0ObjectiveIds.ForestChaseHorse
                : GameSessionState.UnicornDefeated && !bossStage.InVictory ? Chapter0ObjectiveIds.ArenaNorthExitTemporary
                : Chapter0ObjectiveIds.ArenaCalmUnicorn;
            if (director.Progress.CurrentObjectiveId != objective) director.Progress.SetObjective(objective);
        }

        // ------------------------------------------------------------------ 사망 재시작

        public bool TryRestartAfterDeath(PlayerCombat combat)
        {
            restartPending = director != null && director.RequestRestart();
            return restartPending;
        }

        /// <summary>재로드 실패: 한 번 자동으로 다시 시도하고, 그래도 안 되면 진행을 지우지 않고 Enter를 기다린다.</summary>
        void OnRestartFailed(string error)
        {
            if (!restartPending) return;
            restartPending = false;
            Debug.LogError("[ArenaFlow] death restart failed: " + error, this);
            if (!restartRetried)
            {
                restartRetried = true;
                restartPending = director.RequestRestart();
                if (restartPending) return;
            }
            StartCoroutine(WaitForRestartRetry());
        }

        IEnumerator WaitForRestartRetry()
        {
            var guard = new JumpReleaseGuard();
            guard.Arm();
            if (completion != null) completion.ShowCompletion(RestartFailedTitle, ForestFlow.ArenaLoadFailedBody, ForestFlow.ArenaLoadFailedPrompt);
            WaitingForRestartRetry = true;
            while (!restartPending)
            {
                while (!StageCompletionView.EnterPressed(ref guard)) yield return null;
                restartPending = director != null && director.RequestRestart();
            }
            WaitingForRestartRetry = false;
            if (completion != null) completion.ShowLoading();
        }

        // ------------------------------------------------------------------ 임시 완료(다음 스테이지가 생기면 교체)

        bool RequestFinish(Interactable _)
        {
            if (!CanFinish) return false;
            var s = new CutsceneScript("C1-AR-FINISH-TEMP");
            s.Add(CutsceneStep.FadeOut(finishFadeSeconds));
            s.Add(CutsceneStep.Custom("completion screen", CompletionScreen));
            return cutscenes.TryRun(s);
        }

        /// <summary>완료 화면: Enter로 초원 새 게임을 요청한다. 거절·실패하면 완료 화면에서 다시 기다린다.</summary>
        IEnumerator CompletionScreen(CutsceneContext ctx)
        {
            ctx.RegisterUndo(() => { if (completion != null) completion.HideCompletion(); WaitingForNewGame = false; });
            var guard = new JumpReleaseGuard();
            while (true)
            {
                if (completion != null) completion.ShowCompletion(CompletionTitle, CompletionBody, CompletionPrompt);
                WaitingForNewGame = true;
                guard.Arm();
                while (!StageCompletionView.EnterPressed(ref guard)) yield return null;
                ctx.ExpectsStageLeave = true;
                if (director.RequestNewGame(newGameScenePath))
                {
                    if (completion != null) completion.ShowLoading();
                    while (Leaving) yield return null;
                }
                ctx.ExpectsStageLeave = false;
                Debug.LogWarning("[ArenaFlow] new game load failed (" + director.LastRestartError + "). Waiting for Enter to retry.", this);
            }
        }

        // ------------------------------------------------------------------ 글자 미리 만들기

        void PrewarmGlyphs()
        {
            var hud = FindAnyObjectByType<GameHud>();
            if (hud == null || hud.FontSet == null) return;
            GlyphPrewarm.Prewarm(new[] { hud.FontSet.bodyFont, hud.FontSet.titleFont }, new List<string>
            {
                FinishPrompt, CompletionTitle, CompletionBody, CompletionPrompt, RestartFailedTitle, ForestFlow.ArenaLoadFailedBody, ForestFlow.ArenaLoadFailedPrompt,
                StageCompletionView.LoadingText, StageLoadingIndicator.Text, Chapter0ObjectiveTexts.RecallHint,
                Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ForestChaseHorse), Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ArenaCalmUnicorn), Chapter0ObjectiveTexts.Get(Chapter0ObjectiveIds.ArenaNorthExitTemporary),
            });
        }
    }
}
