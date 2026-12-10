using System.IO;
using AlicesLastHope.Dev;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 챕터 0-1 초원 게임 씬을 아트 원본 씬에서 만든다. 원본(`Assets/Alice project/1. Scene`)은 수정하지 않고 복제한 뒤,
    /// 임시 Starter Assets 플레이어·카메라(`TEMP_ThirdPersonPlayer`, 루트 `Main Camera`)를 지우고 프로젝트의 Player·PlayerCameraRig를 배치한다.
    /// 맵 모델·재질·나무·지형과 경계 배치는 그대로 두고, 투명벽 레이어만 Ignore Raycast로 바꾼다. 새 아트 패키지가 오면 같은 절차로 다시 만든다(덮어쓰기 확인).
    /// </summary>
    public static class Chapter01SceneBuilder
    {
        public const string ArtScenePath = "Assets/Alice project/1. Scene/chapter 0-1_PlaneRabbit.unity";
        public const string GameScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const string TempPlayerRoot = "TEMP_ThirdPersonPlayer";
        const string WakeMarkerName = "trig_spawn_alice_wake";
        const string RabbitHoleSpotName = "RabbitHole_Spot";

        /// <summary>
        /// 이동 제한용 투명벽 그룹(도로 경계, 토끼굴 둘레). 게임 씬에서만 Ignore Raycast 레이어로 옮겨
        /// 카메라 충돌(Deoccluder, Default만 검사)과 락온 가시선(DefaultRaycastLayers)에서 빼고, CharacterController 충돌은 유지한다(Q-031, DD-027).
        /// </summary>
        public static readonly string[] InvisibleWallGroups = { "Road_InvisibleWalls", "RabbitHole_Wall" };
        public const int InvisibleWallLayer = 2; // 내장 Ignore Raycast. 프로젝트 설정(TagManager, 충돌 행렬)은 바꾸지 않는다.

        [MenuItem("AlicesLastHope/Levels/Build Chapter 0-1 Meadow Game Scene")]
        static void BuildMenu()
        {
            if (File.Exists(GameScenePath) && !EditorUtility.DisplayDialog("Chapter 0-1",
                    GameScenePath + " 이(가) 이미 있습니다. 아트 원본에서 다시 만들까요? (게임 씬에서 직접 바꾼 내용은 사라집니다)", "다시 만들기", "취소"))
                return;
            var log = new System.Text.StringBuilder();
            Build(true, log);
            Debug.Log("[Chapter01SceneBuilder]\n" + log);
        }

        /// <summary>게임 씬을 만든다. overwrite가 false이고 이미 있으면 그대로 둔다.</summary>
        public static void Build(bool overwrite, System.Text.StringBuilder log)
        {
            if (File.Exists(GameScenePath) && !overwrite) { log.AppendLine("Kept " + GameScenePath); return; }
            if (!File.Exists(ArtScenePath)) { log.AppendLine("Missing art scene " + ArtScenePath); return; }

            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(GameScenePath).Replace('\\', '/'));
            if (File.Exists(GameScenePath))
            {
                // 다시 만들 때도 게임 씬 GUID(.meta)를 유지한다(Build Settings 등 참조 보존). 내용만 아트 원본으로 덮어쓴다.
                File.Copy(ArtScenePath, GameScenePath, true);
                AssetDatabase.ImportAsset(GameScenePath, ImportAssetOptions.ForceSynchronousImport);
            }
            else if (!AssetDatabase.CopyAsset(ArtScenePath, GameScenePath)) { log.AppendLine("Copy failed"); return; }

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);

            // 1. 임시 Starter Assets 플레이어·카메라 스택 삭제(비활성화가 아니라 삭제)
            foreach (var root in scene.GetRootGameObjects())
            {
                bool tempPlayer = root.name == TempPlayerRoot;
                bool rootMainCamera = root.GetComponent<Camera>() != null && root.CompareTag("MainCamera");
                if (!tempPlayer && !rootMainCamera) continue;
                log.AppendLine("Removed " + root.name);
                Object.DestroyImmediate(root);
            }

            // 2. 투명벽만 Ignore Raycast로: 렌더러가 없는 비트리거 BoxCollider만 옮긴다(지형·나무·토끼굴 흙·샤프트는 그대로).
            int moved = 0, skipped = 0;
            foreach (var groupName in InvisibleWallGroups)
            {
                var group = FindInScene(scene, groupName);
                if (group == null) { log.AppendLine("Missing wall group " + groupName); continue; }
                foreach (var box in group.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.isTrigger || box.GetComponent<Renderer>() != null) { skipped++; continue; }
                    box.gameObject.layer = InvisibleWallLayer;
                    moved++;
                }
            }
            log.AppendLine($"Invisible walls -> Ignore Raycast: {moved} (skipped {skipped})");

            // 3. 시작 위치: 아트 담당자의 기상 마커를 지면으로 내린 점, 토끼굴 쪽을 본다 [임시, 사용자 검수 대상]
            var wake = FindInScene(scene, WakeMarkerName);
            var hole = FindInScene(scene, RabbitHoleSpotName);
            Vector3 spawnPos = wake != null ? wake.position : Vector3.zero;
            Physics.SyncTransforms();
            if (Physics.Raycast(spawnPos + Vector3.up * 2f, Vector3.down, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point;
            float yaw = 0f;
            if (hole != null)
            {
                Vector3 d = hole.position - spawnPos; d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            }
            var spawn = new GameObject("PlayerSpawn_Temp").transform;
            spawn.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, yaw, 0f));
            log.AppendLine($"Spawn {spawnPos:F2} yaw {yaw:F1} (from {WakeMarkerName})");

            // 4. 프로젝트 플레이어와 카메라 리그
            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath), scene);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), scene);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            PlayerPrototypeBuilder.SetRef(camController, "target", player.GetComponent<PlayerController>());

            // 5. 개발용 도구(커서 잠금, 낙하 복귀). 게임 진행 시스템이 생기면 교체한다.
            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var respawn = dev.AddComponent<DevFallRespawn>();
            PlayerPrototypeBuilder.SetRef(respawn, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(respawn, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(respawn, "spawnPoint", spawn);

            // 6. 성능 측정 지점(실행 인자 -alh-perfbench일 때만 동작). 시작 지점, 흙길 중간, 숲, 토끼굴 앞.
            var bench = dev.AddComponent<DevPerfBenchmark>();
            PlayerPrototypeBuilder.SetRef(bench, "player", player.GetComponent<PlayerController>());
            PlayerPrototypeBuilder.SetRef(bench, "playerCamera", camController);
            var benchSo = new SerializedObject(bench);
            var list = benchSo.FindProperty("spots");
            var benchSpots = new (string name, float x, float z, float yaw)[]
            {
                ("start", spawnPos.x, spawnPos.z, yaw),
                ("dirt road", 5f, -1.5f, -90f),
                ("forest", -20f, 1.0f, -90f),
                ("rabbit hole", -32.5f, -4.6f, -150f),
            };
            list.arraySize = benchSpots.Length;
            for (int i = 0; i < benchSpots.Length; i++)
            {
                var (n, x, z, y) = benchSpots[i];
                Vector3 p = new Vector3(x, 0f, z);
                if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out var g, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) p.y = g.point.y;
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = n;
                e.FindPropertyRelative("position").vector3Value = p;
                e.FindPropertyRelative("yaw").floatValue = y;
                log.AppendLine($"Bench spot {n} {p:F2}");
            }
            benchSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, GameScenePath);
            log.AppendLine("Built " + GameScenePath);
        }

        static Transform FindInScene(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root.transform;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            }
            return null;
        }
    }
}
