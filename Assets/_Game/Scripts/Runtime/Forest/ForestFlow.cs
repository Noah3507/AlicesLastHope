using System;
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 마력숲 진행 흐름(Step 11, DD-110). 진행 상태(<see cref="ForestProgress"/>, 원본은 세션 기록)를 소유하고 도착 연출·NPC 대화·조우·전투 해금·
    /// 체크포인트·사망 재시작·경기장 입구 연출·완료 화면을 잇는다.
    /// <para>
    /// 도착: Awake에서 첫 프레임부터 암전·입력 제한·낙하 복구 중지·적 정지·피해 억제를 잡고(D11), 인벤토리를 세션에서 복원한다(D13).
    /// Start에서 체크포인트(없으면 도착 지점)로 옮기고, 게임플레이 시작 뒤 페이드 인 → 소유권 해제 → 목표 → (처음만) 발견 대사.
    /// </para>
    /// <para>
    /// 사망: <see cref="IDeathRestartHandler"/>로 같은 씬을 다시 불러온다. 정리한 조우·NPC·전투 해금·보상은 세션에 남고, 진행 중이던 조우는 처음부터다(D2).
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class ForestFlow : MonoBehaviour, IDeathRestartHandler
    {
        public const string MeadowScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        public const string CompletionTitle = "프로토타입 완료";
        public const string CompletionBody = "흔들말을 쫓아 경기장 입구에 도착했습니다.";
        public const string CompletionPrompt = "Enter 키를 눌러 새 게임을 시작하세요.";
        public const string CombatTutorialText = "좌클릭: 공격 (최대 3연속)\nR: 회피";
        public const string RewardNotice = "회복 물약 5개를 획득하였습니다.";
        /// <summary>첫 물약 획득 뒤 사용 안내. 화면에는 키캡 그림 두 줄로 보인다(<c>HintKeycaps</c>).</summary>
        public const string PotionHintText = "1번 키: 회복 물약 사용\nTab키: 인벤토리 및 퀵슬롯 변경";
        public const string ChronoNoticeFormat = "{0} 크로노를 획득하였습니다.";
        public const int RewardPotions = 5;
        /// <summary>보상 조우(0부터, 3번째 조우, D7).</summary>
        public const int RewardEncounterIndex = 2;
        public const string NpcPrompt = "흰 토끼와 흔들말에게 말 걸기";

        sealed class OwnerToken
        {
            readonly string label;
            public OwnerToken(string label) => this.label = label;
            public override string ToString() => label;
        }

        [Header("시스템")]
        [SerializeField] Chapter0Director director;
        [SerializeField] StageCutsceneRunner cutscenes;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] PlayerInventory inventory;
        [SerializeField] InventoryController inventoryController;
        [SerializeField] StageNoticeView notices;
        [SerializeField] StageCompletionView completion;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PlayerHealth health;
        [SerializeField] ScreenFader fader;
        [SerializeField] FadeTuning fadeTuning;

        [Header("데이터")]
        [SerializeField] ForestDialogues dialogues = new();
        [SerializeField] ForestChronoDrops chronoDrops;
        [Tooltip("세션 식별자로 복원할 수 있는 아이템 정의(D13). 티스푼·접이식 자 등.")]
        [SerializeField] List<ItemDefinition> itemCatalog = new();

        [Header("씬")]
        [Tooltip("도착 지점(PlayerSpawn: 호수를 등지고 흰 토끼·흔들말을 바라봄).")]
        [SerializeField] Transform arrivalSpawn;
        [Tooltip("흰 토끼·흔들말 임시 상호작용 지점(D5, 실제 모델은 Step 13).")]
        [SerializeField] Interactable npcTarget;
        [Tooltip("NPC 임시 표시(대화 뒤 숨김: 흔들말을 타고 도망감).")]
        [SerializeField] GameObject npcMarker;
        [Tooltip("NPC 대화 전 숲길을 막는 임시 벽(진행 단계 구분, D3는 처치 강제 없음).")]
        [SerializeField] GameObject npcGate;
        [Tooltip("조우 1~5(순서 = 기획 대사 순서).")]
        [SerializeField] List<ForestEncounter> encounters = new();
        [Tooltip("경기장 입구 트리거(TRG_Cutscene_AfterLastBridge, D12).")]
        [SerializeField] BoxCollider finaleZone;
        [Tooltip("개발 도구: 경기장 입구 직전 위치.")]
        [SerializeField] Transform finaleApproach;
        [SerializeField] string newGameScenePath = MeadowScenePath;

        [Header("연출 수치 [임시]")]
        [SerializeField, Min(0f)] float arrivalHoldSeconds = 0.6f;
        [SerializeField, Min(0f)] float arrivalFadeInSeconds = 1f;
        [Tooltip("목표 표시 뒤 발견 대사까지 대기.")]
        [SerializeField, Min(0f)] float arrivalLineDelaySeconds = 0.8f;
        [SerializeField, Min(0f)] float npcFadeSeconds = 0.5f;
        [SerializeField, Min(0f)] float finaleFadeSeconds = 1f;
        [SerializeField, Min(0f)] float tutorialSeconds = 30f;
        [SerializeField, Min(0f)] float noticeSeconds = 3f;
        [SerializeField, Min(0f)] float potionHintSeconds = 12f;
        [Tooltip("입구 연출이 확정 전에 실패하면 이 시간 뒤에 다시 시도한다.")]
        [SerializeField, Min(0f)] float finaleRetrySeconds = 2f;

        readonly OwnerToken arrivalToken = new("ForestArrival");
        bool holdsGate, holdsSuspend, holdsEnemies, holdsDamage;
        FadeHandle arrivalBlackout;
        Coroutine arrivalRoutine;
        Func<Interactable, bool> npcHandler;
        int lastZoneFrame = -1;
        float finaleRetryAt = float.NegativeInfinity;
        int finaleFailures;
        bool restartPending;
        bool chaseLineDone;
        Chapter0Director subscribedDirector;

        public ForestProgress Progress { get; } = new();
        public ForestDialogues Dialogues => dialogues;
        public IReadOnlyList<ForestEncounter> Encounters => encounters;
        public StageCutsceneRunner Cutscenes => cutscenes;
        public Chapter0Director Director => director;
        public StageNoticeView Notices => notices;
        public StageCompletionView Completion => completion;
        public PlayerInventory PlayerInventory => inventory;
        public InventoryController InventoryController => inventoryController;
        public ForestChronoDrops ChronoDrops => chronoDrops;
        public PlayerController Player => player;
        public PlayerHealth Health => health;
        public Interactable NpcTarget => npcTarget;
        public GameObject NpcMarker => npcMarker;
        public GameObject NpcGate => npcGate;
        public BoxCollider FinaleZone => finaleZone;
        public Transform FinaleApproach => finaleApproach;
        public Transform ArrivalSpawn => arrivalSpawn;
        public IReadOnlyList<ItemDefinition> ItemCatalog => itemCatalog;
        public string NewGameScenePath => newGameScenePath;
        /// <summary>도착 연출이 끝나 소유권을 모두 풀었는지(진단·테스트).</summary>
        public bool ArrivalFinished { get; private set; }
        /// <summary>이번 씬에서 처음 배치한 위치(체크포인트 또는 도착 지점).</summary>
        public Vector3 StartPosition { get; private set; }
        public string StartCheckpoint { get; private set; }
        public bool HoldsArrivalOwnership => holdsGate || holdsSuspend || holdsEnemies || holdsDamage;
        public bool WaitingForNewGame { get; private set; }
        public string LastGameplayLine { get; private set; }
        public int GameplayLineCount { get; private set; }
        /// <summary>복원하지 못한 세션 아이템 식별자(카탈로그에 없음, 진단).</summary>
        public List<string> UnresolvedItems { get; } = new();
        /// <summary>테스트: 완료 화면의 Enter 대신 이 값을 쓴다.</summary>
        internal Func<bool> NewGamePressedForTests { get; set; }
        public float ArrivalHoldSeconds { get => arrivalHoldSeconds; set => arrivalHoldSeconds = Mathf.Max(0f, value); }
        public float TutorialSeconds { get => tutorialSeconds; set => tutorialSeconds = Mathf.Max(0f, value); }

        // ------------------------------------------------------------------ 수명

        void Awake()
        {
            var ids = new List<string>();
            foreach (var e in encounters) if (e != null) ids.Add(e.Id);
            Progress.Register(ids);
            foreach (var e in encounters)
            {
                if (e == null) continue;
                if (Progress.StateOf(e.Id) == ForestEncounterState.Cleared) e.MarkAlreadyCleared();
                else GameSessionState.Inventory.Drops.DiscardPending(e.Id); // 정리하지 못한 조우는 적이 다시 나오므로 줍지 않은 드롭을 지운다
                e.Cleared += OnEncounterCleared;
                e.EnemyDefeated += OnEnemyDefeated;
            }
            if (chronoDrops != null) chronoDrops.Collected += OnChronoCollected;
            RestoreInventory();
            BeginArrivalHold();
            ApplyNpcView();
        }

        void Start()
        {
            PlaceAtCheckpoint();
            if (chronoDrops != null) chronoDrops.Restore();
            PrewarmGlyphs();
        }

        void OnEnable()
        {
            npcHandler ??= _ => TryRun(BuildNpcScript());
            if (npcTarget != null)
            {
                npcTarget.SingleUse = false;
                npcTarget.RequestHandler = npcHandler;
            }
            SubscribeDirector();
        }

        void OnDisable()
        {
            if (npcTarget != null)
            {
                npcTarget.SetInteractable(false);
                if (npcTarget.RequestHandler == npcHandler) npcTarget.RequestHandler = null;
            }
            UnsubscribeDirector();
            if (arrivalRoutine != null) StopCoroutine(arrivalRoutine);
            arrivalRoutine = null;
            ReleaseArrival(); // 비활성·파괴·씬 언로드 어느 경로든 소유권을 남기지 않는다(D11)
        }

        void OnDestroy()
        {
            foreach (var e in encounters)
            {
                if (e == null) continue;
                e.Cleared -= OnEncounterCleared;
                e.EnemyDefeated -= OnEnemyDefeated;
            }
            if (chronoDrops != null) chronoDrops.Collected -= OnChronoCollected;
            ReleaseArrival();
        }

        void SubscribeDirector()
        {
            if (director == null || subscribedDirector == director) return;
            subscribedDirector = director;
            director.GameplayStarted += OnGameplayStarted;
            director.RestartFailed += OnRestartFailed;
            if (director.HasGameplayStarted) OnGameplayStarted();
        }

        void UnsubscribeDirector()
        {
            if (subscribedDirector == null) return;
            subscribedDirector.GameplayStarted -= OnGameplayStarted;
            subscribedDirector.RestartFailed -= OnRestartFailed;
            subscribedDirector = null;
        }

        // ------------------------------------------------------------------ 도착

        /// <summary>첫 프레임부터 암전과 전환 보호(D11)를 잡는다. 화면 페이더는 이 컴포넌트보다 먼저 Awake한다(실행 순서 50).</summary>
        void BeginArrivalHold()
        {
            var gate = director != null ? director.InputGate : null;
            if (gate != null) { holdsGate = true; gate.Block(arrivalToken); holdsGate = gate.IsBlockedBy(arrivalToken); }
            if (recovery != null) holdsSuspend = recovery.Suspend(arrivalToken) || recovery.IsSuspendedBy(arrivalToken);
            holdsEnemies = EnemyActivity.Suspend(arrivalToken);
            if (health != null) holdsDamage = health.SuppressDamage(arrivalToken);
            if (fader != null) arrivalBlackout = fader.FadeOut(0f);
        }

        void ReleaseArrival()
        {
            bool gate = holdsGate, suspend = holdsSuspend, enemies = holdsEnemies, damage = holdsDamage;
            holdsGate = holdsSuspend = holdsEnemies = holdsDamage = false;
            if (damage && health != null) health.ReleaseDamageSuppression(arrivalToken);
            if (enemies) EnemyActivity.Resume(arrivalToken);
            if (suspend && recovery != null) recovery.Resume(arrivalToken);
            if (fader != null && arrivalBlackout != null && fader.Current == arrivalBlackout) fader.ReleaseIfCurrent(arrivalBlackout);
            arrivalBlackout = null;
            if (gate && director != null && director.InputGate != null) director.InputGate.Unblock(arrivalToken); // 입력 해제는 마지막
        }

        /// <summary>체크포인트(마지막으로 진입한 조우의 입구) 또는 도착 지점에 세운다. 위치를 낙하 복구의 대체 스폰·안전 위치로도 기록한다.</summary>
        void PlaceAtCheckpoint()
        {
            Transform spot = arrivalSpawn;
            StartCheckpoint = string.Empty;
            string cp = GameSessionState.ForestCheckpoint;
            if (!string.IsNullOrEmpty(cp))
            {
                var enc = FindEncounter(cp);
                if (enc != null && enc.Checkpoint != null) { spot = enc.Checkpoint; StartCheckpoint = cp; }
            }
            if (spot == null || player == null) return;
            float yaw = spot.eulerAngles.y;
            player.Teleport(spot.position, yaw);
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            StartPosition = spot.position;
            if (recovery != null)
            {
                recovery.SetSpawnPoint(spot);
                recovery.ClearSafePosition();
                recovery.TryRecordSafePosition(spot.position, yaw);
            }
        }

        void OnGameplayStarted()
        {
            if (arrivalRoutine != null || ArrivalFinished || !isActiveAndEnabled) return;
            arrivalRoutine = StartCoroutine(Arrival());
        }

        IEnumerator Arrival()
        {
            float t = 0f;
            while (t < arrivalHoldSeconds) { t += Time.unscaledDeltaTime; yield return null; }
            if (fader != null && arrivalBlackout != null && fader.Current == arrivalBlackout)
            {
                var reveal = fader.ReleaseIfCurrent(arrivalBlackout, arrivalFadeInSeconds);
                arrivalBlackout = null;
                while (reveal != null && !reveal.IsDone) yield return null;
            }
            ReleaseArrival();
            ArrivalFinished = true;
            arrivalRoutine = null;
            SyncObjective();
            if (!Progress.ArrivalSeen)
            {
                t = 0f;
                while (t < arrivalLineDelaySeconds) { t += Time.unscaledDeltaTime; yield return null; }
                // 진짜 컷씬(NPC 대화 등) 중에는 그 대사를 덮어쓰지 않는다. 재생이 받아들여졌을 때만 본 것으로 기록한다.
                if (!Progress.NpcMet && !(cutscenes != null && cutscenes.IsRunning) && PlayGameplay(dialogues.arrival)) Progress.MarkArrivalSeen();
                else if (Progress.NpcMet) Progress.MarkArrivalSeen();
            }
        }

        // ------------------------------------------------------------------ 인벤토리 이월(D13)

        /// <summary>플레이어 인벤토리를 세션 인벤토리에 연결한다(무기 판정보다 먼저, Awake). 수량·새 표시·퀵슬롯·크로노가 그대로 이어진다(DD-138).</summary>
        public void RestoreInventory()
        {
            UnresolvedItems.Clear();
            if (inventory == null) return;
            inventory.Bind(GameSessionState.Inventory, itemCatalog);
            foreach (var id in GameSessionState.CarriedItemIds)
                if (FindItem(id) == null) UnresolvedItems.Add(id);
            if (UnresolvedItems.Count > 0)
                Debug.LogWarning("[ForestFlow] carried items not in the catalog: " + string.Join(", ", UnresolvedItems), this);
        }

        public ItemDefinition FindItem(string id)
        {
            foreach (var item in itemCatalog) if (item != null && item.id == id) return item;
            return null;
        }

        /// <summary>개발 도구: 마력숲 직접 실행 시험용 무기(티스푼) 지급. 세션에도 저장한다. 지급했으면 true.</summary>
        public bool DevGrantWeapon()
        {
            if (inventory == null) return false;
            ItemDefinition weapon = null;
            foreach (var item in itemCatalog) if (item != null && item.kind == ItemKind.Weapon) { weapon = item; break; }
            if (weapon == null) return false;
            inventory.Unlock();
            if (!inventory.Has(weapon)) inventory.Add(weapon);
            GameSessionState.MarkInventoryCarried(); // 세션 모델을 직접 쓰므로 따로 저장하지 않는다
            return true;
        }

        /// <summary>개발 도구: 아이템 1개 지급(버섯은 획득처가 없어 이 경로로만 얻는다). 인벤토리도 연다.</summary>
        public bool DevGrantItem(string id)
        {
            var item = FindItem(id);
            if (inventory == null || item == null) return false;
            inventory.Unlock();
            return inventory.Add(item);
        }

        /// <summary>개발 도구: 앨리스에게 실제 피해를 준다(물약 검수용).</summary>
        public DamageResult DevDamagePlayer(int amount) =>
            health != null ? health.TryApplyDamage(new DamageInfo(amount, gameObject, health.transform.position, -1, 0f)) : DamageResult.IgnoredInvulnerable;

        public bool DevSpawnChrono() => chronoDrops != null && ArrivalFinished && chronoDrops.SpawnDev() != null;

        // ------------------------------------------------------------------ 매 프레임

        bool CanOfferInteractions =>
            isActiveAndEnabled && ArrivalFinished && cutscenes != null && !cutscenes.IsRunning && director != null && director.HasGameplayStarted
            && !director.IsRestarting && !director.IsLoadRequested && !(inventoryController != null && inventoryController.IsOpen)
            && !(health != null && !health.IsAlive);

        bool ZonesAllowed =>
            ArrivalFinished && director != null && director.HasGameplayStarted && !director.IsRestarting && !director.IsLoadRequested
            && cutscenes != null && !cutscenes.IsRunning
            && !(recovery != null && recovery.IsRecovering)
            && !(inventoryController != null && inventoryController.IsOpen)
            && !(health != null && !health.IsAlive);

        void Update()
        {
            RefreshTargets();
            CheckZones();
        }

        public void RefreshTargets()
        {
            bool offer = CanOfferInteractions;
            if (npcTarget != null && npcTarget.RequestHandler == npcHandler) npcTarget.SetInteractable(offer && Progress.CanTalkToNpc);
            if (chronoDrops != null) chronoDrops.SetOffered(offer);
        }

        /// <summary>구역 판정(DD-068 방식: 콜라이더 ClosestPoint). 조우 진입은 게임플레이 대사 중에도 처리한다(대사가 적을 멈추지 않음).</summary>
        public void CheckZones()
        {
            if (player == null || lastZoneFrame == Time.frameCount) return;
            lastZoneFrame = Time.frameCount;
            if (!ZonesAllowed) return;
            Vector3 probe = player.transform.position + Vector3.up * 0.5f;
            if (Progress.CanFinish && Time.unscaledTime >= finaleRetryAt && Inside(finaleZone, probe))
            {
                if (!TryRun(BuildFinaleScript())) finaleRetryAt = Time.unscaledTime + finaleRetrySeconds;
                return;
            }
            foreach (var e in encounters)
            {
                if (e == null || !Progress.CanEnter(e.Id) || !Inside(e.Zone, probe)) continue;
                EnterEncounter(e);
                return;
            }
        }

        public static bool Inside(Collider zone, Vector3 point)
        {
            if (zone == null || !zone.enabled || !zone.gameObject.activeInHierarchy) return false;
            return (zone.ClosestPoint(point) - point).sqrMagnitude < 1e-6f;
        }

        // ------------------------------------------------------------------ 조우·전투 해금·보상

        public ForestEncounter FindEncounter(string id)
        {
            foreach (var e in encounters) if (e != null && e.Id == id) return e;
            return null;
        }

        /// <summary>조우 진입 확정: 체크포인트 → 전투 해금(첫 조우, 세션) → 조작 안내(세션 1회) → 적 활성화 → 진입 대사(세션 1회).</summary>
        public bool EnterEncounter(ForestEncounter e)
        {
            if (e == null || !Progress.BeginEncounter(e.Id)) return false;
            UnlockCombat();
            e.Activate(health);
            // 진입 대사는 세션 1회(Q-125). 재생이 받아들여졌을 때만 기록한다(거절되면 다음 진입에서 다시 시도).
            if (!GameSessionState.EncounterLineShown(e.Id) && !(cutscenes != null && cutscenes.IsRunning)
                && PlayGameplay(dialogues.EncounterLine(Progress.IndexOf(e.Id))))
                GameSessionState.TryMarkEncounterLine(e.Id);
            return true;
        }

        /// <summary>전투 해금(D6·D8): 세션 해금 → HP 표시는 해금을 보고 켜진다. 조작 안내는 세션에서 한 번 30초.</summary>
        public void UnlockCombat()
        {
            if (!GameSessionState.CombatUnlocked) GameSessionState.UnlockCombat();
            if (GameSessionState.CombatTutorialShown) return;
            GameSessionState.MarkCombatTutorialShown();
            if (notices != null) notices.ShowHint(this, CombatTutorialText, tutorialSeconds);
        }

        void OnEncounterCleared(ForestEncounter e)
        {
            if (e == null || !Progress.ClearEncounter(e.Id)) return;
            if (Progress.IndexOf(e.Id) != RewardEncounterIndex || !GameSessionState.TryClaimForestReward(RewardPotions) || notices == null) return;
            notices.ShowNotice(this, RewardNotice, noticeSeconds);
            // 1번 칸에 자동 등록된 상태일 때만 "1번 키" 안내가 맞다.
            if (inventory != null && inventory.SlotOf(ItemIds.HealPotion) == 0) notices.ShowHint(this, PotionHintText, potionHintSeconds);
        }

        /// <summary>실제 처치마다 크로노를 떨어뜨린다. 마지막 적의 드롭도 조우 정리 확정보다 먼저 기록된다.</summary>
        void OnEnemyDefeated(ForestEncounter e, int index, EncounterEnemy enemy)
        {
            if (chronoDrops != null) chronoDrops.DropFrom(e.Id, index, enemy);
        }

        void OnChronoCollected(int amount)
        {
            if (notices != null) notices.ShowNotice(this, string.Format(ChronoNoticeFormat, amount), noticeSeconds);
        }

        // ------------------------------------------------------------------ 사망 재시작

        /// <summary>사망 뒤 같은 씬을 다시 불러온다(마지막 유효 체크포인트, HP 가득, 티스푼·해금·정리 기록 유지). 시작했으면 true.</summary>
        public bool TryRestartAfterDeath(PlayerCombat combat)
        {
            if (director == null || !director.RequestRestart()) return false;
            restartPending = true;
            return true;
        }

        /// <summary>요청이 받아들여진 뒤 재로드가 실패하면(사망 상태로 멈추지 않게) 한 번 다시 시도하고, 그래도 안 되면 초원 새 게임을 요청한다.</summary>
        void OnRestartFailed(string error)
        {
            if (!restartPending) return;
            restartPending = false;
            Debug.LogError("[ForestFlow] death restart failed: " + error, this);
            if (health != null && health.IsAlive) return;
            if (restartRetried || director == null || !director.RequestRestart())
            {
                if (director != null && !director.IsRestarting && !director.RequestNewGame(newGameScenePath))
                    Debug.LogError("[ForestFlow] new game fallback after a failed death restart was refused: " + director.LastRestartError, this);
                return;
            }
            restartRetried = true;
            restartPending = true;
        }

        bool restartRetried;

        // ------------------------------------------------------------------ 확정 메서드(연출·개발 도구 공용)

        public void CommitNpcMet()
        {
            Progress.MarkNpcMet();
            ApplyNpcView();
            SyncObjective();
        }

        public void CommitForestCompleted()
        {
            Progress.MarkCompleted();
            SyncObjective();
            // 남은 적은 멈춘 채 둔다(완료 화면 뒤 새 게임으로 씬이 바뀐다).
            foreach (var e in encounters) if (e != null && e.IsActive) foreach (var d in e.Enemies) if (d != null) d.gameObject.SetActive(false);
        }

        void ApplyNpcView()
        {
            bool met = Progress.NpcMet;
            if (npcMarker != null && npcMarker.activeSelf == met) npcMarker.SetActive(!met);
            if (npcGate != null && npcGate.activeSelf == met) npcGate.SetActive(!met);
        }

        public void SyncObjective()
        {
            if (director != null && director.Progress != null) director.Progress.SetObjective(Progress.DeriveObjective());
        }

        bool PlayGameplay(DialogueSequence sequence)
        {
            if (sequence == null || dialogueRunner == null) return false;
            LastGameplayLine = sequence.sequenceId;
            GameplayLineCount++;
            return dialogueRunner.Play(sequence, DialoguePlayMode.Gameplay);
        }

        bool TryRun(CutsceneScript script) => CanOfferInteractions && cutscenes != null && cutscenes.TryRun(script);

        // ------------------------------------------------------------------ 대본

        /// <summary>흰 토끼·흔들말 대화(D5): 암전 → 대사 → 확정 → 페이드 인 → 목표 '흔들말을 쫓아가자' → 추격 대사. Step 13에서 같은 확정을 부르는 Timeline으로 바꾼다.</summary>
        CutsceneScript BuildNpcScript()
        {
            var s = new CutsceneScript("C1-MF-NPC");
            s.Add(CutsceneStep.FadeOut(npcFadeSeconds));
            s.Add(CutsceneStep.Dialogue(dialogues.npcMeet));
            s.Add(CutsceneStep.Commit("npc met", CommitNpcMet));
            s.Add(CutsceneStep.FadeIn(npcFadeSeconds));
            s.AfterCommitFailure = CommitNpcMet;
            s.Finished = r =>
            {
                if (!Progress.NpcMet || chaseLineDone) return;
                chaseLineDone = true;
                PlayGameplay(dialogues.chase);
            };
            return s;
        }

        /// <summary>경기장 입구(D12): 암전 → 입구 대사 → 마력숲 완료 확정 → 완료 화면 → Enter → 초원 새 게임.</summary>
        CutsceneScript BuildFinaleScript()
        {
            var s = new CutsceneScript("C1-MF-FINALE");
            s.Add(CutsceneStep.FadeOut(finaleFadeSeconds));
            s.Add(CutsceneStep.Dialogue(dialogues.finale));
            s.Add(CutsceneStep.Commit("forest completed", CommitForestCompleted));
            s.Add(CutsceneStep.Custom("completion screen", CompletionScreen));
            s.Finished = r =>
            {
                // 확정 전 실패: 구역 안에 그대로 있어도 바로 다시 돌지 않게 대기 시간을 둔다.
                if (r == CutsceneResult.FailedBeforeCommit)
                {
                    finaleFailures++;
                    finaleRetryAt = Time.unscaledTime + finaleRetrySeconds * Mathf.Min(finaleFailures, 5);
                }
            };
            s.AfterCommitFailure = () =>
            {
                CommitForestCompleted();
                if (completion != null) completion.HideCompletion();
                // 완료가 확정된 숲에는 더 할 일이 없으므로 막다른 상태로 두지 않고 초원 새 게임을 요청한다.
                if (director != null && !director.IsRestarting && !director.IsLoadRequested && !director.RequestNewGame(newGameScenePath))
                    Debug.LogError("[ForestFlow] finale failed after commit and the new game fallback was refused: " + director.LastRestartError, this);
            };
            return s;
        }

        /// <summary>프로토타입 완료 화면(D9): Enter로 초원 새 게임을 요청한다. 요청이 거절·실패하면 완료 화면에서 다시 기다린다.</summary>
        IEnumerator CompletionScreen(CutsceneContext ctx)
        {
            if (completion != null) completion.ShowCompletion(CompletionTitle, CompletionBody, CompletionPrompt);
            ctx.RegisterUndo(() => { if (completion != null) completion.HideCompletion(); WaitingForNewGame = false; });
            WaitingForNewGame = true;
            var guard = new JumpReleaseGuard();
            guard.Arm(); // 마지막 대사를 넘긴 키가 남아 있어도 바로 쓰지 않는다
            while (true)
            {
                while (!EnterPressed(ref guard)) yield return null;
                if (director == null) { ctx.Fail("new game load: director destroyed"); yield break; }
                ctx.ExpectsStageLeave = true;
                if (director.RequestNewGame(newGameScenePath))
                {
                    if (completion != null) completion.ShowLoading();
                    while (director != null && (director.IsRestarting || director.IsLoadRequested)) yield return null;
                }
                ctx.ExpectsStageLeave = false;
                NewGameRetryCount++;
                Debug.LogWarning("[ForestFlow] new game load did not start or failed (" + (director != null ? director.LastRestartError : "director destroyed") + "). Waiting for Enter to retry.", this);
                if (completion != null) completion.ShowCompletion(CompletionTitle, CompletionBody, CompletionPrompt);
                guard.Arm();
            }
        }

        bool EnterPressed(ref JumpReleaseGuard guard)
        {
            if (NewGamePressedForTests != null) return NewGamePressedForTests();
            var k = Keyboard.current;
            bool held = k != null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed);
            bool down = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
            return guard.Filter(held, down);
        }

        public int NewGameRetryCount { get; private set; }

        // ------------------------------------------------------------------ 글자 미리 만들기(DD-084 ⑤와 같은 방식)

        void PrewarmGlyphs()
        {
            var hud = FindAnyObjectByType<GameHud>();
            if (hud == null || hud.FontSet == null) return;
            var texts = new List<string>
            {
                CompletionTitle, CompletionBody, CompletionPrompt, CombatTutorialText, RewardNotice, NpcPrompt, PotionHintText, ChronoNoticeFormat, ChronoDrop.Prompt,
                StageCompletionView.LoadingText, StageLoadingIndicator.Text,
                "HP 0123456789/", Chapter0ObjectiveTexts.RecallHint,
            };
            foreach (var seq in dialogues.All())
                if (seq.lines != null)
                    foreach (var l in seq.lines) { texts.Add(l.displayText); texts.Add(l.speakerDisplayName); }
            foreach (var kv in Chapter0ObjectiveTexts.All) texts.Add(kv.Value);
            GlyphPrewarm.Prewarm(new[] { hud.FontSet.bodyFont, hud.FontSet.titleFont }, texts);
            if (inventoryController != null && inventoryController.View != null) inventoryController.View.Prewarm(itemCatalog);
        }

        // ------------------------------------------------------------------ 개발 도구

        bool DevReady => !(cutscenes != null && cutscenes.IsRunning) && director != null && director.HasGameplayStarted && !director.IsRestarting && !director.IsLoadRequested;

        /// <summary>조우 입구로 이동한다(NPC 대화는 확정 메서드로 마친다). 진행은 되돌리지 않는다.</summary>
        public bool DevTeleportToEncounter(int index)
        {
            if (!DevReady || index < 0 || index >= encounters.Count || encounters[index] == null || encounters[index].Checkpoint == null) return false;
            if (inventoryController != null && inventoryController.IsOpen) inventoryController.Close(InventoryCloseReason.Forced);
            if (!Progress.NpcMet) CommitNpcMet();
            DevTeleport(encounters[index].Checkpoint);
            return true;
        }

        public bool DevGoToFinale()
        {
            if (!DevReady || finaleApproach == null) return false;
            if (inventoryController != null && inventoryController.IsOpen) inventoryController.Close(InventoryCloseReason.Forced);
            if (!Progress.NpcMet) CommitNpcMet();
            DevTeleport(finaleApproach);
            return true;
        }

        /// <summary>진행 중인 조우의 적을 모두 쓰러뜨린다(실제 피해 경로라 정리·보상이 정상 처리된다).</summary>
        public int DevKillActiveEncounter()
        {
            int n = 0;
            foreach (var e in encounters) if (e != null && e.IsActive) n += e.DevKillAll(gameObject);
            return n;
        }

        void DevTeleport(Transform spot)
        {
            float yaw = spot.eulerAngles.y;
            player.Teleport(spot.position, yaw);
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            if (recovery != null)
            {
                recovery.ClearSafePosition();
                recovery.TryRecordSafePosition(spot.position, yaw);
            }
        }

        public override string ToString() => Progress.ToString();
    }
}
