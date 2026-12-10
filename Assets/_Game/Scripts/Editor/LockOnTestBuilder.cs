using System.Collections.Generic;
using System.IO;
using AlicesLastHope.Dev;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 락온 데이터 에셋, 플레이어·카메라 리그 프리팹의 락온 구성, 락온 개발 테스트 씬(LockOnTest)을 재생성 가능하게 만든다.
    /// PlayerPrototypeBuilder의 전체 생성·비파괴 갱신에서 함께 호출된다. 튜닝·프로필 에셋은 이미 있으면 값을 덮어쓰지 않는다.
    /// </summary>
    public static class LockOnTestBuilder
    {
        public const string DataFolder = "Assets/_Game/Data/LockOn";
        public const string TuningPath = DataFolder + "/LockOnTuning.asset";
        public const string NormalProfilePath = DataFolder + "/LockOnProfile_NormalEnemy.asset";
        public const string BossProfilePath = DataFolder + "/LockOnProfile_UnicornBoss_Temp.asset";
        public const string ScenePath = "Assets/_Game/Scenes/Dev/LockOnTest.unity";
        const string SceneDataFolder = "Assets/_Game/Scenes/Dev/LockOnTest_Data";
        public const string TallProfilePath = SceneDataFolder + "/LockOnProfile_DevTallEnemy.asset";
        const string MaterialFolder = SceneDataFolder;

        /// <summary>구역 사이 간격 m. 일반 적의 최초 락온 거리(10m)보다 충분히 커서 다른 구역의 적이 후보가 되지 않는다.</summary>
        const float CellSize = 40f;
        const int Columns = 6;

        [MenuItem("AlicesLastHope/Dev/Lock-On/Build Lock-On Test Scene (Missing Only)")]
        static void BuildMissingMenu()
        {
            var log = new System.Text.StringBuilder();
            BuildScene(false, AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath),
                AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), log);
            Debug.Log("[LockOnTestBuilder]\n" + log);
        }

        [MenuItem("AlicesLastHope/Dev/Lock-On/Rebuild Lock-On Test Scene (Overwrite)")]
        static void RebuildMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild LockOnTest", "Overwrite " + ScenePath + "?", "Overwrite", "Cancel")) return;
            var log = new System.Text.StringBuilder();
            BuildScene(true, AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath),
                AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath), log);
            Debug.Log("[LockOnTestBuilder]\n" + log);
        }

        // ---------------------------------------------------------------- Data

        /// <summary>락온 튜닝과 프로필 에셋을 없을 때만 만든다. 기존 에셋 값은 바꾸지 않는다.</summary>
        public static LockOnTuning EnsureLockOnAssets(System.Text.StringBuilder log)
        {
            PlayerPrototypeBuilder.EnsureFolder(DataFolder);
            var tuning = AssetDatabase.LoadAssetAtPath<LockOnTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<LockOnTuning>();
                AssetDatabase.CreateAsset(tuning, TuningPath);
                log.AppendLine("Created " + TuningPath);
            }
            EnsureProfile(NormalProfilePath, log, null);
            EnsureProfile(BossProfilePath, log, p =>
            {
                // [기획자 답변 2026-12-10] 유니콘: 최초 락온 거리 제한·거리 해제 없음, 카메라 6m(임시).
                // [개발자 지정 임시 구현] 화면 밖 최초 락온 허용(Q-026).
                p.useInitialDistanceLimit = false;
                p.useDistanceRelease = false;
                p.requireOnScreenForInitialLock = false;
                p.cameraRadius = 6f;
                p.framingHeight = 3f;
            });
            return tuning;
        }

        static LockOnTargetProfile EnsureProfile(string path, System.Text.StringBuilder log, System.Action<LockOnTargetProfile> init)
        {
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(path));
            var profile = AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>(path);
            if (profile != null) return profile;
            profile = ScriptableObject.CreateInstance<LockOnTargetProfile>();
            init?.Invoke(profile);
            AssetDatabase.CreateAsset(profile, path);
            log.AppendLine("Created " + path);
            return profile;
        }

        // ---------------------------------------------------------------- Prefabs

        /// <summary>플레이어 루트에 PlayerLockOn이 없으면 추가하고 PlayerInputReader에 연결한다. 콜라이더는 추가하지 않는다. 바뀌었으면 true.</summary>
        public static bool EnsurePlayerLockOn(GameObject root, System.Text.StringBuilder log)
        {
            bool changed = false;
            var lockOn = root.GetComponent<PlayerLockOn>();
            if (lockOn == null)
            {
                lockOn = root.AddComponent<PlayerLockOn>();
                PlayerPrototypeBuilder.SetRef(lockOn, "tuning", EnsureLockOnAssets(log));
                changed = true;
                log.AppendLine("Added PlayerLockOn to " + root.name);
            }
            var reader = root.GetComponent<PlayerInputReader>();
            if (reader != null)
            {
                var so = new SerializedObject(reader);
                var prop = so.FindProperty("lockOn");
                if (prop != null && prop.objectReferenceValue != lockOn)
                {
                    prop.objectReferenceValue = lockOn;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                    log.AppendLine("Linked PlayerInputReader.lockOn on " + root.name);
                }
            }
            if (!changed) log.AppendLine("PlayerLockOn already set up on " + root.name);
            return changed;
        }

        /// <summary>카메라 리그에 임시 락온 마커 Canvas가 없으면 만든다. GraphicRaycaster·EventSystem은 만들지 않는다. 바뀌었으면 true.</summary>
        public static bool EnsureMarker(GameObject rigRoot, System.Text.StringBuilder log)
        {
            if (rigRoot.GetComponentInChildren<LockOnMarker>(true) != null) { log.AppendLine("LockOnMarker already on " + rigRoot.name); return false; }
            var canvasGo = new GameObject("LockOnMarkerCanvas");
            canvasGo.transform.SetParent(rigRoot.transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // 화면 높이 기준

            var imageGo = new GameObject("Marker", typeof(RectTransform));
            imageGo.transform.SetParent(canvasGo.transform, false);
            var image = imageGo.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = new Color(1f, 0.9f, 0.55f, 1f);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(28f, 28f);

            var marker = canvasGo.AddComponent<LockOnMarker>();
            PlayerPrototypeBuilder.SetRef(marker, "image", image);
            var controller = rigRoot.GetComponentInChildren<PlayerCameraController>(true);
            if (controller != null) PlayerPrototypeBuilder.SetRef(marker, "cameraController", controller);
            var cam = rigRoot.GetComponentInChildren<Camera>(true);
            if (cam != null) PlayerPrototypeBuilder.SetRef(marker, "targetCamera", cam);
            log.AppendLine("Added LockOnMarker canvas to " + rigRoot.name);
            return true;
        }

        // ---------------------------------------------------------------- Scene

        static Material groundMat, wallMat, blockMat, enemyMat, bossMat, ringMat;
        static Transform levelRoot;
        static LockOnTargetProfile normalProfile, bossProfile, tallProfile;
        static readonly List<(string name, Vector3 position)> zoneSpawns = new();

        public static void BuildScene(bool overwrite, GameObject playerPrefab, GameObject rigPrefab, System.Text.StringBuilder log)
        {
            if (File.Exists(ScenePath) && !overwrite) { log.AppendLine("Kept " + ScenePath); return; }
            if (playerPrefab == null || rigPrefab == null) { log.AppendLine("Skipped " + ScenePath + " (player prefabs missing)"); return; }
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(ScenePath));
            PlayerPrototypeBuilder.EnsureFolder(SceneDataFolder);
            EnsureLockOnAssets(log);
            normalProfile = AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>(NormalProfilePath);
            bossProfile = AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>(BossProfilePath);
            tallProfile = EnsureProfile(TallProfilePath, log, p => p.framingHeight = 5f);
            groundMat = EnsureMaterial("Ground", new Color(0.40f, 0.43f, 0.40f));
            wallMat = EnsureMaterial("Wall", new Color(0.45f, 0.52f, 0.62f));
            blockMat = EnsureMaterial("Block", new Color(0.78f, 0.76f, 0.70f));
            enemyMat = EnsureMaterial("Enemy", new Color(0.85f, 0.25f, 0.22f));
            bossMat = EnsureMaterial("Boss", new Color(0.92f, 0.92f, 1.0f));
            ringMat = EnsureMaterial("Ring", new Color(0.95f, 0.75f, 0.15f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            levelRoot = new GameObject("Level").transform;
            zoneSpawns.Clear();
            BuildLevel();

            var spawnRoot = new GameObject("ZoneSpawns").transform;
            var spawns = new List<Transform>();
            for (int i = 0; i < zoneSpawns.Count; i++)
            {
                var s = new GameObject($"Spawn_{i + 1:00}_{zoneSpawns[i].name}").transform;
                s.SetParent(spawnRoot, false);
                s.SetPositionAndRotation(zoneSpawns[i].position, Quaternion.identity);
                spawns.Add(s);
            }

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(spawns[0].position, Quaternion.identity);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            var pc = player.GetComponent<PlayerController>();
            var lockOn = player.GetComponent<PlayerLockOn>();
            PlayerPrototypeBuilder.SetRef(camController, "target", pc);

            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var respawn = dev.AddComponent<DevFallRespawn>();
            PlayerPrototypeBuilder.SetRef(respawn, "player", pc);
            PlayerPrototypeBuilder.SetRef(respawn, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(respawn, "spawnPoint", spawns[0]);
            var controls = dev.AddComponent<DevLockOnTestControls>();
            var overlay = dev.AddComponent<DevLockOnDebugOverlay>();
            controls.Configure(pc, camController, lockOn, overlay);
            for (int i = 0; i < spawns.Count; i++) controls.AddZone(zoneSpawns[i].name, spawns[i]);
            overlay.Configure(pc, camController, lockOn, controls);
            EditorUtility.SetDirty(controls);
            EditorUtility.SetDirty(overlay);

            EditorSceneManager.SaveScene(scene, ScenePath);
            log.AppendLine($"Built {ScenePath} ({zoneSpawns.Count} zones)");
        }

        static Vector3 Cell(int index) => new Vector3(index % Columns * CellSize, 0f, index / Columns * CellSize);

        static void BuildLevel()
        {
            Box("Ground", new Vector3(100f, -0.5f, 80f), new Vector3(250f, 1f, 210f), groundMat);

            // 1 단일 대상
            var o = Zone(0, "Single target");
            Enemy("Enemy", o + new Vector3(0f, 0f, 5f));

            // 2 여러 대상 중 화면 중심 선택
            o = Zone(1, "Multi-target center pick");
            Enemy("Enemy_L", o + new Vector3(-3f, 0f, 6f));
            Enemy("Enemy_C", o + new Vector3(0.6f, 0f, 7f));
            Enemy("Enemy_R", o + new Vector3(3.5f, 0f, 6f));

            // 3 좌우 전환과 같은 화면 x
            o = Zone(2, "Left/right switch + same screen x");
            for (int i = 0; i < 5; i++) Enemy($"Enemy_{i}", o + new Vector3(-4f + 2f * i, 0f, 7f));
            Box("Pedestal", o + new Vector3(0f, 0.6f, 9.5f), new Vector3(1.2f, 1.2f, 1.2f), blockMat);
            Enemy("Enemy_SameX_High", o + new Vector3(0f, 1.2f, 9.5f));
            Label("same screen x: lower = left", o + new Vector3(0f, 0.02f, 4f), true);

            // 4 10m 경계 (가슴 높이 = 대상 기준점 높이라 수평 거리 = 3D 거리)
            o = Zone(3, "10 m initial lock boundary");
            Enemy("Enemy_9.5m", o + new Vector3(-2f, 0f, Mathf.Sqrt(9.5f * 9.5f - 4f)));
            Enemy("Enemy_10.5m", o + new Vector3(2f, 0f, Mathf.Sqrt(10.5f * 10.5f - 4f)));
            Label("9.5m", o + new Vector3(-2f, 2.6f, Mathf.Sqrt(9.5f * 9.5f - 4f)), false);
            Label("10.5m", o + new Vector3(2f, 2.6f, Mathf.Sqrt(10.5f * 10.5f - 4f)), false);

            // 5 15m 경계: 대상에서 15m 떨어진 바닥 선
            o = Zone(4, "15 m / 3 s release boundary");
            Vector3 e5 = o + new Vector3(0f, 0f, 8f);
            Enemy("Enemy", e5);
            Box("Line_15m", e5 + new Vector3(0f, 0.01f, -15f), new Vector3(6f, 0.02f, 0.15f), ringMat, collider: false);
            Label("15 m from target", e5 + new Vector3(0f, 0.03f, -14.3f), true);

            // 6 벽 뒤 대상: 가운데 완전 가림, 왼쪽 낮은 벽(앨리스 가림·카메라 보임), 오른쪽 머리 위 판(카메라 가림·앨리스 보임)
            o = Zone(5, "Target behind wall");
            Box("Wall_Full", o + new Vector3(0f, 1.5f, 3.5f), new Vector3(3f, 3f, 0.3f), wallMat);
            Enemy("Enemy_Hidden", o + new Vector3(0f, 0f, 7f));
            Box("Wall_Low_1.3m", o + new Vector3(-6f, 0.65f, 2.5f), new Vector3(2f, 1.3f, 0.3f), wallMat);
            Enemy("Enemy_AliceOccluded", o + new Vector3(-6f, 0f, 7f));
            Label("low wall: camera sees, Alice blocked", o + new Vector3(-6f, 0.02f, 1f), true);
            Box("Slab_Overhead", o + new Vector3(6f, 1.9f, 1.5f), new Vector3(2.5f, 1.2f, 0.6f), wallMat);
            Box("Slab_PostL", o + new Vector3(4.6f, 0.62f, 1.5f), new Vector3(0.2f, 1.25f, 0.2f), wallMat);
            Box("Slab_PostR", o + new Vector3(7.4f, 0.62f, 1.5f), new Vector3(0.2f, 1.25f, 0.2f), wallMat);
            Enemy("Enemy_CameraOccluded", o + new Vector3(6f, 0f, 7f));
            Label("overhead slab: Alice sees, camera blocked", o + new Vector3(6f, 0.02f, -0.5f), true);

            // 7 잠깐 가려지는 대상(약 1초)
            o = Zone(6, "Briefly occluded mover");
            Box("Wall_Short", o + new Vector3(0f, 1.5f, 5.5f), new Vector3(2.5f, 3f, 0.3f), wallMat);
            Mover(Enemy("Enemy_Mover", o + new Vector3(-6f, 0f, 7f)), o + new Vector3(-6f, 0f, 7f), o + new Vector3(6f, 0f, 7f), 3f);

            // 8 2초 넘게 가려지는 대상
            o = Zone(7, "Occluded over 2 s");
            // 경로 끝(±7, 6)은 10m 안이고, 가운데 약 7.5m 구간(2.5m/s로 약 3초)이 벽에 가려진다.
            Box("Wall_Wide", o + new Vector3(0f, 1.5f, 4.5f), new Vector3(5.6f, 3f, 0.3f), wallMat);
            Mover(Enemy("Enemy_Mover", o + new Vector3(-7f, 0f, 6f)), o + new Vector3(-7f, 0f, 6f), o + new Vector3(7f, 0f, 6f), 2.5f);

            // 9 직선 왕복
            o = Zone(8, "Linear ping-pong mover");
            Mover(Enemy("Enemy_Mover", o + new Vector3(-6f, 0f, 6f)), o + new Vector3(-6f, 0f, 6f), o + new Vector3(6f, 0f, 6f), 4f);

            // 10 시작점 주위를 빠르게 도는 대상
            o = Zone(9, "Fast orbiter around player start", spawnOffset: Vector3.zero);
            var orbiter = Enemy("Enemy_Orbiter", o + new Vector3(0f, 0f, 4f));
            orbiter.gameObject.AddComponent<DevLockOnTargetMover>().ConfigureOrbit(null, o, 4f, 120f);

            // 11 높은 발판 위 대상
            o = Zone(10, "High platform target");
            // 3m 발판: 시작점 기본 카메라(15도)에서 화면 안에 들어오고 가슴 높이 시선이 발판 모서리를 넘는다.
            Box("Platform_3m", o + new Vector3(0f, 1.5f, 8f), new Vector3(3f, 3f, 3f), blockMat);
            Enemy("Enemy_High", o + new Vector3(0f, 3f, 7.5f));

            // 12 낮은 대상: 2m 단 위에서 아래의 작은 대상을 본다
            o = Zone(11, "Low target", spawnOffset: new Vector3(0f, 2f, -6f));
            Box("Deck_2m", o + new Vector3(0f, 1f, -6.5f), new Vector3(5f, 2f, 4f), blockMat);
            Box("Deck_Stairs", o + new Vector3(3.5f, 0.5f, -6.5f), new Vector3(2f, 1f, 2f), blockMat);
            Enemy("Enemy_Low", o + new Vector3(0f, 0f, -1f), height: 0.6f, diameter: 0.8f);

            // 13 키 큰 대상
            o = Zone(12, "Tall target");
            Enemy("Enemy_Tall_5m", o + new Vector3(0f, 0f, 5f), height: 5f, diameter: 1.4f, profile: tallProfile);

            // 14 유니콘(임시 보스): 벽으로 둘러싼 넓은 경기장. 다른 구역에서는 벽에 가려 후보가 되지 않는다.
            Vector3 arena = new Vector3(100f, 0f, 150f);
            zoneSpawns.Add(("Unicorn boss arena (temp)", arena + new Vector3(0f, 0f, -22f)));
            Label("(14) Unicorn boss arena (temp)", arena + new Vector3(0f, 0.02f, -24f), true);
            const float half = 28f, wallHeight = 8f;
            Box("Arena_N", arena + new Vector3(0f, wallHeight / 2f, half), new Vector3(2f * half, wallHeight, 1f), wallMat);
            Box("Arena_S", arena + new Vector3(0f, wallHeight / 2f, -half), new Vector3(2f * half, wallHeight, 1f), wallMat);
            Box("Arena_E", arena + new Vector3(half, wallHeight / 2f, 0f), new Vector3(1f, wallHeight, 2f * half), wallMat);
            Box("Arena_W", arena + new Vector3(-half, wallHeight / 2f, 0f), new Vector3(1f, wallHeight, 2f * half), wallMat);
            var boss = Boss("Unicorn_Boss_Temp", arena + new Vector3(0f, 0f, 14f));
            boss.gameObject.AddComponent<DevLockOnTargetMover>().ConfigureOrbit(null, arena, 14f, 18f);
            Enemy("Enemy_Normal_InArena", arena + new Vector3(-6f, 0f, -16f));
            Ring("Track", arena, 14f, 64);

            // 15 좁은 통로
            o = Zone(13, "Narrow corridor");
            Box("Corridor_L", o + new Vector3(-1.25f, 1.5f, 8f), new Vector3(0.3f, 3f, 20f), wallMat);
            Box("Corridor_R", o + new Vector3(1.25f, 1.5f, 8f), new Vector3(0.3f, 3f, 20f), wallMat);
            Enemy("Enemy_InCorridor", o + new Vector3(0f, 0f, 7f), diameter: 0.8f);

            // 16 계단과 경사
            o = Zone(14, "Stairs and slopes");
            for (int i = 0; i < 8; i++)
                Box($"Step_{i}", o + new Vector3(-2f, 0.1f + 0.1f * i, 2f + 0.4f * i), new Vector3(2.5f, 0.2f + 0.2f * i, 0.4f), blockMat);
            Box("Stairs_Top", o + new Vector3(-2f, 0.8f, 6.0f), new Vector3(2.5f, 1.6f, 2f), blockMat);
            Enemy("Enemy_OnStairs", o + new Vector3(-2f, 1.6f, 6.5f));
            var ramp = Box("Ramp_20deg", o + new Vector3(2.5f, 0.6f, 5f), new Vector3(2.5f, 0.3f, 7f), blockMat);
            ramp.transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);
            Enemy("Enemy_BeyondRamp", o + new Vector3(2.5f, 0f, 11f));

            // 17 점프 구역
            o = Zone(15, "Jump area");
            Box("Hop_0.5m", o + new Vector3(-2f, 0.25f, 3f), new Vector3(1.5f, 0.5f, 1.5f), blockMat);
            Box("Hop_0.8m", o + new Vector3(2f, 0.4f, 3f), new Vector3(1.5f, 0.8f, 1.5f), blockMat);
            Enemy("Enemy", o + new Vector3(0f, 0f, 6f));

            // 18 반경 3m·5m 원 궤도 표시
            o = Zone(16, "Orbit rings 3 m / 5 m", spawnOffset: new Vector3(0f, 0f, -3f));
            Enemy("Enemy_Center", o);
            Ring("Ring_3m", o, 3f, 48);
            Ring("Ring_5m", o, 5f, 64);
        }

        /// <summary>
        /// 구역 시작점과 이름표를 등록하고 배치 기준점을 돌려준다. spawnOffset이 없으면 시작점 = 셀 중심 - 6m(Z)이고 기준점도 시작점이다
        /// (대상 위치가 "시작점 앞 몇 m"로 읽힌다). spawnOffset이 있으면 기준점은 셀 중심, 시작점은 셀 중심 + spawnOffset이다. 시작점은 +Z를 바라본다.
        /// </summary>
        static Vector3 Zone(int cell, string name, Vector3? spawnOffset = null)
        {
            Vector3 origin = Cell(cell);
            Vector3 spawn = origin + (spawnOffset ?? new Vector3(0f, 0f, -6f));
            zoneSpawns.Add((name, spawn));
            Label($"({zoneSpawns.Count}) {name}", new Vector3(spawn.x, spawn.y + 0.02f, spawn.z - 1.5f), true);
            return spawnOffset.HasValue ? origin : spawn;
        }

        static LockOnTarget Enemy(string name, Vector3 foot, float height = 2f, float diameter = 1f, LockOnTargetProfile profile = null)
        {
            var root = new GameObject(name);
            root.transform.SetParent(levelRoot, false);
            root.transform.position = foot;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height / 2f, 0f);
            body.transform.localScale = new Vector3(diameter, height / 2f, diameter);
            body.GetComponent<Renderer>().sharedMaterial = enemyMat;
            var point = new GameObject("TargetPoint").transform;
            point.SetParent(root.transform, false);
            point.localPosition = new Vector3(0f, height / 2f, 0f);
            var target = root.AddComponent<LockOnTarget>();
            target.Configure(profile != null ? profile : normalProfile, point);
            EditorUtility.SetDirty(target);
            return target;
        }

        static LockOnTarget Boss(string name, Vector3 foot)
        {
            var root = new GameObject(name);
            root.transform.SetParent(levelRoot, false);
            root.transform.position = foot;
            var body = Box("Body", Vector3.zero, new Vector3(2.4f, 2.2f, 4.5f), bossMat, root.transform);
            body.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var neck = Box("Neck", Vector3.zero, new Vector3(1.2f, 2f, 1.2f), bossMat, root.transform);
            neck.transform.localPosition = new Vector3(0f, 3.8f, 2.4f);
            var legs = Box("Legs", Vector3.zero, new Vector3(2.2f, 1.2f, 4f), bossMat, root.transform);
            legs.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            var point = new GameObject("TargetPoint").transform;
            point.SetParent(root.transform, false);
            point.localPosition = new Vector3(0f, 2.3f, 0f); // 몸 중앙(임시, Q-027)
            var target = root.AddComponent<LockOnTarget>();
            target.Configure(bossProfile, point);
            EditorUtility.SetDirty(target);
            return target;
        }

        static void Mover(LockOnTarget target, Vector3 a, Vector3 b, float speed)
        {
            var mover = target.gameObject.AddComponent<DevLockOnTargetMover>();
            mover.ConfigurePingPong(a, b, speed);
            EditorUtility.SetDirty(mover);
        }

        /// <summary>충돌 없는 바닥 원 표시(작은 판 여러 개).</summary>
        static void Ring(string name, Vector3 center, float radius, int segments)
        {
            var group = new GameObject(name).transform;
            group.SetParent(levelRoot, false);
            float segmentLength = 2f * Mathf.PI * radius / segments * 0.6f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * 360f / segments;
                Vector3 p = center + Quaternion.Euler(0f, a, 0f) * Vector3.forward * radius + Vector3.up * 0.01f;
                var seg = Box("Seg", Vector3.zero, new Vector3(segmentLength, 0.02f, 0.08f), ringMat, group, collider: false);
                seg.transform.position = p;
                seg.transform.rotation = Quaternion.Euler(0f, a + 90f, 0f);
            }
            Label($"{radius:0} m", center + Quaternion.Euler(0f, 180f, 0f) * Vector3.forward * radius + new Vector3(0.6f, 0.03f, 0f), true);
        }

        static GameObject Box(string name, Vector3 center, Vector3 size, Material mat, Transform parent = null, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent != null ? parent : levelRoot, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static void Label(string text, Vector3 position, bool flat)
        {
            var go = new GameObject("Label " + text);
            go.transform.SetParent(levelRoot, false);
            go.transform.localPosition = position;
            go.transform.localRotation = flat ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = 0.06f;
            tm.fontSize = 48;
            tm.color = new Color(1f, 1f, 1f, 0.9f);
        }

        static Material EnsureMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
