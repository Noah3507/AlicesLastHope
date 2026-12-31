using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AlicesLastHope.Arena;
using AlicesLastHope.Dev;
using AlicesLastHope.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static AlicesLastHope.Editor.StageSceneSetup;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 1-2 경기장 플레이 씬을 아트 원본(`Arena_Map_20261222.unity`)에서 만든다(Step 19-2, 마력숲 빌더와 같은 방식). 원본은 수정하지 않고 복제한 뒤
    /// 플레이 씬에서만 (1) 관문 밖 이탈 방지 투명벽 7개를 더하고 (2) 경기장 투명벽 32개를 카메라가 인식하는 Default 레이어로 바꾸고
    /// (3) 유니콘 보스(꺼짐), 시작 구역, 전투 중에만 켜는 관문 투명벽 두 곳을 더한다(Step 21).
    /// 조명·분위기·맵 배치·출입구 벽의 켜짐 상태는 원본 그대로다. 다시 실행해도 같은 결과다.
    /// 명령줄: -executeMethod AlicesLastHope.Editor.ArenaSceneBuilder.BuildFromCommandLine
    /// </summary>
    public static class ArenaSceneBuilder
    {
        public const string ArtScenePath = "Assets/Alice project/1. Scene/Arena_Map_20261222.unity";
        public const string GameScenePath = Forest.ForestFlow.ArenaScenePath;
        public const string FallRecoverySettingsPath = "Assets/_Game/Data/GameFlow/Arena_FallRecovery.asset";
        public const string ToysPrefabPath = "Assets/Alice project/Toy_Patch/Arena_Toys.prefab";
        public const string ToysRootName = "Toy Decorations";
        public const string OuterWallsName = "OuterWalls_Entrance";
        public const string BossZoneName = "BossFightZone_Step21";
        public const string BossName = "UnicornBoss", BossGateWallsName = "BossGateWalls";
        /// <summary>중심에서 투명벽 안쪽 면까지 m. 보스 원본의 arenaRadius와 같다.</summary>
        public const float ArenaRadius = 43.4f;
        public const float KillHeight = -30f;

        /// <summary>관문 밖 통로를 막는 투명벽의 꼭짓점(x, z). 두께 1m, y −9~8.</summary>
        public static readonly Vector2[][] OuterWallLines =
        {
            new Vector2[] { new(-42f, -170f), new(-15f, -168f), new(0.3f, -179f), new(4.3f, -183.5f) },
            new Vector2[] { new(-42f, -186f), new(-19f, -186f), new(-14.5f, -192.4f), new(-10.5f, -196.9f) },
            new Vector2[] { new(-42f, -170f), new(-42f, -186f) },
        };

        /// <summary>투명벽 루트의 로컬 z축은 북쪽 출구(−) → 남쪽 관문(+). 중심에서의 거리 m.</summary>
        const float InsideSpawnZ = 37f, BossZoneZ = 34f, FinishZ = -41f, FinishLookZ = -49f;

        [MenuItem("AlicesLastHope/Levels/Build Chapter 1-2 Arena Game Scene")]
        static void BuildMenu()
        {
            if (File.Exists(GameScenePath) && !EditorUtility.DisplayDialog("Chapter 1-2",
                    GameScenePath + " 이(가) 이미 있습니다. 아트 원본에서 다시 만들까요? (게임 씬에서 직접 바꾼 내용은 사라집니다)", "다시 만들기", "취소"))
                return;
            var log = new StringBuilder();
            Build(log);
            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            Debug.Log("[ArenaSceneBuilder]\n" + log);
        }

        public static void BuildFromCommandLine()
        {
            var log = new StringBuilder();
            try
            {
                Build(log);
                AssetDatabase.SaveAssets();
                Debug.Log("[ArenaSceneBuilder]\n" + log);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.Log("[ArenaSceneBuilder] partial log\n" + log);
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build(StringBuilder log)
        {
            CombatHudBuilder.ConfigureSprites();
            try { BuildScene(log); }
            finally { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        }

        static void BuildScene(StringBuilder log)
        {
            if (!File.Exists(ArtScenePath)) throw new FileNotFoundException("Missing art scene", ArtScenePath);
            if (File.Exists(GameScenePath))
            {
                File.Copy(ArtScenePath, GameScenePath, true); // 게임 씬 GUID(.meta) 유지, 내용만 원본으로
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceSynchronousImport);
            }
            else if (!AssetDatabase.CopyAsset(ArtScenePath, GameScenePath)) throw new System.InvalidOperationException("Copy failed");
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            // 1. 참고용 맵 카메라 끄기(컷씬 구도용 카메라 5개는 원본에서 이미 꺼져 있다).
            var mapCamera = FindRoot(scene, "Main Camera") ?? throw new System.InvalidOperationException("Missing map Main Camera");
            mapCamera.gameObject.SetActive(false);

            // 2. 경기장 투명벽: 카메라 충돌은 Default 레이어만 본다. 출입구 벽 두 개는 레이어·켜짐 상태를 그대로 둔다.
            var mapRoot = FindRoot(scene, "Arena") ?? throw new System.InvalidOperationException("Missing Arena root");
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (mapRoot.GetComponentsInChildren<Transform>(true).Any(t => t.gameObject.layer == enemyLayer)) throw new System.InvalidOperationException("Map art uses the Enemy layer");
            var walls = mapRoot.GetComponentsInChildren<Transform>(true).First(t => t.name.StartsWith("InvisibleWalls"));
            var ring = walls.GetComponentsInChildren<BoxCollider>(true).Where(c => c.name.StartsWith("Wall_")).ToList();
            if (ring.Count != 32) throw new System.InvalidOperationException($"Expected 32 arena walls, found {ring.Count}");
            foreach (var c in ring) c.gameObject.layer = 0;
            var entrance = walls.GetComponentsInChildren<BoxCollider>(true).Single(c => c.name.StartsWith("Block_Entrance"));
            var exit = walls.GetComponentsInChildren<BoxCollider>(true).Single(c => c.name.StartsWith("Block_Exit"));
            if (entrance.gameObject.activeSelf || !exit.gameObject.activeSelf) throw new System.InvalidOperationException("Entrance/exit block state differs from the art scene plan (entrance off, exit on)");
            log.AppendLine($"Arena walls → Default layer: {ring.Count}; entrance block active={entrance.gameObject.activeSelf}, exit block active={exit.gameObject.activeSelf}");

            // 3. 관문 밖 이탈 방지 투명벽(레이어 2: 카메라·지면 탐색은 무시하고 이동만 막는다).
            var outer = new GameObject(OuterWallsName).transform;
            foreach (var line in OuterWallLines)
                for (int i = 1; i < line.Length; i++)
                {
                    Vector3 a = new(line[i - 1].x, -0.5f, line[i - 1].y), b = new(line[i].x, -0.5f, line[i].y);
                    var go = new GameObject($"OuterWall_{outer.childCount + 1}") { layer = IgnoreRaycastLayer };
                    go.transform.SetParent(outer, false);
                    go.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(b - a));
                    go.AddComponent<BoxCollider>().size = new Vector3(1f, 17f, Vector3.Distance(a, b) + 1f); // 꼭짓점에서 0.5m씩 겹쳐 틈을 없앤다
                }
            Physics.SyncTransforms();

            // 4. 자리: 외부 도착 지점(원본 PlayerSpawn), 경기장 중심, 관문 안쪽, 북쪽 출구.
            var spawnMarker = FindChild(mapRoot, "PlayerSpawn") ?? throw new System.InvalidOperationException("Missing PlayerSpawn");
            Transform Spot(string name, Vector3 p, float yaw)
            {
                var t = new GameObject(name).transform;
                t.SetPositionAndRotation(Ground(p, 3f, 6f) ?? throw new System.InvalidOperationException("No floor under " + name), Quaternion.Euler(0f, yaw, 0f));
                log.AppendLine($"{name} {t.position:F2} yaw {yaw:F1}");
                return t;
            }
            Vector3 At(float z) => walls.TransformPoint(new Vector3(0f, 2.5f, z));
            float northYaw = walls.eulerAngles.y + 180f;
            var arrivalSpawn = Spot("ArrivalSpawn", spawnMarker.position, spawnMarker.eulerAngles.y);
            var center = Spot("ArenaCenter", At(0f), northYaw);
            var insideSpawn = Spot("InsideSpawn", At(InsideSpawnZ), northYaw);
            var finish = Spot("FinishTarget_Temporary", At(FinishZ), northYaw);
            foreach (var t in new[] { arrivalSpawn, center, insideSpawn, finish })
                if (!CapsuleClear(t.position)) throw new System.InvalidOperationException($"{t.name} {t.position:F2} overlaps geometry");

            // 5. 플레이어·카메라·GameFlow·HUD·인벤토리·전투 정책(마력숲과 공용).
            var stage = Place(scene, arrivalSpawn, EnsureFallRecoverySettings(FallRecoverySettingsPath, KillHeight, log), "ArenaHud", "ArenaCompletion", log);
            foreach (var t in new[] { center, insideSpawn, finish }) t.SetParent(stage.FlowRoot.transform, true);

            // 6. 임시 완료 상호작용(보스 처치 뒤에만. 다음 스테이지가 생기면 교체).
            var look = new GameObject("LookPoint").transform;
            look.SetParent(finish, true);
            look.position = new Vector3(0f, finish.position.y + 1.5f, 0f) + Vector3.Scale(At(FinishLookZ), new Vector3(1f, 0f, 1f));
            var target = finish.gameObject.AddComponent<Interactable>();
            target.PromptText = ArenaFlow.FinishPrompt;
            target.ApproachRadius = 6f;
            target.RequireLineOfSight = false; // 시선 기준점이 출구 벽 너머 통로에 있다
            target.SetInteractable(false);
            target.Configure(null, look);

            // 7. 보스전 시작 구역(Step 21-2). 관문 안쪽을 가로질러 옆으로 돌아갈 수 없다. 충돌은 없고 앨리스의 위치 검사에만 쓴다.
            var bossZone = new GameObject(BossZoneName) { layer = IgnoreRaycastLayer };
            bossZone.transform.SetParent(stage.FlowRoot.transform, false);
            bossZone.transform.SetPositionAndRotation(Ground(At(BossZoneZ), 3f, 6f).Value, walls.rotation);
            var zone = bossZone.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(60f, 6f, 4f);
            zone.center = new Vector3(0f, 2.5f, 0f);

            // 8. 경기장 흐름·개발 도구.
            GiantRoomDataBuilder.BuildItems();
            var items = GiantRoomDataBuilder.LoadCatalog();
            if (items.Any(i => i == null)) throw new System.InvalidOperationException("Item definitions missing");
            var flow = stage.FlowRoot.AddComponent<ArenaFlow>();
            GiantRoomInteractionBuilder.Set(flow, ("director", stage.Director), ("cutscenes", stage.Cutscenes), ("inventory", stage.Inventory),
                ("inventoryController", stage.InventoryController), ("completion", stage.Completion), ("recovery", stage.Recovery),
                ("player", stage.Player), ("playerCamera", stage.PlayerCamera), ("health", stage.Health), ("fader", stage.Hud.ScreenFader),
                ("arrivalSpawn", arrivalSpawn), ("insideSpawn", insideSpawn), ("arenaCenter", center), ("finishTarget", target));
            var so = new SerializedObject(flow);
            var catalog = so.FindProperty("itemCatalog");
            catalog.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) catalog.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            PlaceBoss(scene, stage, flow, walls, ring, center, zone, log);
            PlayerPrototypeBuilder.SetRef(AddDevTools(stage).AddComponent<DevArenaTools>(), "flow", flow);

            // 9. 장난감 장식(프리팹 그대로, 원점). 자리와 겹치면 빌드를 실패시킨다.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ToysPrefabPath) ?? throw new System.InvalidOperationException("Missing " + ToysPrefabPath);
            var toys = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            toys.name = ToysRootName;
            toys.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
            stage.Player.gameObject.SetActive(false); // 겹침 검사에서 앨리스 자신은 뺀다
            Physics.SyncTransforms();
            var blocked = new List<string>();
            foreach (var t in new[] { arrivalSpawn, center, insideSpawn, finish }) if (!CapsuleClear(t.position)) blocked.Add(t.name);
            stage.Player.gameObject.SetActive(true);
            if (blocked.Count > 0) throw new System.InvalidOperationException("Toy decorations overlap: " + string.Join(", ", blocked));
            log.AppendLine($"{ToysRootName}: {toys.transform.childCount} children, {toys.GetComponentsInChildren<Collider>(true).Length} colliders, {toys.GetComponentsInChildren<Light>(true).Length} lights");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, GameScenePath);
            log.AppendLine("Built " + GameScenePath);
            RegisterInBuildSettings(GameScenePath, log);
        }

        /// <summary>
        /// 유니콘 보스를 중심에 꺼진 채 놓고 남쪽 관문을 보게 한다. 관문 두 곳의 빈틈(벽 고리에서 빠진 20°)은 고리와 같은 모양의 벽 두 장씩으로 막는다.
        /// 틈을 그대로 두면 그 안에서는 보스의 공격이 닿지 않는다. 벽은 전투 중에만 켜진다.
        /// </summary>
        static void PlaceBoss(UnityEngine.SceneManagement.Scene scene, StageSceneSetup.Stage stage, ArenaFlow flow, Transform walls, List<BoxCollider> ring, Transform center, BoxCollider startZone, StringBuilder log)
        {
            var model = ring[0];
            float radius = new Vector2(model.transform.localPosition.x, model.transform.localPosition.z).magnitude;
            if (Mathf.Abs(radius - model.size.z * 0.5f - ArenaRadius) > 0.05f) throw new System.InvalidOperationException($"Arena wall radius changed: {radius - model.size.z * 0.5f:F2}");
            var gates = new GameObject(BossGateWallsName).transform;
            gates.SetParent(stage.FlowRoot.transform, false);
            foreach (var (gate, angle) in new[] { ("Entrance", 0f), ("Exit", 180f) })
            {
                var group = new GameObject("BossWall_" + gate).transform;
                group.SetParent(gates, false);
                foreach (float a in new[] { angle - 5f, angle + 5f })
                {
                    var turn = Quaternion.Euler(0f, a, 0f);
                    var go = new GameObject("Segment"); // Default 레이어: 카메라도 막는다
                    go.transform.SetParent(group, false);
                    go.transform.SetPositionAndRotation(walls.TransformPoint(turn * new Vector3(0f, model.transform.localPosition.y, radius)), walls.rotation * turn);
                    go.AddComponent<BoxCollider>().size = model.size;
                }
            }
            gates.gameObject.SetActive(false);

            log.Append(UnicornBossBuilder.Build());
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(UnicornBossBuilder.VariantPath);
            var go2 = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go2.name = BossName;
            go2.transform.SetPositionAndRotation(center.position, Quaternion.Euler(0f, walls.eulerAngles.y, 0f)); // 벽 루트의 +z가 남쪽 관문
            var boss = go2.GetComponent<AliceProto.UnicornBoss>();
            boss.useArenaCenter = true;
            boss.arenaCenter = center.position;
            boss.arenaRadius = ArenaRadius;
            var target = stage.Player.gameObject.AddComponent<AliceProto.UnicornBossTarget>();
            var link = go2.GetComponent<Enemies.UnicornBossLink>();
            link.Configure(boss, stage.Health, target);
            foreach (var c in new Component[] { boss, link, go2.transform }) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            go2.SetActive(false);

            var fight = stage.FlowRoot.AddComponent<ArenaBossFight>();
            var ui = Object.FindAnyObjectByType<UI.OfficialUi>(FindObjectsInactive.Include);
            GiantRoomInteractionBuilder.Set(fight, ("flow", flow), ("boss", link), ("ui", ui),
                ("playerCamera", stage.PlayerCamera), ("gateWalls", gates.gameObject));
            var progress = stage.FlowRoot.AddComponent<ArenaBossStage>();
            GiantRoomInteractionBuilder.Set(progress, ("flow", flow), ("fight", fight), ("ui", ui), ("startZone", startZone));
            GiantRoomInteractionBuilder.Set(flow, ("bossFight", fight), ("bossStage", progress));
            log.AppendLine($"{BossName}: {go2.transform.position:F2} yaw {go2.transform.eulerAngles.y:F1}, inactive; gate walls {gates.GetComponentsInChildren<BoxCollider>(true).Length} segments");
        }
    }
}
