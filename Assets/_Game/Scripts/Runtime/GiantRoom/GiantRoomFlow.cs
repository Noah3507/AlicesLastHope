using System;
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.GiantRoom
{
    /// <summary>
    /// 거인의 방 진행 흐름(7-2). 진행 상태(<see cref="GiantRoomProgress"/>)를 소유하고, 상호작용 조건·구역 대사(위치 판정)·확정 메서드·연출 대본을 둔다.
    /// 표시는 <see cref="GiantRoomView.Apply"/>(멱등·단방향), 목표는 디렉터 진행의 목표 식별자로 맞춘다(목표 표시는 <see cref="Chapter0HudPresenter"/>).
    /// 상호작용 대상은 빌더가 마커 위치에 만들고(singleUse 끔), 이 컴포넌트가 처리기를 등록하기 전까지는 꺼져 있다(DD-069).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GiantRoomFlow : MonoBehaviour
    {
        public const string MeadowScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        /// <summary>탈출 뒤 불러올 다음 스테이지(Step 11 D10). 거절·실패하면 기존 임시 완료 화면으로 대체한다.</summary>
        public const string ForestScenePath = "Assets/_Game/Scenes/Levels/Chapter1-1_MagicForest.unity";
        public const string RulerNotice = "접이식 자를 획득하였습니다.";
        public const string TeaspoonNotice = "무기: 티스푼을 획득하였습니다.";
        public const string TutorialOpenHint = "I키를 눌러 인벤토리를 확인할 수 있습니다.";
        public const string TutorialInfoHint = "이곳에서 획득한 아이템을 정리하고 확인할 수 있습니다.";
        public const string TutorialCloseHint = "ESC키나 I키를 눌러 인벤토리 창을 닫을 수 있습니다.";

        [Serializable]
        public sealed class Targets
        {
            public Interactable bigDoor;
            public Interactable smallDoor;
            public Interactable ruler;
            public Interactable bridge;
            public Interactable cookie;
            public Interactable potion;
            public Interactable teaspoon;
            public Interactable teacup;
        }

        [Serializable]
        public sealed class Zones
        {
            [Tooltip("작업책상 목표 지점(Dialogue_DeskArrival).")] public BoxCollider desk;
            [Tooltip("접이식 자 근처(Dialogue_RulerNear).")] public BoxCollider rulerNear;
            [Tooltip("원형 탁자 앞(Dialogue_TableArrival).")] public BoxCollider table;
            [Tooltip("다리 건너편(Event_BridgeCrossed) → 절망 연출.")] public BoxCollider bridgeCrossed;
        }

        [Header("시스템")]
        [SerializeField] Chapter0Director director;
        [SerializeField] StageCutsceneRunner cutscenes;
        [SerializeField] DialogueRunner dialogueRunner;
        [SerializeField] GiantRoomView view;
        [SerializeField] PlayerInventory inventory;
        [SerializeField] InventoryController inventoryController;
        [SerializeField] StageNoticeView notices;
        [SerializeField] StageCompletionView completion;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] ScreenFader fader;

        [Header("데이터")]
        [SerializeField] GiantRoomDialogues dialogues = new();
        [SerializeField] ItemDefinition rulerItem;
        [SerializeField] ItemDefinition teaspoonItem;

        [Header("씬")]
        [SerializeField] Targets targets = new();
        [SerializeField] Zones zones = new();
        [Tooltip("대문 앞(StageExit). 침수 뒤 카메라가 보는 방향, 티컵 이동 종점.")]
        [SerializeField] Transform mainDoor;
        [Tooltip("침수 뒤 안전 위치·대체 스폰(탁자 위). 현재 위치를 쓸 수 없을 때 여기로 옮긴다.")]
        [SerializeField] Transform floodSafeSpot;
        [Tooltip("타고 나가는 티컵(FloodedState/…/ENV_TeaSet_Table_2_Cup_Flooded).")]
        [SerializeField] Transform teacup;
        [Tooltip("티컵 이동 경유점(물 위, 대문까지). 비면 티컵 → 대문 직선.")]
        [SerializeField] List<Transform> escapeWaypoints = new();
        [Tooltip("새 게임 시작 씬(초원).")]
        [SerializeField] string newGameScenePath = MeadowScenePath;
        [Tooltip("탈출 확정 뒤 불러올 다음 스테이지(마력숲, Step 11 D10). 비우면 임시 완료 화면을 보인다.")]
        [SerializeField] string nextStageScenePath = ForestScenePath;

        [Header("연출 수치 [임시]")]
        [SerializeField, Min(0f)] float blackoutHoldSeconds = 3f;
        [SerializeField, Min(0f)] float noticeSeconds = 3f;
        [SerializeField, Min(0f)] float tutorialHintSeconds = 3f;
        [SerializeField, Min(0f)] float bridgeFadeSeconds = 0.5f;
        [SerializeField, Min(0f)] float despairFadeSeconds = 1f;
        [SerializeField, Min(0f)] float floodFadeOutSeconds = 0.3f;
        [SerializeField, Min(0f)] float floodFadeInSeconds = 1f;
        [SerializeField, Min(0f)] float motionSeconds = 0.8f;
        [SerializeField, Min(0.1f)] float teacupSpeed = 4f;
        [SerializeField, Min(0f)] float whiteFadeSeconds = 1f;
        [Tooltip("침수 뒤 발 높이가 이보다 낮으면 물속(위험): 낙하 복구로 탁자 위 안전 위치로 돌아간다.")]
        [SerializeField] float floodHazardY = -8.6f;
        [Tooltip("티컵 안에서 발 위치(컵 중심 기준 높이).")]
        [SerializeField] float teacupFeetOffset = -0.25f;

        [Header("절망 연출 재시도 [임시, 7-3 기술 부채 정리]")]
        [Tooltip("절망 연출이 확정 전에 실패하면 이 시간 뒤에 다시 시도한다(구역 안에서 매 프레임 재시작 방지).")]
        [SerializeField, Min(0f)] float despairRetryCooldownSeconds = 2f;
        [Tooltip("확정 전 실패가 이 횟수에 이르면 연출 없이 절망 완료를 확정해 쿠키 진행이 막히지 않게 한다.")]
        [SerializeField, Min(1)] int despairMaxFailures = 3;

        readonly Dictionary<Interactable, Func<Interactable, bool>> handlers = new();
        int lastZoneCheckFrame = -1;
        float despairRetryAt = float.NegativeInfinity;

        /// <summary>절망 연출의 연속 확정 전 실패 횟수(진단·테스트).</summary>
        public int DespairFailures { get; private set; }
        /// <summary>실패 한도로 연출 없이 절망 완료를 확정했는지(진단).</summary>
        public bool DespairCommittedByFailsafe { get; private set; }
        public float DespairRetryCooldownSeconds { get => despairRetryCooldownSeconds; set => despairRetryCooldownSeconds = Mathf.Max(0f, value); }
        public int DespairMaxFailures { get => despairMaxFailures; set => despairMaxFailures = Mathf.Max(1, value); }

        public GiantRoomProgress Progress { get; } = new();
        public GiantRoomDialogues Dialogues => dialogues;
        public Targets InteractionTargets => targets;
        public Zones ZoneColliders => zones;
        public StageCutsceneRunner Cutscenes => cutscenes;
        public GiantRoomView View => view;
        public PlayerInventory PlayerInventory => inventory;
        public InventoryController InventoryController => inventoryController;
        public StageNoticeView Notices => notices;
        public StageCompletionView Completion => completion;
        public Chapter0Director Director => director;
        public ItemDefinition RulerItem => rulerItem;
        public ItemDefinition TeaspoonItem => teaspoonItem;
        public Transform MainDoor => mainDoor;
        public Transform FloodSafeSpot => floodSafeSpot;
        public Transform Teacup => teacup;
        public IReadOnlyList<Transform> EscapeWaypoints => escapeWaypoints;
        public float BlackoutHoldSeconds { get => blackoutHoldSeconds; set => blackoutHoldSeconds = Mathf.Max(0f, value); }
        public float FloodHazardY => floodHazardY;
        public string NewGameScenePath => newGameScenePath;
        public string NextStageScenePath { get => nextStageScenePath; set => nextStageScenePath = value; }
        /// <summary>다음 스테이지 로드가 거절·실패해 임시 완료 화면으로 대체했는지(진단·테스트, D10).</summary>
        public bool UsedCompletionFallback { get; private set; }
        /// <summary>다음 스테이지 로드 요청이 받아들여졌는지(진단·테스트).</summary>
        public bool NextStageLoadRequested { get; private set; }
        /// <summary>마지막 구역 대사·게임플레이 대사 식별자(진단).</summary>
        public string LastGameplayLine { get; private set; }
        public int GameplayLineCount { get; private set; }
        /// <summary>티컵 이동이 실제로 끝까지 진행됐는지(U-8 자동 이동, 대체 암전 컷이 아님).</summary>
        public bool TeacupRideCompleted { get; private set; }
        public float TeacupRideDistance { get; private set; }
        public bool WaitingForNewGame { get; private set; }
        /// <summary>테스트: 완료 화면의 Enter 대신 이 값을 쓴다.</summary>
        internal Func<bool> NewGamePressedForTests { get; set; }

        void Awake()
        {
            Progress.Changed += OnProgressChanged;
        }

        void OnEnable()
        {
            RegisterHandlers();
            if (recovery != null) recovery.HazardPredicate = IsFloodHazard;
        }

        void OnDisable()
        {
            UnregisterHandlers();
            if (recovery != null && recovery.HazardPredicate == (Func<Vector3, bool>)IsFloodHazard) recovery.HazardPredicate = null;
        }

        void OnDestroy() => Progress.Changed -= OnProgressChanged;

        /// <summary>도착 암전 중 한 번: 이 스테이지 문구의 글자를 동적 글꼴 아틀라스에 미리 만든다(첫 표시 순간 렉 방지, 7-2 사용자 검수).</summary>
        void Start() => PrewarmGlyphs();

        void PrewarmGlyphs()
        {
            var hud = FindAnyObjectByType<GameHud>();
            if (hud == null || hud.FontSet == null) return;
            var texts = new List<string>
            {
                RulerNotice, TeaspoonNotice, TutorialOpenHint, TutorialInfoHint, TutorialCloseHint,
                Chapter0ObjectiveTexts.RecallHint, InventoryView.TitleText, InventoryView.EmptyText, StageLoadingIndicator.Text,
                StageCompletionView.TitleText, StageCompletionView.BodyText, StageCompletionView.PromptText, StageCompletionView.LoadingText,
            };
            foreach (var seq in dialogues.All())
                if (seq.lines != null)
                    foreach (var l in seq.lines) { texts.Add(l.displayText); texts.Add(l.speakerDisplayName); }
            foreach (var t in new[] { targets.bigDoor, targets.smallDoor, targets.ruler, targets.bridge, targets.cookie, targets.potion, targets.teaspoon, targets.teacup })
                if (t != null) texts.Add(t.PromptText);
            foreach (var item in new[] { rulerItem, teaspoonItem })
                if (item != null) { texts.Add(item.displayName); texts.Add(item.description); }
            foreach (var kv in Chapter0ObjectiveTexts.All) texts.Add(kv.Value);
            GlyphPrewarm.Prewarm(new[] { hud.FontSet.bodyFont, hud.FontSet.titleFont }, texts);
        }

        // ------------------------------------------------------------------ 상호작용 등록

        IEnumerable<(Interactable target, Func<Interactable, bool> handler)> TargetHandlers()
        {
            yield return (targets.bigDoor, _ => TryRun(BuildDoorScript(true)));
            yield return (targets.smallDoor, _ => TryRun(BuildDoorScript(false)));
            yield return (targets.ruler, _ => TryRun(BuildRulerScript()));
            yield return (targets.bridge, _ => TryRun(BuildBridgeScript()));
            yield return (targets.cookie, _ => TryRun(BuildCookieScript()));
            yield return (targets.potion, _ => TryRun(BuildFloodScript()));
            yield return (targets.teaspoon, _ => TryRun(BuildTeaspoonScript()));
            yield return (targets.teacup, _ => TryRun(BuildEscapeScript()));
        }

        void RegisterHandlers()
        {
            UnregisterHandlers();
            foreach (var (target, handler) in TargetHandlers())
            {
                if (target == null) continue;
                target.SingleUse = false;
                target.RequestHandler = handler;
                handlers[target] = handler;
            }
            RefreshTargets();
        }

        void UnregisterHandlers()
        {
            foreach (var pair in handlers)
            {
                if (pair.Key == null) continue;
                pair.Key.SetInteractable(false);
                if (pair.Key.RequestHandler == pair.Value) pair.Key.RequestHandler = null;
            }
            handlers.Clear();
        }

        bool TryRun(CutsceneScript script)
        {
            if (!CanOfferInteractions) return false;
            return cutscenes != null && cutscenes.TryRun(script);
        }

        bool CanOfferInteractions =>
            isActiveAndEnabled && cutscenes != null && !cutscenes.IsRunning && director != null && director.HasGameplayStarted
            && !director.IsRestarting && !director.IsLoadRequested && !(inventoryController != null && inventoryController.IsOpen);

        /// <summary>조건(요청서 4.3)에 따라 상호작용 대상을 켜고 끈다. 매 프레임과 진행 변화 때 부른다.</summary>
        public void RefreshTargets()
        {
            bool free = CanOfferInteractions;
            var p = Progress;
            Set(targets.bigDoor, free && p.CanInspectBigDoor);
            Set(targets.smallDoor, free && p.CanInspectSmallDoor);
            Set(targets.ruler, free && p.CanTakeRuler);
            Set(targets.bridge, free && p.CanPlaceBridge);
            Set(targets.cookie, free && p.CanEatCookie);
            Set(targets.potion, free && p.CanDrinkPotion);
            Set(targets.teaspoon, free && p.CanTakeTeaspoon);
            Set(targets.teacup, free && p.CanBoardTeacup);
        }

        void Set(Interactable target, bool on)
        {
            if (target != null && handlers.ContainsKey(target)) target.SetInteractable(on);
        }

        // ------------------------------------------------------------------ 진행 변화

        void OnProgressChanged(string _)
        {
            ApplyView();
            SyncObjective();
            RefreshTargets();
        }

        public void ApplyView()
        {
            if (view != null) view.Apply(Progress.ToViewState());
        }

        public void SyncObjective()
        {
            if (director != null && director.Progress != null) director.Progress.SetObjective(Progress.DeriveObjective());
        }

        // ------------------------------------------------------------------ 매 프레임

        void Update()
        {
            RefreshTargets();
            CheckFloodHazard();
            CheckZones();
        }

        bool ZonesAllowed =>
            director != null && director.HasGameplayStarted && !director.IsRestarting && !director.IsLoadRequested
            && cutscenes != null && !cutscenes.IsRunning
            && !(director.InputGate != null && director.InputGate.IsBlocked)
            && !(recovery != null && recovery.IsRecovering)
            && !(inventoryController != null && inventoryController.IsOpen)
            && !(dialogueRunner != null && dialogueRunner.IsPlaying);

        /// <summary>구역 판정(DD-068 방식: 콜라이더 ClosestPoint로 위치 상태 확인). 조건이 맞는 구역 하나만 처리한다.</summary>
        public void CheckZones()
        {
            if (player == null || lastZoneCheckFrame == Time.frameCount) return;
            lastZoneCheckFrame = Time.frameCount;
            if (!ZonesAllowed) return;
            var p = Progress;
            Vector3 probe = player.transform.position + Vector3.up * 0.5f;

            if (p.WantsDespair && Time.unscaledTime >= despairRetryAt && Inside(zones.bridgeCrossed, probe))
            {
                TryRun(BuildDespairScript());
                return;
            }
            if (Inside(zones.table, probe))
            {
                if (p.WantsTableNoRulerLines)
                {
                    p.MarkTableVisited();
                    PlayGameplay(p.TableBranch == GiantRoomTableBranch.TakeRuler ? dialogues.tableNoRulerSeen : dialogues.tableNoRuler);
                    return;
                }
                if (p.WantsTableRulerLines)
                {
                    var seq = !p.TableVisited ? dialogues.tableRulerFirst
                        : p.TableBranch == GiantRoomTableBranch.TakeRuler ? dialogues.tableRulerLate : dialogues.tableRuler;
                    p.MarkBridgeReadyLine();
                    PlayGameplay(seq);
                    return;
                }
            }
            if (p.WantsRulerNearLine && Inside(zones.rulerNear, probe))
            {
                var seq = p.TableVisited ? dialogues.rulerNear : dialogues.rulerNearUseful;
                p.MarkRulerNearLine();
                PlayGameplay(seq);
                return;
            }
            if (p.WantsDeskLine && Inside(zones.desk, probe))
            {
                var seq = p.TableVisited ? dialogues.desk : dialogues.deskKey;
                p.MarkDeskLine();
                PlayGameplay(seq);
            }
        }

        public static bool Inside(Collider zone, Vector3 point)
        {
            if (zone == null || !zone.enabled || !zone.gameObject.activeInHierarchy) return false;
            return (zone.ClosestPoint(point) - point).sqrMagnitude < 1e-6f;
        }

        bool PlayGameplay(DialogueSequence sequence)
        {
            if (sequence == null || dialogueRunner == null) return false;
            LastGameplayLine = sequence.sequenceId;
            GameplayLineCount++;
            return dialogueRunner.Play(sequence, DialoguePlayMode.Gameplay);
        }

        // ------------------------------------------------------------------ 침수 안전

        bool IsFloodHazard(Vector3 feet) => Progress.Flooded && feet.y < floodHazardY;

        void CheckFloodHazard()
        {
            if (!Progress.Flooded || player == null || recovery == null || recovery.IsRecovering) return;
            if (cutscenes != null && cutscenes.IsRunning) return; // 연출 중(티컵 이동 등)에는 보지 않는다
            if (player.transform.position.y < floodHazardY) recovery.RequestRecovery(FallRecoveryReason.Manual);
        }

        /// <summary>
        /// 침수 확정 뒤 안전 처리(멱등): 현재 위치를 쓸 수 없으면 탁자 위 안전 지점으로 옮기고, 안전 위치를 새로 기록하고, 대체 스폰을 안전 지점으로 바꾼다
        /// (바닥 스폰이 물속이 되므로).
        /// </summary>
        public void EnsureFloodSafety()
        {
            if (!Progress.Flooded) return;
            Physics.SyncTransforms();
            if (recovery == null || player == null) return;
            if (floodSafeSpot != null) recovery.SetSpawnPoint(floodSafeSpot);
            Vector3 feet = player.transform.position;
            if (!recovery.IsPositionUsable(feet, out _) && floodSafeSpot != null)
            {
                player.Teleport(floodSafeSpot.position, player.FacingYaw);
                if (playerCamera != null) playerCamera.SnapBehind(player.FacingYaw);
                feet = floodSafeSpot.position;
            }
            recovery.ClearSafePosition();
            recovery.TryRecordSafePosition(feet, player.FacingYaw);
        }

        // ------------------------------------------------------------------ 확정(commit) 메서드. 개발 도구 단계 이동도 같은 메서드를 쓴다.

        public void CommitBigDoor() => Progress.MarkBigDoor();
        public void CommitSmallDoor() => Progress.MarkSmallDoor();

        public void CommitRuler()
        {
            if (inventory != null)
            {
                inventory.Unlock();
                if (rulerItem != null && !inventory.Has(rulerItem) && !Progress.BridgePlaced) inventory.Add(rulerItem);
            }
            Progress.MarkRulerAcquired();
            ApplyView();
        }

        public void CommitBridge()
        {
            Progress.MarkBridgePlaced();
            if (inventory != null && rulerItem != null) inventory.Remove(rulerItem); // 다리로 놓은 자는 인벤토리에서 사라진다
            ApplyView();
        }

        public void CommitDespair() => Progress.MarkDespairDone();

        /// <summary>
        /// 확정 전 실패는 진행 상태를 바꾸지 않으므로 구역 안에 있으면 다음 프레임에 바로 다시 시작됐다(7-3 확인).
        /// 실패가 반복되면 쿠키(절망 완료 조건)로 넘어갈 수 없으므로, 재시도 간격을 두고 한도에 이르면 연출 없이 확정한다.
        /// 확정 뒤 실패는 이미 절망 완료라 다시 실행되지 않는다.
        /// </summary>
        void OnDespairFinished(CutsceneResult result)
        {
            if (result == CutsceneResult.Completed || Progress.DespairDone)
            {
                DespairFailures = 0;
                return;
            }
            // 확정 전 실패, 또는 확정 단계에서 실패해 절망 완료가 기록되지 않은 경우(교차 검수 지적)
            DespairFailures++;
            despairRetryAt = Time.unscaledTime + despairRetryCooldownSeconds;
            if (DespairFailures < despairMaxFailures || Progress.DespairDone) return;
            Debug.LogWarning($"[GiantRoomFlow] despair cutscene failed before commit {DespairFailures} times; committing despair without the cutscene so progress is not blocked.", this);
            DespairCommittedByFailsafe = true;
            CommitDespair();
            ApplyView();
            SyncObjective();
        }

        public void CommitCookie()
        {
            Progress.MarkCookieEaten();
            ApplyView();
        }

        public void CommitFlood()
        {
            Progress.MarkFlooded();
            ApplyView();
            EnsureFloodSafety();
        }

        public void CommitTeaspoon()
        {
            if (inventory != null)
            {
                inventory.Unlock();
                if (teaspoonItem != null) inventory.Add(teaspoonItem);
            }
            Progress.MarkTeaspoonAcquired();
            ApplyView();
        }

        public void CommitEscape()
        {
            Progress.MarkEscaped();
            GameSessionState.MarkGiantRoomCompleted();
            SaveInventoryToSession();
        }

        /// <summary>인벤토리를 안정 식별자로 세션에 저장한다(D13, 탈출 확정 시점). 다음 스테이지가 ItemDefinition으로 복원한다.</summary>
        public void SaveInventoryToSession()
        {
            if (inventory == null) return;
            var ids = new List<string>();
            foreach (var item in inventory.Items)
                if (item != null && !string.IsNullOrEmpty(item.id)) ids.Add(item.id);
            GameSessionState.SaveInventory(ids, inventory.IsUnlocked);
        }

        // ------------------------------------------------------------------ 대본(요청서 4.4)

        CutsceneScript BuildDoorScript(bool big)
        {
            var s = new CutsceneScript(big ? "C0-GR-DOOR-BIG" : "C0-GR-DOOR-SMALL");
            s.Add(CutsceneStep.Dialogue(big ? dialogues.doorBig : dialogues.doorSmall));
            s.Add(CutsceneStep.Commit(big ? "big door" : "small door", big ? CommitBigDoor : CommitSmallDoor));
            s.AfterCommitFailure = ApplyView;
            s.Finished = _ => AfterDoors();
            return s;
        }

        /// <summary>두 문 확정 뒤 한 번: 게임플레이 자동 대사 3줄(목표 표시는 제한 해제와 함께).</summary>
        void AfterDoors()
        {
            if (!Progress.BothDoors || Progress.PostDoorLines) return;
            Progress.MarkPostDoorLines();
            PlayGameplay(dialogues.afterDoors);
        }

        CutsceneScript BuildRulerScript()
        {
            var s = new CutsceneScript("C0-GR-RULER");
            s.Add(CutsceneStep.Commit("ruler acquired", CommitRuler));
            s.Add(CutsceneStep.Notice(RulerNotice, noticeSeconds));
            s.Add(CutsceneStep.Custom("inventory tutorial", InventoryTutorial));
            s.AfterCommitFailure = () =>
            {
                CommitRuler(); // 멱등: 해제·추가·숨김
                Progress.MarkInventoryTutorialDone();
            };
            return s;
        }

        IEnumerator InventoryTutorial(CutsceneContext ctx)
        {
            var owner = ctx.Token;
            if (inventoryController == null)
            {
                Progress.MarkInventoryTutorialDone();
                yield break;
            }
            inventoryController.BeginTutorial(owner);
            ctx.RegisterUndo(() =>
            {
                inventoryController.EndTutorial(owner);
                if (notices != null) notices.HideHint(owner);
            });
            if (notices != null) notices.ShowHint(owner, TutorialOpenHint, 0f); // I를 누를 때까지
            while (!inventoryController.IsOpen) yield return null;
            if (notices != null) notices.ShowHint(owner, TutorialInfoHint, tutorialHintSeconds);
            float t = 0f;
            while (inventoryController.IsOpen && t < tutorialHintSeconds) { t += Time.unscaledDeltaTime; yield return null; }
            if (inventoryController.IsOpen && notices != null) notices.ShowHint(owner, TutorialCloseHint, tutorialHintSeconds);
            while (inventoryController.IsOpen) yield return null;
            if (inventoryController.LastCloseReason == InventoryCloseReason.Forced) ctx.Fail("inventory was force-closed during the tutorial");
            if (notices != null) notices.HideHint(owner);
            inventoryController.EndTutorial(owner);
            Progress.MarkInventoryTutorialDone();
        }

        CutsceneScript BuildBridgeScript()
        {
            var s = new CutsceneScript("C0-GR-BRIDGE");
            s.Add(CutsceneStep.FadeOut(bridgeFadeSeconds));
            s.Add(CutsceneStep.Commit("bridge placed", CommitBridge));
            s.Add(CutsceneStep.Dialogue(dialogues.bridge));
            s.Add(CutsceneStep.FadeIn(bridgeFadeSeconds));
            s.AfterCommitFailure = CommitBridge;
            s.Finished = r =>
            {
                if (r == CutsceneResult.FailedBeforeCommit || !Progress.BridgePlaced || Progress.BridgeAfterLine) return;
                Progress.MarkBridgeAfterLine();
                PlayGameplay(dialogues.bridgeAfter);
            };
            return s;
        }

        CutsceneScript BuildDespairScript()
        {
            var s = new CutsceneScript("C0-GR-DESPAIR");
            s.Add(CutsceneStep.Dialogue(dialogues.despairA));
            s.Add(CutsceneStep.FadeOut(despairFadeSeconds, wait: false)); // "어떡해…"와 함께 눈이 감기며 암전
            s.Add(CutsceneStep.Dialogue(dialogues.despairCry));
            s.Add(CutsceneStep.Hold(blackoutHoldSeconds));
            s.Add(CutsceneStep.Commit("despair done", CommitDespair));
            s.Add(CutsceneStep.FadeIn(despairFadeSeconds));
            s.Add(CutsceneStep.Dialogue(dialogues.despairB));
            s.Finished = OnDespairFinished;
            return s;
        }

        CutsceneScript BuildCookieScript()
        {
            var s = new CutsceneScript("C0-GR-COOKIE");
            s.Add(CutsceneStep.Custom("eat motion (placeholder)", Wait(motionSeconds)));
            s.Add(CutsceneStep.Commit("cookie eaten", CommitCookie));
            s.Add(CutsceneStep.Dialogue(dialogues.cookie));
            s.AfterCommitFailure = CommitCookie;
            return s;
        }

        CutsceneScript BuildFloodScript()
        {
            var s = new CutsceneScript("C0-GR-FLOOD");
            s.Add(CutsceneStep.Custom("drink motion (placeholder)", Wait(motionSeconds)));
            s.Add(CutsceneStep.Dialogue(dialogues.potion));
            s.Add(CutsceneStep.Dialogue(dialogues.floodA));
            s.Add(CutsceneStep.FadeOut(floodFadeOutSeconds));
            s.Add(CutsceneStep.Commit("flooded", CommitFlood));
            s.Add(CutsceneStep.Hold(blackoutHoldSeconds));
            s.Add(CutsceneStep.FadeIn(floodFadeInSeconds));
            s.Add(CutsceneStep.Dialogue(dialogues.floodB));
            s.Add(CutsceneStep.CameraSnap(YawTowardMainDoor));
            s.Add(CutsceneStep.Dialogue(dialogues.floodC));
            s.AfterCommitFailure = CommitFlood;
            return s;
        }

        float YawTowardMainDoor()
        {
            if (mainDoor == null || player == null) return player != null ? player.FacingYaw : 0f;
            Vector3 d = mainDoor.position - player.transform.position;
            d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? player.FacingYaw : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        CutsceneScript BuildTeaspoonScript()
        {
            var s = new CutsceneScript("C0-GR-TEASPOON");
            s.Add(CutsceneStep.Dialogue(dialogues.teaspoon));
            s.Add(CutsceneStep.Commit("teaspoon acquired", CommitTeaspoon));
            s.Add(CutsceneStep.Notice(TeaspoonNotice, noticeSeconds));
            s.AfterCommitFailure = CommitTeaspoon;
            return s;
        }

        CutsceneScript BuildEscapeScript()
        {
            var s = new CutsceneScript("C0-GR-ESCAPE");
            s.Add(CutsceneStep.Dialogue(dialogues.teacup));
            s.Add(CutsceneStep.Custom("teacup ride", TeacupRide));
            s.Add(CutsceneStep.Dialogue(dialogues.escape));
            s.Add(CutsceneStep.FadeOut(whiteFadeSeconds));
            s.Add(CutsceneStep.Commit("escaped", CommitEscape));
            s.Add(CutsceneStep.Custom("next stage", NextStage));
            s.AfterCommitFailure = () =>
            {
                CommitEscape();
                if (completion != null) completion.HideCompletion();
                // 탈출이 확정된 방에는 더 할 일이 없으므로 막다른 상태로 두지 않고 초원 새 게임을 요청한다.
                if (director != null && !director.IsRestarting && !director.IsLoadRequested && !director.RequestNewGame(newGameScenePath))
                    Debug.LogError("[GiantRoomFlow] escape failed after commit and the new game fallback was refused: " + director.LastRestartError, this);
            };
            return s;
        }

        static Func<CutsceneContext, IEnumerator> Wait(float seconds) => _ => WaitRoutine(seconds);

        static IEnumerator WaitRoutine(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        /// <summary>
        /// 티컵 자동 이동(U-8): 짧은 암전 사이에 앨리스를 컵 안에 세우고, 컵과 함께 물 위 경유점을 따라 대문까지 이동한 뒤 흰 화면으로 넘어간다.
        /// 실패·중단 때는 컵·앨리스 위치와 이동 제어, 흰 화면을 되돌린다. 수동 조종 없음.
        /// </summary>
        IEnumerator TeacupRide(CutsceneContext ctx)
        {
            TeacupRideCompleted = false;
            TeacupRideDistance = 0f;
            if (teacup == null || mainDoor == null || player == null || fader == null)
            {
                ctx.Fail("teacup ride is missing references");
                yield break;
            }
            var body = player.GetComponent<CharacterController>();
            Vector3 cupStart = teacup.position;
            Quaternion cupRot = teacup.rotation;
            Vector3 playerStart = player.transform.position;
            float yawStart = player.FacingYaw;
            bool manualBefore = player.ManualSimulation;
            FadeHandle cut = null;
            ctx.RegisterUndo(() =>
            {
                if (teacup != null) teacup.SetPositionAndRotation(cupStart, cupRot);
                if (completion != null) completion.SetWhite(0f);
                if (player != null)
                {
                    player.ManualSimulation = manualBefore;
                    if (body != null) body.enabled = true;
                    player.Teleport(playerStart, yawStart);
                    if (playerCamera != null) playerCamera.SnapBehind(yawStart);
                }
                if (fader != null && cut != null) fader.ReleaseIfCurrent(cut);
            });

            // 1. 짧은 암전 사이에 컵에 태운다(컷 편집).
            cut = fader.FadeOut(0.4f);
            while (!cut.IsDone) yield return null;
            if (cut.Status != FadeStatus.Completed) { ctx.Fail("ride cut blackout was " + cut.Status); yield break; }

            var path = new List<Vector3> { cupStart };
            foreach (var w in escapeWaypoints)
                if (w != null) path.Add(new Vector3(w.position.x, cupStart.y, w.position.z));
            path.Add(new Vector3(mainDoor.position.x, cupStart.y, mainDoor.position.z));

            player.ManualSimulation = true;
            if (body != null) body.enabled = false;
            Vector3 feetOffset = Vector3.up * teacupFeetOffset;
            float yaw = YawOf(path[1] - path[0], yawStart);
            player.transform.SetPositionAndRotation(cupStart + feetOffset, Quaternion.Euler(0f, yaw, 0f));
            if (playerCamera != null) playerCamera.SnapBehind(yaw);

            var reveal = fader.ReleaseIfCurrent(cut, 0.4f);
            cut = reveal;
            while (reveal != null && !reveal.IsDone) yield return null;

            // 2. 경유점을 따라 일정 속도로 이동(노 젓기 모션 자리).
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 from = path[i - 1], to = path[i];
                float len = Vector3.Distance(from, to);
                float target = YawOf(to - from, yaw);
                float travelled = 0f;
                while (travelled < len)
                {
                    float step = teacupSpeed * Time.deltaTime;
                    travelled = Mathf.Min(len, travelled + step);
                    Vector3 pos = Vector3.Lerp(from, to, len <= 0f ? 1f : travelled / len);
                    yaw = Mathf.MoveTowardsAngle(yaw, target, 120f * Time.deltaTime);
                    teacup.position = pos;
                    player.transform.SetPositionAndRotation(pos + feetOffset, Quaternion.Euler(0f, yaw, 0f));
                    TeacupRideDistance += step;
                    // 마지막 구간 끝 무렵 흰 화면으로(문 밖 빛)
                    if (i == path.Count - 1 && completion != null && len - travelled < teacupSpeed * whiteFadeSeconds)
                        completion.SetWhite(1f - (len - travelled) / Mathf.Max(0.01f, teacupSpeed * whiteFadeSeconds));
                    yield return null;
                }
            }
            if (completion != null) completion.SetWhite(1f);
            TeacupRideCompleted = true;
        }

        static float YawOf(Vector3 d, float fallback)
        {
            d.y = 0f;
            return d.sqrMagnitude < 1e-6f ? fallback : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// 탈출 확정 뒤 다음 스테이지(마력숲)를 불러온다(Step 11 D10). 요청이 거절되거나 로드가 실패하면 기존 임시 완료 화면(U-9)으로 대체한다.
        /// 둘을 함께 보이지 않는다: 로드 요청이 받아들여진 동안에는 완료 화면을 띄우지 않고, 실패가 확인된 뒤에만 띄운다.
        /// 화면은 탈출 암전(흰 화면 → 검은 화면) 그대로 넘기며, 마력숲은 첫 프레임부터 암전으로 시작한다.
        /// </summary>
        IEnumerator NextStage(CutsceneContext ctx)
        {
            if (director != null && !string.IsNullOrEmpty(nextStageScenePath))
            {
                ctx.ExpectsStageLeave = true;
                if (director.RequestLoad(nextStageScenePath))
                {
                    NextStageLoadRequested = true;
                    while (director != null && (director.IsRestarting || director.IsLoadRequested)) yield return null;
                }
                ctx.ExpectsStageLeave = false;
                Debug.LogWarning("[GiantRoomFlow] next stage load was refused or failed (" + (director != null ? director.LastRestartError : "director destroyed") + "); showing the temporary completion screen instead.", this);
            }
            UsedCompletionFallback = true;
            var e = CompletionScreen(ctx);
            while (e.MoveNext()) yield return e.Current;
        }

        /// <summary>임시 완료 화면(U-9): Enter로 초원 새 게임을 요청한다. 요청 뒤에는 씬 전환을 기다린다. Step 11부터는 다음 스테이지 로드 실패 때의 대체 경로.</summary>
        IEnumerator CompletionScreen(CutsceneContext ctx)
        {
            if (completion != null)
            {
                completion.ShowCompletion();
                completion.SetWhite(0f);
            }
            ctx.RegisterUndo(() => { if (completion != null) completion.HideCompletion(); WaitingForNewGame = false; });
            WaitingForNewGame = true;
            var guard = new JumpReleaseGuard();
            guard.Arm(); // 마지막 대사를 넘긴 키가 남아 있어도 바로 쓰지 않는다
            while (true)
            {
                bool pressed;
                if (NewGamePressedForTests != null) pressed = NewGamePressedForTests();
                else
                {
                    var k = Keyboard.current;
                    bool held = k != null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed);
                    bool down = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
                    pressed = guard.Filter(held, down);
                }
                if (pressed) break;
                yield return null;
            }
            // 탈출은 이미 확정됐으므로 새 게임 요청이 거절·실패해도 방으로 되돌리지 않고 완료 화면에서 Enter로 다시 시도한다.
            while (true)
            {
                if (director == null)
                {
                    ctx.Fail("new game load: director destroyed");
                    yield break;
                }
                ctx.ExpectsStageLeave = true;
                if (director.RequestNewGame(newGameScenePath))
                {
                    if (completion != null) completion.ShowLoading();
                    while (director != null && (director.IsRestarting || director.IsLoadRequested)) yield return null;
                }
                ctx.ExpectsStageLeave = false;
                NewGameRetryCount++;
                Debug.LogWarning("[GiantRoomFlow] new game load did not start or failed (" + (director != null ? director.LastRestartError : "director destroyed") + "). Waiting for Enter to retry.", this);
                if (completion != null) completion.ShowCompletion();
                guard.Arm();
                while (true)
                {
                    bool again;
                    if (NewGamePressedForTests != null) again = NewGamePressedForTests();
                    else
                    {
                        var k = Keyboard.current;
                        bool held = k != null && (k.enterKey.isPressed || k.numpadEnterKey.isPressed);
                        bool down = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
                        again = guard.Filter(held, down);
                    }
                    if (again) break;
                    yield return null;
                }
            }
        }

        /// <summary>진단: 완료 화면에서 새 게임 요청을 다시 기다린 횟수.</summary>
        public int NewGameRetryCount { get; private set; }

        // ------------------------------------------------------------------ 개발 도구용 단계 이동(같은 확정 메서드 사용, 연출 없음)

        public enum DevStage
        {
            Doors = 0,
            Table = 1,
            Ruler = 2,
            Bridge = 3,
            Despair = 4,
            Cookie = 5,
            Flood = 6,
            Teaspoon = 7,
            Teacup = 8,
        }

        /// <summary>진행을 이 단계 직전까지 확정 메서드로 앞당긴다(되돌리지 않음). 연출 실행 중·떠나는 중에는 false.</summary>
        public bool DevAdvanceTo(DevStage stage)
        {
            if (cutscenes != null && cutscenes.IsRunning) return false;
            if (director == null || !director.HasGameplayStarted || director.IsRestarting || director.IsLoadRequested) return false;
            if (inventoryController != null && inventoryController.IsOpen) inventoryController.Close(InventoryCloseReason.Forced);
            var p = Progress;
            if (stage >= DevStage.Table) { CommitBigDoor(); CommitSmallDoor(); p.MarkPostDoorLines(); }
            if (stage >= DevStage.Bridge) { CommitRuler(); p.MarkInventoryTutorialDone(); }
            if (stage >= DevStage.Despair) { CommitBridge(); p.MarkBridgeAfterLine(); }
            if (stage >= DevStage.Cookie) CommitDespair();
            if (stage >= DevStage.Flood) CommitCookie();
            if (stage >= DevStage.Teaspoon) CommitFlood();
            if (stage >= DevStage.Teacup) CommitTeaspoon();
            ApplyView();
            SyncObjective();
            RefreshTargets();
            return true;
        }

        /// <summary>단계 출발 위치(마커 기준). 없으면 false.</summary>
        public bool TryGetDevStageAnchor(DevStage stage, out Vector3 anchor)
        {
            Transform t = stage switch
            {
                DevStage.Doors => targets.bigDoor != null ? targets.bigDoor.transform : null,
                DevStage.Table => zones.table != null ? zones.table.transform : null,
                DevStage.Ruler => targets.ruler != null ? targets.ruler.transform : null,
                DevStage.Bridge => targets.bridge != null ? targets.bridge.transform : null,
                DevStage.Despair => zones.bridgeCrossed != null ? zones.bridgeCrossed.transform : null,
                DevStage.Cookie => targets.cookie != null ? targets.cookie.transform : null,
                DevStage.Flood => targets.potion != null ? targets.potion.transform : null,
                DevStage.Teaspoon => targets.teaspoon != null ? targets.teaspoon.transform : null,
                DevStage.Teacup => targets.teacup != null ? targets.teacup.transform : null,
                _ => null,
            };
            anchor = t != null ? t.position : default;
            return t != null;
        }

        /// <summary>마커 주변에서 플레이어가 설 수 있는 위치를 찾는다(낙하 복구와 같은 판정). 침수 위험 영역 제외.</summary>
        public bool TryFindStandSpot(Vector3 anchor, float minRadius, float maxRadius, out Vector3 feet)
        {
            feet = default;
            if (recovery == null) return false;
            Physics.SyncTransforms();
            for (float r = minRadius; r <= maxRadius + 1e-3f; r += 0.4f)
            {
                int n = r <= 0f ? 1 : 16;
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    Vector3 top = anchor + new Vector3(Mathf.Sin(a) * r, 2.5f, Mathf.Cos(a) * r);
                    if (!Physics.Raycast(top, Vector3.down, out var hit, 6f, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (player != null && hit.collider.transform.IsChildOf(player.transform)) continue;
                    if (recovery.IsPositionUsable(hit.point, out _))
                    {
                        feet = hit.point;
                        return true;
                    }
                }
            }
            return false;
        }

        public override string ToString() => Progress.ToString();
    }
}
