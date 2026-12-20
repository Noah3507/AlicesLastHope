using System.Collections.Generic;
using System.Linq;
using System.Text;
using AliceGiantRoom;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Inventory;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 거인의 방 7-2 상호작용·퍼즐·탈출 구성(GiantRoomSceneBuilder가 호출). 맵 마커 위치에 Interactable을 만들고(singleUse 끔, U-7 문구),
    /// 진행 구역·침수 안전 지점·티컵 경로를 두고, GameHud 프리팹을 바꾸지 않도록 별도 캔버스에 알림·인벤토리·완료 화면을 만든 뒤 GiantRoomFlow에 연결한다.
    /// </summary>
    public static class GiantRoomInteractionBuilder
    {
        /// <summary>알림·튜토리얼 안내·인벤토리·흰 화면 캔버스. GameHud(100: 암전·대사)보다 아래라 암전과 대사가 위에 그려진다.</summary>
        public const int StageHudSortingOrder = 99;
        /// <summary>임시 완료 화면 캔버스(U-9). 탈출 암전 위에 그린다.</summary>
        public const int CompletionSortingOrder = 110;
        public const string InteractionRootName = "GiantRoomInteractions";

        public const string BigDoorPrompt = "큰 문 조사하기";
        public const string SmallDoorPrompt = "작은 문 조사하기";
        public const string RulerPrompt = "접이식 자 줍기";
        public const string BridgePrompt = "자로 다리 놓기";
        public const string CookiePrompt = "쿠키 먹기";
        public const string PotionPrompt = "물약 마시기";
        public const string TeaspoonPrompt = "티스푼 줍기";
        public const string TeacupPrompt = "티컵 타기";

        const string Markers = "GiantRoom/LevelMarkers/";
        const string FieldRulerPath = "GiantRoom/BridgeState/Bridge_BeforePlacement/ENV_Ruler_01";
        const string CookiePath = "GiantRoom/DryState/EatMe_ChocoCookie_01";
        const string BottlePath = "GiantRoom/DryState/DrinkMe_Bottle";
        const string TeaspoonPath = "GiantRoom/FloodedState/ENV_Teaspoon_02_Red_Flooded";
        const string TeacupPath = "GiantRoom/FloodedState/ENV_TeaSet_Table_2_Saucer_Flooded/ENV_TeaSet_Table_2_Cup_Flooded";

        /// <summary>
        /// 티컵 자동 이동 경유점 xz [임시 7-2, Q-099]. 높이는 컵 높이를 쓴다. 침수 상태에서 컵 반경 구체 검사로 가구와 부딪히지 않는지 빌드 로그에 남긴다.
        /// 마지막 점은 대문(StageExit) 바로 앞이며 흰 화면으로 덮인다.
        /// </summary>
        public static readonly Vector2[] EscapeWaypointsXZ =
        {
            new(-27.0f, 36.5f),
            new(-23.0f, 26.0f),
            new(-19.0f, 13.0f),
            new(-17.0f, 6.0f),
        };

        public sealed class Context
        {
            public Scene scene;
            public GameObject flowRoot;
            public Chapter0Director director;
            public FallRecovery recovery;
            public DialogueRunner runner;
            public GameHud hud;
            public Chapter0HudPresenter presenter;
            public GiantRoomView view;
            public GiantRoomState mapState;
            public PlayerController player;
            public PlayerCameraController playerCamera;
            public FadeTuning fadeTuning;
            public PlayerLockOn lockOn;
        }

        public static GiantRoomFlow Build(Context c, StringBuilder log)
        {
            var dialogues = GiantRoomDataBuilder.BuildAll();
            var ruler = GiantRoomDataBuilder.LoadRuler();
            var teaspoon = GiantRoomDataBuilder.LoadTeaspoon();
            if (ruler == null || teaspoon == null) throw new System.InvalidOperationException("Item definitions missing");
            var fontSet = c.hud.FontSet;

            // 1. 아이템 표시 대상(획득·섭취 시 숨김).
            var fieldRuler = Require(c.scene, FieldRulerPath);
            var cookie = Require(c.scene, CookiePath);
            var bottle = Require(c.scene, BottlePath);
            var spoon = Require(c.scene, TeaspoonPath);
            var cup = Require(c.scene, TeacupPath);
            var so = new SerializedObject(c.view);
            so.FindProperty("fieldRuler").objectReferenceValue = fieldRuler.gameObject;
            so.FindProperty("cookie").objectReferenceValue = cookie.gameObject;
            so.FindProperty("floodedTeaspoon").objectReferenceValue = spoon.gameObject;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 2. 상호작용 대상(마커 위치, 시선 기준점은 물체 위).
            var root = new GameObject(InteractionRootName);
            root.transform.SetParent(c.flowRoot.transform, false);
            var targets = new Dictionary<string, Interactable>
            {
                ["bigDoor"] = Target(root.transform, c.scene, "Interact_Door_Large", BigDoorPrompt, 3.5f, 1.0f, 1.5f, null, 1.6f, log),
                ["smallDoor"] = Target(root.transform, c.scene, "Interact_Door_Small", SmallDoorPrompt, 3.0f, 1.0f, 1.5f, null, 1.2f, log),
                ["ruler"] = Target(root.transform, c.scene, "Interact_Ruler", RulerPrompt, 2.2f, 1.0f, 1.5f, fieldRuler, 0.15f, log),
                ["bridge"] = Target(root.transform, c.scene, "Interact_BridgePlacement", BridgePrompt, 1.6f, 0.5f, 2.2f, null, 1.6f, log),
                // 쿠키는 여러 개가 겹쳐 놓여 있어(06이 01보다 높음) 묶음 전체 위를 시선 기준점으로 삼는다(옆 쿠키 콜라이더가 가시선을 막지 않게).
                ["cookie"] = Target(root.transform, c.scene, "Interact_Cookie", CookiePrompt, 1.8f, 1.0f, 1.5f, cookie.parent, 0.15f, log, "EatMe_ChocoCookie"),
                ["potion"] = Target(root.transform, c.scene, "Interact_Potion", PotionPrompt, 1.8f, 1.0f, 1.5f, bottle, 0.15f, log),
                ["teaspoon"] = Target(root.transform, c.scene, "Interact_Teaspoon", TeaspoonPrompt, 2.4f, 1.0f, 1.5f, spoon, 0.15f, log),
                ["teacup"] = Target(root.transform, c.scene, "Interact_Teacup", TeacupPrompt, 2.4f, 1.0f, 1.5f, cup, 0.15f, log),
            };
            ConfigureBigDoor(targets["bigDoor"], c.scene, log);

            // 3. 지점: 대문, 침수 안전 지점, 티컵 경로.
            var exit = Require(c.scene, Markers + "StageExit");
            var floodSafe = new GameObject("FloodSafeSpot").transform;
            floodSafe.SetParent(root.transform, false);
            floodSafe.position = FloodSafeSpot(c.scene, log);
            var waypointsRoot = new GameObject("EscapeWaypoints").transform;
            waypointsRoot.SetParent(root.transform, false);
            float cupY = cup.position.y;
            var waypoints = new List<Transform>();
            for (int i = 0; i < EscapeWaypointsXZ.Length; i++)
            {
                var w = new GameObject("Waypoint_" + i).transform;
                w.SetParent(waypointsRoot, false);
                w.position = new Vector3(EscapeWaypointsXZ[i].x, cupY, EscapeWaypointsXZ[i].y);
                waypoints.Add(w);
            }
            CheckEscapePath(c, cup, waypoints, exit, log);

            // 4. 스테이지 HUD(별도 캔버스, GameHud 프리팹 수정 없음).
            var hudCanvas = Canvas("GiantRoomHud", StageHudSortingOrder);
            var notices = BuildNoticeView(hudCanvas.transform, fontSet, c.runner, c.hud.ScreenFader);
            var inventoryView = BuildInventoryView(hudCanvas.transform, fontSet);
            var white = BuildWhite(hudCanvas.transform);
            var completionCanvas = Canvas("GiantRoomCompletion", CompletionSortingOrder);
            var completion = BuildCompletion(completionCanvas.transform, fontSet, white);
            PlayerPrototypeBuilder.SetRef(c.presenter, "noticeView", notices);
            log.AppendLine($"Stage HUD canvases: GiantRoomHud order {StageHudSortingOrder} (notice/hint, inventory 640x640, white), GiantRoomCompletion order {CompletionSortingOrder}");

            // 5. 인벤토리·연출 실행기·흐름.
            var inventory = c.player.gameObject.AddComponent<PlayerInventory>();
            var inventoryController = c.flowRoot.AddComponent<InventoryController>();
            Set(inventoryController, ("inventory", inventory), ("view", inventoryView), ("director", c.director), ("player", c.player),
                ("recovery", c.recovery), ("dialogueRunner", c.runner), ("fader", c.hud.ScreenFader));
            var cutscenes = c.flowRoot.AddComponent<StageCutsceneRunner>();
            Set(cutscenes, ("director", c.director), ("recovery", c.recovery), ("lockOn", c.lockOn), ("dialogueRunner", c.runner),
                ("fader", c.hud.ScreenFader), ("fadeTuning", c.fadeTuning), ("player", c.player), ("playerCamera", c.playerCamera),
                ("noticeView", notices), ("inventory", inventoryController));

            var flow = c.flowRoot.AddComponent<GiantRoomFlow>();
            Set(flow, ("director", c.director), ("cutscenes", cutscenes), ("dialogueRunner", c.runner), ("view", c.view),
                ("inventory", inventory), ("inventoryController", inventoryController), ("notices", notices), ("completion", completion),
                ("recovery", c.recovery), ("player", c.player), ("playerCamera", c.playerCamera), ("fader", c.hud.ScreenFader),
                ("rulerItem", ruler), ("teaspoonItem", teaspoon), ("mainDoor", exit), ("floodSafeSpot", floodSafe), ("teacup", cup));
            var flowSo = new SerializedObject(flow);
            foreach (var kv in targets) flowSo.FindProperty("targets." + kv.Key).objectReferenceValue = kv.Value;
            flowSo.FindProperty("zones.desk").objectReferenceValue = RequireBox(c.scene, "Dialogue_DeskArrival");
            flowSo.FindProperty("zones.rulerNear").objectReferenceValue = RequireBox(c.scene, "Dialogue_RulerNear");
            flowSo.FindProperty("zones.table").objectReferenceValue = RequireBox(c.scene, "Dialogue_TableArrival");
            flowSo.FindProperty("zones.bridgeCrossed").objectReferenceValue = RequireBox(c.scene, "Event_BridgeCrossed");
            var wp = flowSo.FindProperty("escapeWaypoints");
            wp.arraySize = waypoints.Count;
            for (int i = 0; i < waypoints.Count; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = waypoints[i];
            foreach (var field in typeof(GiantRoomDialogues).GetFields())
            {
                var value = field.GetValue(dialogues) as DialogueSequence;
                if (value == null) throw new System.InvalidOperationException("Dialogue missing: " + field.Name);
                flowSo.FindProperty("dialogues." + field.Name).objectReferenceValue = value;
            }
            flowSo.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine("GiantRoomFlow wired: 8 interactables, 4 zones, " + waypoints.Count + " escape waypoints, " +
                           typeof(GiantRoomDialogues).GetFields().Length + " dialogue sequences, items " + ruler.id + "/" + teaspoon.id);
            return flow;
        }

        static Interactable Target(Transform parent, Scene scene, string marker, string prompt, float radius, float below, float above,
            Transform lookAt, float lookOffset, StringBuilder log, string childPrefix = null)
        {
            var m = Require(scene, Markers + marker);
            var go = new GameObject("Target_" + marker.Replace("Interact_", ""));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(m.position, m.rotation);
            var look = new GameObject("LookPoint").transform;
            look.SetParent(go.transform, false);
            Vector3 lookPos = m.position + Vector3.up * lookOffset;
            if (lookAt != null)
            {
                var r = lookAt.GetComponentsInChildren<Renderer>(true)
                    .Where(x => childPrefix == null || x.name.StartsWith(childPrefix)).ToArray();
                if (r.Length > 0)
                {
                    var b = r[0].bounds;
                    foreach (var x in r.Skip(1)) b.Encapsulate(x.bounds);
                    lookPos = new Vector3(b.center.x, b.max.y + lookOffset, b.center.z);
                }
            }
            look.position = lookPos;
            var target = go.AddComponent<Interactable>();
            var so = new SerializedObject(target);
            so.FindProperty("promptText").stringValue = prompt;
            so.FindProperty("approachRadius").floatValue = radius;
            so.FindProperty("heightBelow").floatValue = below;
            so.FindProperty("heightAbove").floatValue = above;
            so.FindProperty("lookPoint").objectReferenceValue = look;
            so.FindProperty("requireCameraAim").boolValue = true;
            so.FindProperty("requireLineOfSight").boolValue = true;
            so.FindProperty("singleUse").boolValue = false;
            so.FindProperty("interactable").boolValue = false; // GiantRoomFlow가 진행 조건에 따라 켠다
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"Interactable {go.name} '{prompt}' @ {m.position:F2} r {radius} h -{below}/+{above} look {lookPos:F2}");
            return target;
        }

        /// <summary>
        /// 큰 문 전용 감지(7-2 사용자 검수): 마커 기준 시선점이 문 앞 1.9m 허공(z 4.0)에 떠 있어, 문에 붙으면 그 점이 플레이어·카메라 뒤로 가서 안내가 사라졌다.
        /// 시선 기준점을 문 앞면(문짝·문틀 앞 0.15m) 위 여러 점(가로 3 × 높이 2)으로 바꾸고, 접근 원기둥을 문 쪽으로 당겨 문 폭 전체에 붙어도 들어오게 한다.
        /// 다른 대상과 전체 상호작용 거리·각도는 바꾸지 않는다. 가시선 검사는 그대로라 벽 너머에서는 안내되지 않는다.
        /// </summary>
        internal const float BigDoorApproachRadius = 4.2f;
        internal const float BigDoorFaceOffset = 0.15f;
        internal const float BigDoorCenterFromFace = 1.2f;
        internal static readonly float[] BigDoorLookHeights = { 1.0f, 2.6f };
        internal const float BigDoorEdgeInset = 1.0f;

        static void ConfigureBigDoor(Interactable target, Scene scene, StringBuilder log)
        {
            var leaf = Require(scene, "GiantRoom/DryState/Door_Main_Leaf").GetComponent<Renderer>();
            var frame = Require(scene, "GiantRoom/CommonEnvironment/Door_Main_Frame").GetComponent<Renderer>();
            var lb = leaf.bounds;
            float boundsFaceZ = Mathf.Max(lb.max.z, frame.bounds.max.z) + BigDoorFaceOffset; // 문은 방 안쪽(+z)을 향한다
            var marker = target.transform;
            float floorY = marker.position.y;
            Physics.SyncTransforms();
            // 바라보는 지점은 앨리스를 실제로 막는 면(콜라이더) 바로 앞에 둔다. 렌더러 경계 앞에 두면 문 안쪽 오목한 곳까지 들어간 앨리스 등 뒤가 된다(7-2 검수 후 교차 검수).
            float SolidFaceZ(float x, float y)
            {
                var from = new Vector3(x, y, boundsFaceZ + 3f);
                return Physics.Raycast(from, Vector3.back, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? hit.point.z + BigDoorFaceOffset * 0.35f
                    : boundsFaceZ;
            }
            float centerFace = SolidFaceZ(lb.center.x, floorY + 1.6f);
            var center = new GameObject("ApproachCenter").transform;
            center.SetParent(marker, false);
            center.position = new Vector3(lb.center.x, floorY, centerFace + BigDoorCenterFromFace);
            var look = marker.Find("LookPoint");
            look.position = new Vector3(lb.center.x, floorY + 1.6f, centerFace);
            var extras = new List<Transform>();
            var faces = new List<string>();
            float[] xs = { lb.min.x + BigDoorEdgeInset, lb.center.x, lb.max.x - BigDoorEdgeInset };
            foreach (float h in BigDoorLookHeights)
                foreach (float x in xs)
                {
                    float z = SolidFaceZ(x, floorY + h);
                    var t = new GameObject($"LookPoint_{extras.Count + 1}").transform;
                    t.SetParent(marker, false);
                    t.position = new Vector3(x, floorY + h, z);
                    extras.Add(t);
                    faces.Add(z.ToString("F2"));
                }
            var so = new SerializedObject(target);
            so.FindProperty("approachCenter").objectReferenceValue = center;
            so.FindProperty("approachRadius").floatValue = BigDoorApproachRadius;
            var arr = so.FindProperty("extraLookPoints");
            arr.arraySize = extras.Count;
            for (int i = 0; i < extras.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = extras[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine($"Big door: renderer face z {boundsFaceZ:F2}, solid face z {centerFace:F2} (points z {string.Join("/", faces)}; leaf x {lb.min.x:F2}..{lb.max.x:F2}), approach {center.position:F2} r {BigDoorApproachRadius} (was marker {marker.position:F2} r 3.5), look {look.position:F2} + {extras.Count} face points");
        }

        /// <summary>침수 후 복구 지점: 다리 건너편 탁자 위(Event_BridgeCrossed 바로 아래 바닥). 침수 상태에서도 그대로인 원형 탁자 상판.</summary>
        static Vector3 FloodSafeSpot(Scene scene, StringBuilder log)
        {
            var marker = Require(scene, Markers + "Event_BridgeCrossed");
            Physics.SyncTransforms();
            var origin = new Vector3(marker.position.x, marker.position.y + 3f, marker.position.z);
            Vector3 spot = new(marker.position.x, -7.41f, marker.position.z);
            var hits = Physics.RaycastAll(origin, Vector3.down, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => h.collider.gameObject.scene == scene).OrderBy(h => h.distance).ToArray();
            if (hits.Length > 0) spot = hits[0].point;
            log.AppendLine($"FloodSafeSpot {spot:F2} (ground: {(hits.Length > 0 ? HierarchyPath(hits[0].collider.transform) : "none, fallback table top")})");
            return spot;
        }

        /// <summary>침수 상태로 잠시 바꿔 컵 크기 구체로 티컵 경로를 검사하고 결과를 남긴다(경로 수정 판단용, 빌드는 막지 않음).</summary>
        static void CheckEscapePath(Context c, Transform cup, List<Transform> waypoints, Transform exit, StringBuilder log)
        {
            c.mapState.SetState(true, true);
            try
            {
                Physics.SyncTransforms();
                var points = new List<Vector3> { cup.position };
                points.AddRange(waypoints.Select(w => w.position));
                points.Add(new Vector3(exit.position.x, cup.position.y, exit.position.z));
                const float radius = 0.7f;
                Vector3 lift = Vector3.up * 0.9f; // 컵 중심 높이(수면 위)
                int blocked = 0;
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    Vector3 a = points[i] + lift, b = points[i + 1] + lift;
                    var hits = Physics.SphereCastAll(a, radius, (b - a).normalized, Vector3.Distance(a, b), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider.gameObject.scene == c.scene && !h.collider.transform.IsChildOf(cup) && !h.collider.transform.IsChildOf(cup.parent))
                        .ToArray();
                    foreach (var h in hits.Where(h => h.distance > 0f).Take(4))
                    {
                        blocked++;
                        log.AppendLine($"Escape path segment {i} hits {HierarchyPath(h.collider.transform)} at {h.point:F2}");
                    }
                }
                log.AppendLine($"Escape path {string.Join(" -> ", points.Select(p => p.ToString("F1")))}: {(blocked == 0 ? "clear" : blocked + " hit(s)")}");
            }
            finally
            {
                c.mapState.SetState(false, false);
                Physics.SyncTransforms();
            }
        }

        // ---------- UI ----------

        internal static GameObject Canvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return go; // 키보드 전용(U-6): GraphicRaycaster 없음
        }

        internal static readonly Color Cream = new(1f, 0.957f, 0.851f, 1f); // #FFF4D9(상호작용 안내와 같은 글자색)
        internal static readonly Color Gold = new(0.85f, 0.75f, 0.52f, 1f);
        internal static readonly Color Muted = new(0.82f, 0.78f, 0.70f, 1f);

        internal static StageNoticeView BuildNoticeView(Transform canvas, UiFontSet fontSet, DialogueRunner runner, ScreenFader fader)
        {
            var root = HudObjectiveUiBuilder.CreateUi("StageNoticeView", canvas);
            HudObjectiveUiBuilder.Stretch(root);

            // 알림: 중앙 상단(목표 양피지 아래), 반투명 검정 받침.
            var notice = HudObjectiveUiBuilder.CreateUi("Notice", root);
            notice.anchorMin = notice.anchorMax = new Vector2(0.5f, 1f);
            notice.pivot = new Vector2(0.5f, 1f);
            notice.sizeDelta = new Vector2(760f, 64f);
            notice.anchoredPosition = new Vector2(0f, -230f);
            var noticeGroup = notice.gameObject.AddComponent<CanvasGroup>();
            Backing(notice, 0.6f);
            var noticeText = HudObjectiveUiBuilder.CreateText("Text", notice, fontSet, UiTextRole.Role.Body, 30f, Cream);
            HudObjectiveUiBuilder.Stretch(noticeText.rectTransform);
            noticeText.alignment = TextAlignmentOptions.Center;

            // 튜토리얼 안내: 화면 중앙 오른쪽(인벤토리 창 640과 겹치지 않음).
            var hint = HudObjectiveUiBuilder.CreateUi("Hint", root);
            hint.anchorMin = hint.anchorMax = new Vector2(1f, 0.5f);
            hint.pivot = new Vector2(1f, 0.5f);
            hint.sizeDelta = new Vector2(440f, 120f);
            hint.anchoredPosition = new Vector2(-40f, 0f);
            var hintGroup = hint.gameObject.AddComponent<CanvasGroup>();
            Backing(hint, 0.6f);
            var hintText = HudObjectiveUiBuilder.CreateText("Text", hint, fontSet, UiTextRole.Role.Body, 26f, Cream);
            var hr = hintText.rectTransform;
            HudObjectiveUiBuilder.Stretch(hr);
            hr.offsetMin = new Vector2(20f, 12f);
            hr.offsetMax = new Vector2(-20f, -12f);
            hintText.textWrappingMode = TextWrappingModes.Normal;
            hintText.alignment = TextAlignmentOptions.MidlineLeft;

            var view = root.gameObject.AddComponent<StageNoticeView>();
            Set(view, ("noticeGroup", noticeGroup), ("noticeText", noticeText), ("hintGroup", hintGroup), ("hintText", hintText),
                ("dialogueRunner", runner), ("fader", fader));
            noticeGroup.alpha = 0f;
            hintGroup.alpha = 0f;
            return view;
        }

        internal static void Backing(RectTransform rect, float alpha)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, alpha);
            image.raycastTarget = false;
        }

        internal static InventoryView BuildInventoryView(Transform canvas, UiFontSet fontSet)
        {
            var root = HudObjectiveUiBuilder.CreateUi("InventoryView", canvas);
            HudObjectiveUiBuilder.Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var panel = HudObjectiveUiBuilder.CreateUi("Panel", root);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(640f, 640f);
            panel.anchoredPosition = Vector2.zero;
            var panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.sprite = HudObjectiveUiBuilder.LoadSprite(GiantRoomDataBuilder.PanelSpritePath);
            panelImage.preserveAspect = true;
            panelImage.raycastTarget = false;

            var title = HudObjectiveUiBuilder.CreateText("Title", panel, fontSet, UiTextRole.Role.Title, 38f, Gold);
            HudObjectiveUiBuilder.PlaceCentered(title.rectTransform, new Vector2(0f, -78f), new Vector2(480f, 56f));
            title.alignment = TextAlignmentOptions.Center;

            var divider = HudObjectiveUiBuilder.CreateUi("Divider", panel);
            divider.anchorMin = divider.anchorMax = new Vector2(0.5f, 1f);
            divider.pivot = new Vector2(0.5f, 0.5f);
            divider.sizeDelta = new Vector2(540f, 360f); // 원본 1500×1000(선은 가운데): 폭 540에 맞춘 비율
            divider.anchoredPosition = new Vector2(0f, -122f);
            var dividerImage = divider.gameObject.AddComponent<Image>();
            dividerImage.sprite = HudObjectiveUiBuilder.LoadSprite(GiantRoomDataBuilder.DividerSpritePath);
            dividerImage.preserveAspect = true;
            dividerImage.raycastTarget = false;

            var empty = HudObjectiveUiBuilder.CreateText("Empty", panel, fontSet, UiTextRole.Role.Body, 26f, Muted);
            HudObjectiveUiBuilder.PlaceCentered(empty.rectTransform, new Vector2(0f, -320f), new Vector2(520f, 40f));
            empty.alignment = TextAlignmentOptions.Center;

            var rows = HudObjectiveUiBuilder.CreateUi("Rows", panel);
            rows.anchorMin = new Vector2(0f, 1f);
            rows.anchorMax = new Vector2(1f, 1f);
            rows.pivot = new Vector2(0.5f, 1f);
            rows.offsetMin = new Vector2(70f, -590f);
            rows.offsetMax = new Vector2(-70f, -150f);

            var row = HudObjectiveUiBuilder.CreateUi("RowTemplate", rows);
            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(0f, InventoryRowHeight);
            row.anchoredPosition = Vector2.zero;
            var icon = HudObjectiveUiBuilder.CreateUi("Icon", row);
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.sizeDelta = new Vector2(80f, 80f);
            icon.anchoredPosition = new Vector2(0f, 0f);
            var iconImage = icon.gameObject.AddComponent<Image>();
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            iconImage.enabled = false; // 아이콘 미제작: 이름 문구로 표시
            var name = HudObjectiveUiBuilder.CreateText("Name", row, fontSet, UiTextRole.Role.Title, 30f, Cream);
            var nr = name.rectTransform;
            nr.anchorMin = new Vector2(0f, 1f);
            nr.anchorMax = new Vector2(1f, 1f);
            nr.pivot = new Vector2(0f, 1f);
            nr.offsetMin = new Vector2(0f, -46f);
            nr.offsetMax = new Vector2(-48f, -6f);
            name.alignment = TextAlignmentOptions.MidlineLeft;
            var desc = HudObjectiveUiBuilder.CreateText("Description", row, fontSet, UiTextRole.Role.Body, 21f, Muted);
            var dr = desc.rectTransform;
            dr.anchorMin = new Vector2(0f, 0f);
            dr.anchorMax = new Vector2(1f, 1f);
            dr.offsetMin = new Vector2(0f, 4f);
            dr.offsetMax = new Vector2(0f, -50f);
            // 7-2 사용자 검수: 설명 칸이 50px(21px 글자 한 줄)이라 둘째 줄부터 말줄임됐다. 행을 키워 설명 칸을 세 줄(약 82px)로 늘린다.
            // 자동 줄바꿈은 유지하고, 세 줄을 넘는 설명(현재 없음)만 마지막에 말줄임한다(패널 밖으로 나가지 않게).
            desc.textWrappingMode = TextWrappingModes.Normal;
            desc.overflowMode = TextOverflowModes.Ellipsis;
            desc.alignment = TextAlignmentOptions.TopLeft;
            var badge = HudObjectiveUiBuilder.CreateUi("NewBadge", row);
            badge.anchorMin = badge.anchorMax = new Vector2(1f, 1f);
            badge.pivot = new Vector2(1f, 1f);
            badge.sizeDelta = new Vector2(32f, 32f);
            badge.anchoredPosition = new Vector2(0f, -10f);
            var badgeImage = badge.gameObject.AddComponent<Image>();
            badgeImage.sprite = HudObjectiveUiBuilder.LoadSprite(GiantRoomDataBuilder.NewSpritePath);
            badgeImage.preserveAspect = true;
            badgeImage.raycastTarget = false;
            var rowView = row.gameObject.AddComponent<InventoryRowView>();
            Set(rowView, ("icon", iconImage), ("nameText", name), ("descriptionText", desc), ("newBadge", badge.gameObject));
            row.gameObject.SetActive(false);

            var view = root.gameObject.AddComponent<InventoryView>();
            Set(view, ("group", group), ("panel", panel), ("titleText", title), ("emptyText", empty), ("rowRoot", rows), ("rowTemplate", rowView));
            var so = new SerializedObject(view);
            so.FindProperty("rowHeight").floatValue = InventoryRowSpacing;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        /// <summary>인벤토리 행 높이(이름 46 + 설명 세 줄 82 + 여백)와 행 간격. 행 영역 440px에 세 행(432px)까지 들어간다.</summary>
        internal const float InventoryRowHeight = 136f;
        internal const float InventoryRowSpacing = 144f;

        internal static CanvasGroup BuildWhite(Transform canvas)
        {
            var white = HudObjectiveUiBuilder.CreateUi("WhiteOverlay", canvas);
            HudObjectiveUiBuilder.Stretch(white);
            var image = white.gameObject.AddComponent<Image>();
            image.color = Color.white;
            image.raycastTarget = false;
            var group = white.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            return group;
        }

        internal static StageCompletionView BuildCompletion(Transform canvas, UiFontSet fontSet, CanvasGroup white)
        {
            var root = HudObjectiveUiBuilder.CreateUi("CompletionView", canvas);
            HudObjectiveUiBuilder.Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            var bg = root.gameObject.AddComponent<Image>();
            bg.color = Color.black;
            bg.raycastTarget = false;
            var title = HudObjectiveUiBuilder.CreateText("Title", root, fontSet, UiTextRole.Role.Title, 56f, Gold);
            Center(title.rectTransform, new Vector2(0f, 90f), new Vector2(1200f, 80f));
            title.alignment = TextAlignmentOptions.Center;
            var body = HudObjectiveUiBuilder.CreateText("Body", root, fontSet, UiTextRole.Role.Body, 30f, Cream);
            Center(body.rectTransform, new Vector2(0f, 0f), new Vector2(1200f, 50f));
            body.alignment = TextAlignmentOptions.Center;
            var prompt = HudObjectiveUiBuilder.CreateText("Prompt", root, fontSet, UiTextRole.Role.Body, 26f, Muted);
            Center(prompt.rectTransform, new Vector2(0f, -110f), new Vector2(1200f, 44f));
            prompt.alignment = TextAlignmentOptions.Center;
            var view = root.gameObject.AddComponent<StageCompletionView>();
            Set(view, ("whiteGroup", white), ("completionGroup", group), ("titleText", title), ("bodyText", body), ("promptText", prompt));
            return view;
        }

        internal static void Center(RectTransform rect, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = offset;
        }

        // ---------- helpers ----------

        internal static void Set(Object target, params (string field, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs)
            {
                var p = so.FindProperty(field);
                if (p == null) throw new System.InvalidOperationException($"{target.GetType().Name}.{field} not found");
                p.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Transform Require(Scene scene, string path)
        {
            var t = GiantRoomSceneBuilder.FindByPath(scene, path);
            if (t == null) throw new System.InvalidOperationException("Missing " + path);
            return t;
        }

        static BoxCollider RequireBox(Scene scene, string marker)
        {
            var box = Require(scene, Markers + marker).GetComponent<BoxCollider>();
            if (box == null) throw new System.InvalidOperationException("Missing BoxCollider on " + marker);
            return box;
        }

        static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;
    }
}
