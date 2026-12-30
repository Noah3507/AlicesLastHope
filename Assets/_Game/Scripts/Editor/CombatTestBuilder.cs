using System.IO;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.UI;
using AlicesLastHope.PlayerCamera;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 9 전투 개발 테스트 씬(CombatTest)을 재생성 가능하게 만든다(요청서 16). Build Settings(배포 씬 목록)에는 넣지 않는다.
    /// 구성: 평지·벽·경사·계단·턱·높이 차, 개발 더미(HP 40, 3초 뒤 자동 복구), 여러 콜라이더 더미, 각도·거리 경계 더미, 벽 뒤 더미, 위·아래 더미, 주기 공격 더미,
    /// 진단 표시·단축키(DevCombatTestTools), 씬 전투 정책(로컬 해금, 락온 차단). 플레이어 인스턴스에 입력 제한 게이트와 시험용 인벤토리를 붙인다(티스푼은 처음부터 보유).
    /// Step 10: 아기 인형 구역(평지 1마리·2마리·벽 가림·턱 위·경사)과 DevBabyDollTools(Ctrl+Shift+0/1/2)를 더한다.
    /// Step 14: 동쪽 확장 바닥에 오뚝이 구역(단독·혼합·벽 가림·계단과 경사·턱)과 DevTumblerTools를 더한다.
    /// Step 20: 동쪽 바닥 끝에 거대 아기 인형 단독 구역(Ctrl+Shift+'로 이동)을 더한다.
    /// 실제 적·레벨 디자인이 아니다.
    /// </summary>
    public static class CombatTestBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest.unity";
        const string DataFolder = "Assets/_Game/Scenes/Dev/CombatTest_Data";
        const string TeaspoonPath = "Assets/_Game/Data/Items/Item_Teaspoon.asset";

        static Material groundMat, wallMat, blockMat, dummyMat, attackerMat, markMat;
        static Transform levelRoot;

        [MenuItem("AlicesLastHope/Dev/Combat/Build Combat Test Scene (Missing Only)")]
        static void BuildMissingMenu() => Debug.Log("[CombatTestBuilder] " + Build(false));

        [MenuItem("AlicesLastHope/Dev/Combat/Rebuild Combat Test Scene (Overwrite)")]
        static void RebuildMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild CombatTest", "Overwrite " + ScenePath + "?", "Overwrite", "Cancel")) return;
            Debug.Log("[CombatTestBuilder] " + Build(true));
        }

        /// <summary>명령줄: 프리팹 전투 구성(필요할 때만) → 씬 덮어쓰기.</summary>
        public static void BuildFromCommandLine()
        {
            var log = new System.Text.StringBuilder();
            log.AppendLine(PlayerPrototypeBuilder.ApplyAliceModel());
            log.AppendLine(Build(true));
            Debug.Log("[CombatTestBuilder]\n" + log);
        }

        /// <summary>명령줄(Step 12): HUD 스프라이트 가져오기 설정 → 씬 덮어쓰기. 플레이어 프리팹은 건드리지 않는다.</summary>
        public static void BuildSceneOnlyFromCommandLine()
        {
            CombatHudBuilder.ConfigureSprites();
            Debug.Log("[CombatTestBuilder]\n" + Build(true));
        }

        public static string Build(bool overwrite)
        {
            var log = new System.Text.StringBuilder();
            if (File.Exists(ScenePath) && !overwrite) return "Kept " + ScenePath;
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath);
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath);
            if (playerPrefab == null || rigPrefab == null) return "Skipped " + ScenePath + " (player prefabs missing)";
            if (playerPrefab.GetComponent<PlayerCombat>() == null) return "Skipped " + ScenePath + " (Player prefab has no PlayerCombat; run Apply Alice Model + Combat)";
            PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(ScenePath));
            PlayerPrototypeBuilder.EnsureFolder(DataFolder);
            groundMat = EnsureMaterial("Ground", new Color(0.40f, 0.43f, 0.40f));
            wallMat = EnsureMaterial("Wall", new Color(0.45f, 0.52f, 0.62f));
            blockMat = EnsureMaterial("Block", new Color(0.78f, 0.76f, 0.70f));
            dummyMat = EnsureMaterial("Dummy", new Color(0.90f, 0.55f, 0.30f));
            attackerMat = EnsureMaterial("Attacker", new Color(0.45f, 0.15f, 0.55f));
            markMat = EnsureMaterial("Mark", new Color(0.95f, 0.85f, 0.25f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            levelRoot = new GameObject("Level").transform;
            BuildLevel();
            var dummies = new GameObject("Dummies").transform;
            BuildDummies(dummies);

            var spawn = new GameObject("Spawn").transform;
            spawn.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var gate = player.AddComponent<GameplayInputGate>();
            var inventory = player.AddComponent<PlayerInventory>();
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            var camController = rig.GetComponentInChildren<PlayerCameraController>();
            var pc = player.GetComponent<PlayerController>();
            var combat = player.GetComponent<PlayerCombat>();
            PlayerPrototypeBuilder.SetRef(camController, "target", pc);
            PlayerPrototypeBuilder.SetRef(combat, "gate", gate);

            var dev = new GameObject("DevTools");
            dev.AddComponent<DevCursorLock>();
            var respawn = dev.AddComponent<DevFallRespawn>();
            PlayerPrototypeBuilder.SetRef(respawn, "player", pc);
            PlayerPrototypeBuilder.SetRef(respawn, "playerCamera", camController);
            PlayerPrototypeBuilder.SetRef(respawn, "spawnPoint", spawn);

            var policy = dev.AddComponent<CombatScenePolicy>();
            policy.Configure(true, true, true, player.GetComponent<PlayerLockOn>());
            EditorUtility.SetDirty(policy);

            var teaspoon = AssetDatabase.LoadAssetAtPath<ItemDefinition>(TeaspoonPath);
            var tools = dev.AddComponent<DevCombatTestTools>();
            tools.Configure(combat, policy, inventory, teaspoon, spawn, camController);
            EditorUtility.SetDirty(tools);
            var starter = dev.AddComponent<DevCombatStartItems>();
            starter.Configure(inventory, teaspoon);
            EditorUtility.SetDirty(starter);

            // Step 18-1: 마력숲과 같은 정식 HUD(공용 설치). 전투 정책(로컬 해금)에 따라 보인다. 대사·암전 장치가 없어 그 숨김 검사는 하지 않는다.
            OfficialUiBuilder.Install(scene, null, null, player.GetComponent<PlayerHealth>(), inventory, null, null);
            log.AppendLine("official UI: AliceUI_Game (HP, quick slots, chrono)");

            // Step 10 아기 인형 구역(프리팹이 있을 때만).
            var babyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollBuilder.PrefabPath);
            if (babyPrefab != null)
            {
                var babies = new GameObject("BabyDolls").transform;
                BuildBabyZone(babies, babyPrefab);
                var babyTools = dev.AddComponent<DevBabyDollTools>();
                babyTools.Configure(babyPrefab, player.GetComponent<PlayerHealth>(), tools);
                var giantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollBuilder.GiantPrefabPath);
                if (giantPrefab != null) babyTools.ConfigureGiant(giantPrefab, BuildGiantZone(babies, giantPrefab), camController);
                EditorUtility.SetDirty(babyTools);
                log.AppendLine("baby doll zone: " + babies.childCount + " babies");
            }
            else log.AppendLine("baby doll zone skipped (prefab missing)");

            // Step 14 오뚝이 구역(프리팹이 있을 때만). 혼합 구역의 아기는 DevBabyDollTools가 함께 재생성한다.
            var tumblerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TumblerBuilder.PrefabPath);
            if (tumblerPrefab != null && babyPrefab != null)
            {
                var tumblers = new GameObject("Tumblers").transform;
                BuildTumblerZone(tumblers, tumblerPrefab, babyPrefab, out var solo, out var mixed);
                var tumblerTools = dev.AddComponent<DevTumblerTools>();
                tumblerTools.Configure(tumblerPrefab, player.GetComponent<PlayerHealth>(), tools, camController, solo, mixed, markMat);
                EditorUtility.SetDirty(tumblerTools);
                log.AppendLine("tumbler zone: " + tumblers.childCount + " enemies");
            }
            else log.AppendLine("tumbler zone skipped (prefab missing)");

            var attackerTarget = player.transform;
            foreach (var a in Object.FindObjectsByType<DevCombatAttacker>(FindObjectsSortMode.InstanceID))
            {
                a.Configure(attackerTarget, a.transform.Find("Telegraph")?.GetComponent<Renderer>());
                EditorUtility.SetDirty(a);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            log.Append($"Built {ScenePath}");
            return log.ToString();
        }

        // ---------------------------------------------------------------- Level

        static void BuildLevel()
        {
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(44f, 1f, 44f), groundMat);
            Box("Wall N", new Vector3(0f, 1.5f, 22f), new Vector3(44f, 3f, 1f), wallMat);
            Box("Wall S", new Vector3(0f, 1.5f, -22f), new Vector3(44f, 3f, 1f), wallMat);
            // 동쪽 벽은 가운데 6m를 열어 오뚝이 구역(Step 14)으로 잇는다.
            Box("Wall E North", new Vector3(22f, 1.5f, 12.5f), new Vector3(1f, 3f, 19f), wallMat);
            Box("Wall E South", new Vector3(22f, 1.5f, -12.5f), new Vector3(1f, 3f, 19f), wallMat);
            Box("Wall W", new Vector3(-22f, 1.5f, 0f), new Vector3(1f, 3f, 44f), wallMat);

            // 이동 지형(회피 전진·경사·턱 이탈 확인): 경사 20도, 계단 0.2m, 턱 높이 1.2m.
            var ramp = Box("Slope 20deg", new Vector3(-8f, 0.9f, -10f), new Vector3(4f, 0.4f, 6f), blockMat);
            ramp.transform.localRotation = Quaternion.Euler(-20f, 0f, 0f);
            Label("경사 20°", new Vector3(-8f, 0.05f, -6f), true);
            for (int i = 0; i < 6; i++) Box($"Stair {i + 1}", new Vector3(0f, 0.1f + i * 0.2f, -8f - i * 0.4f), new Vector3(3f, 0.2f + i * 0.4f, 0.4f), blockMat);
            Label("계단 0.2m", new Vector3(0f, 0.05f, -6.5f), true);
            Box("Ledge 1.2m", new Vector3(8f, 0.6f, -11f), new Vector3(5f, 1.2f, 6f), blockMat);
            Label("턱 1.2m (위에서 회피로 떨어지기)", new Vector3(8f, 0.05f, -7.3f), true);
            Box("Pillar", new Vector3(-4f, 1.5f, 6f), new Vector3(1f, 3f, 1f), wallMat);
            Label("기둥 (회피로 벽에 막히기)", new Vector3(-4f, 0.05f, 4.8f), true);
            Label("시작 지점", new Vector3(0f, 0.05f, -1.2f), true);
        }

        static void BuildDummies(Transform parent)
        {
            // 기본 더미 3개: 정면 2m 안쪽, 연속 공격·콤보 확인.
            Dummy(parent, "Dummy Front", new Vector3(0f, 0f, 1.6f), 0.4f, 1.6f, false);
            Dummy(parent, "Dummy Left", new Vector3(-2.5f, 0f, 1.6f), 0.4f, 1.6f, false);
            var multi = Dummy(parent, "Dummy MultiCollider", new Vector3(2.5f, 0f, 1.6f), 0.4f, 1.6f, true);
            Label("여러 콜라이더(한 번만 맞아야 함)", multi.transform.position + new Vector3(0f, 0.05f, -0.9f), true);

            // 거리·각도 경계 구역(x=12): 플레이어를 표시 위치(노란 점)에 세우고 +Z를 보며 공격.
            var origin = new Vector3(12f, 0f, 0f);
            Mark(origin, "여기서 +Z를 보고 공격");
            Dummy(parent, "Dummy Range In (1.45)", origin + new Vector3(0f, 0f, 1.45f + 0.15f), 0.15f, 1.6f, false); // 가장 가까운 점 1.45m: 맞음
            Dummy(parent, "Dummy Range Out (1.65)", origin + new Vector3(1.0f, 0f, 1.85f), 0.15f, 1.6f, false); // 원점에서 약 2.1m: 안 맞음
            var a40 = Quaternion.Euler(0f, 40f, 0f) * Vector3.forward * 1.1f;
            var a55 = Quaternion.Euler(0f, -55f, 0f) * Vector3.forward * 1.1f;
            Dummy(parent, "Dummy Angle In (40deg)", origin + a40, 0.1f, 1.6f, false);
            Dummy(parent, "Dummy Angle Out (-55deg)", origin + a55, 0.1f, 1.6f, false);
            Label("거리·각도 경계", origin + new Vector3(0f, 0.05f, -1.2f), true);

            // 벽 뒤 더미(x=-12): 얇은 벽 너머 1.4m. 가시선이 막혀 맞지 않아야 한다.
            var wallOrigin = new Vector3(-12f, 0f, 0f);
            Mark(wallOrigin, "여기서 +Z를 보고 공격");
            Box("Thin Wall", wallOrigin + new Vector3(0f, 1.25f, 0.8f), new Vector3(2.4f, 2.5f, 0.1f), wallMat);
            Dummy(parent, "Dummy Behind Wall", wallOrigin + new Vector3(0f, 0f, 1.2f), 0.2f, 1.6f, false);
            Label("벽 뒤(맞지 않아야 함)", wallOrigin + new Vector3(0f, 0.05f, -1.2f), true);

            // 위·아래(z=12): 2.5m 단 위 더미(높이 밖), 1m 구덩이 안 더미(-0.3m 아래).
            var hOrigin = new Vector3(0f, 0f, 12f);
            Mark(hOrigin, "여기서 +Z를 보고 공격");
            Box("High Platform", hOrigin + new Vector3(-1.5f, 1.25f, 1.6f), new Vector3(1.2f, 2.5f, 1.2f), blockMat);
            Dummy(parent, "Dummy Above (2.5m)", hOrigin + new Vector3(-1.5f, 2.5f, 1.6f), 0.3f, 1.2f, false);
            Label("높은 단 위 더미(안 맞아야 함)", hOrigin + new Vector3(-1.5f, 0.05f, 0.4f), true);

            // 턱 위에서 아래(1.2m 턱 동쪽 가장자리): 키 0.8m 더미는 발보다 0.4m 아래까지만 있어 높이 범위(-0.3m) 밖.
            var ledgeEdge = new Vector3(10.2f, 1.2f, -11f);
            Mark(ledgeEdge, "턱 위에서 +X를 보고 공격");
            Dummy(parent, "Dummy Below Ledge", new Vector3(11.0f, 0f, -11f), 0.25f, 0.8f, false);

            // 주기 공격 더미(z=-16 근처 구석): 0.4초 예고 → 1.2m·120도·피해 15.
            Attacker(parent, "Periodic Attacker", new Vector3(14f, 0f, -14f));
            Label("주기 공격 더미(예고 0.4초, 15 피해)", new Vector3(14f, 0.05f, -12.2f), true);
        }

        /// <summary>
        /// Step 10 아기 인형 검수 구역. 모두 시작 지점(0,0,0)에서 10m 넘게 떨어져 있어 기존 더미 검수를 방해하지 않는다(감지 6m).
        /// 1마리 평지, 2마리 동시, 벽 가림, 1.2m 턱 위(떨어지지 않아야 함), 경사 아래.
        /// </summary>
        static void BuildBabyZone(Transform parent, GameObject prefab)
        {
            Label("아기 구역 시작 (+Z로 걸어가면 감지 6m)", new Vector3(-8f, 0.05f, 8.2f), true);
            Mark(new Vector3(-8f, 0f, 8.8f), "아기 1마리(평지)");
            Baby(parent, prefab, "Baby Flat", new Vector3(-8f, 0f, 16f), 180f);

            Mark(new Vector3(-16f, 0f, 10f), "아기 2마리 동시");
            Baby(parent, prefab, "Baby Pair A", new Vector3(-17.2f, 0f, 16.5f), 180f);
            Baby(parent, prefab, "Baby Pair B", new Vector3(-14.8f, 0f, 18.5f), 180f);

            // 벽 가림: 아기는 벽 북쪽. 앨리스가 벽 남쪽에 붙어 서면 1.5m 안이어도 공격하지 않아야 한다.
            Box("Baby Wall", new Vector3(14f, 1.25f, 15.6f), new Vector3(3f, 2.5f, 0.2f), wallMat);
            Mark(new Vector3(14f, 0f, 15.1f), "벽에 붙어 서기(벽 너머 아기 공격 없음)");
            Baby(parent, prefab, "Baby Behind Wall", new Vector3(14f, 0f, 17.5f), 180f);

            // 턱 위: 1.2m 블록 위 아기. 앨리스가 아래(서쪽)에서 다가가면 가장자리에서 멈추고 떨어지지 않아야 한다(D10).
            Box("Baby Ledge 1.2m", new Vector3(-17f, 0.6f, -6f), new Vector3(4f, 1.2f, 4f), blockMat);
            Mark(new Vector3(-12.5f, 0f, -6f), "턱 아래(아기가 떨어지지 않아야 함)");
            Baby(parent, prefab, "Baby On Ledge", new Vector3(-17.5f, 1.2f, -6f), 90f);

            // 경사: 20도 경사 아래쪽 남쪽. 앨리스가 경사를 오르면 따라 올라온다.
            Label("경사 아래 아기(경사로 유도)", new Vector3(-8f, 0.05f, -18.4f), true);
            Baby(parent, prefab, "Baby Below Slope", new Vector3(-8f, 0f, -17f), 0f);
        }

        /// <summary>
        /// Step 14 오뚝이 검수 구역(x 22~92). 가장 가까운 기존 구역(x 14)에서 15m 넘게 떨어져 감지 10m가 겹치지 않는다.
        /// 단독, 혼합(아기 2 + 오뚝이 1), 벽 가림, 계단·경사 단, 턱 위. 남쪽 가장자리(z −22)는 벽이 없는 낭떠러지다(낙하 복구 확인).
        /// </summary>
        static void BuildTumblerZone(Transform parent, GameObject tumbler, GameObject baby, out Transform solo, out Transform mixed)
        {
            Box("Tumbler Floor", new Vector3(57f, -0.5f, 0f), new Vector3(70f, 1f, 44f), groundMat);
            Box("Tumbler Wall N", new Vector3(57f, 1.5f, 22f), new Vector3(70f, 3f, 1f), wallMat);
            Box("Tumbler Wall E", new Vector3(92f, 1.5f, 0f), new Vector3(1f, 3f, 44f), wallMat);
            Label("→ 오뚝이 구역", new Vector3(20f, 0.05f, 0f), true);

            solo = Entry("TumblerSoloEntry", new Vector3(30f, 0f, 0f));
            Mark(solo.position, "오뚝이 1마리(평지)");
            Baby(parent, tumbler, "Tumbler Solo", new Vector3(42f, 0f, 0f), 270f);

            mixed = Entry("TumblerMixedEntry", new Vector3(56f, 0f, 4f));
            Mark(mixed.position, "혼합(아기 2 + 오뚝이 1)");
            Baby(parent, baby, "Mixed Baby A", new Vector3(67f, 0f, 2.5f), 270f);
            Baby(parent, baby, "Mixed Baby B", new Vector3(67f, 0f, 5.5f), 270f);
            Baby(parent, tumbler, "Tumbler Mixed", new Vector3(70.5f, 0f, 4f), 270f);

            // 벽 가림: 벽 서쪽에 서면 4m 안이어도 브레스가 오지 않아야 한다.
            Box("Tumbler Cover", new Vector3(38f, 1.25f, 17f), new Vector3(0.2f, 2.5f, 5f), wallMat);
            Mark(new Vector3(36.5f, 0f, 17f), "벽 뒤에 서기(브레스가 막혀야 함)");
            Baby(parent, tumbler, "Tumbler Behind Wall", new Vector3(41f, 0f, 17f), 270f);

            // 계단 0.2m·경사 20도로 오르는 1.2m 단. 단 위에 서면 오뚝이가 따라 올라온다.
            Box("Tumbler Deck 1.2m", new Vector3(66f, 0.6f, -16f), new Vector3(5f, 1.2f, 8f), blockMat);
            for (int i = 0; i < 6; i++) Box($"Tumbler Stair {i + 1}", new Vector3(68.7f + i * 0.4f, 0.6f - i * 0.1f, -14f), new Vector3(0.4f, 1.2f - i * 0.2f, 3f), blockMat);
            var ramp = Box("Tumbler Slope 20deg", new Vector3(70.08f, 0.412f, -18f), new Vector3(3.51f, 0.4f, 3f), blockMat);
            ramp.transform.localRotation = Quaternion.Euler(0f, 0f, -20f);
            Mark(new Vector3(65f, 1.2f, -16f), "단 위(계단·경사로 따라 올라옴)");
            Baby(parent, tumbler, "Tumbler Stairs Slope", new Vector3(75f, 0f, -16f), 270f);

            // 턱 위: 아래에서 다가가면 가장자리에서 멈춰야 한다.
            Box("Tumbler Ledge 1.2m", new Vector3(45f, 0.6f, -17f), new Vector3(4f, 1.2f, 4f), blockMat);
            Mark(new Vector3(37.5f, 0f, -17f), "턱 아래(오뚝이가 떨어지지 않아야 함)");
            Baby(parent, tumbler, "Tumbler On Ledge", new Vector3(45.5f, 1.2f, -17f), 270f);
            Label("남쪽 가장자리 = 낭떠러지", new Vector3(45f, 0.05f, -21f), true);

            static Transform Entry(string name, Vector3 position)
            {
                var t = new GameObject(name).transform;
                t.SetParent(levelRoot, false);
                t.SetPositionAndRotation(position, Quaternion.Euler(0f, 90f, 0f));
                return t;
            }
        }

        /// <summary>
        /// Step 20 거대 아기 인형 단독 구역(오뚝이 구역 바닥의 북동쪽). 가장 가까운 다른 적(혼합 구역 오뚝이 x 70.5, z 4)에서 18m 넘게 떨어져 있어
        /// 이 구역에서 싸우는 동안 감지 범위(오뚝이 10m, 인형 6m)가 겹치지 않는다. 시작 표지는 감지 6m 밖이다.
        /// </summary>
        static Transform BuildGiantZone(Transform parent, GameObject giant)
        {
            var entry = new GameObject("GiantBabyEntry").transform;
            entry.SetParent(levelRoot, false);
            entry.position = new Vector3(85f, 0f, 6f);
            Mark(entry.position, "거대 아기 인형 1마리(평지)");
            Baby(parent, giant, "Giant Baby", new Vector3(85f, BabyDollBuilder.SkinWidth, 15f), 180f); // 서 있는 높이에서 시작
            return entry;
        }

        static void Baby(Transform parent, GameObject prefab, string name, Vector3 feet, float yaw)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
        }

        static GameObject Dummy(Transform parent, string name, Vector3 feet, float radius, float height, bool multi)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = feet;
            root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            body.GetComponent<Renderer>().sharedMaterial = dummyMat;
            if (multi)
            {
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.name = "Head";
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, height + 0.2f, 0f);
                head.transform.localScale = Vector3.one * 0.45f;
                head.GetComponent<Renderer>().sharedMaterial = dummyMat;
                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arm.name = "Arm";
                arm.transform.SetParent(root.transform, false);
                arm.transform.localPosition = new Vector3(0.5f, height * 0.7f, 0f);
                arm.transform.localScale = new Vector3(0.6f, 0.15f, 0.15f);
                arm.GetComponent<Renderer>().sharedMaterial = dummyMat;
            }
            root.AddComponent<EnemyHealth>();
            root.AddComponent<DevCombatDummy>();
            return root;
        }

        static void Attacker(Transform parent, string name, Vector3 feet)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = feet;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
            body.GetComponent<Renderer>().sharedMaterial = attackerMat;
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing";
            nose.transform.SetParent(root.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.8f, 0.35f);
            nose.transform.localScale = new Vector3(0.15f, 0.15f, 0.3f);
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            var tele = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tele.name = "Telegraph";
            tele.transform.SetParent(root.transform, false);
            tele.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            tele.transform.localScale = new Vector3(2.4f, 0.005f, 2.4f);
            tele.GetComponent<Renderer>().sharedMaterial = attackerMat;
            Object.DestroyImmediate(tele.GetComponent<Collider>());
            root.AddComponent<EnemyHealth>();
            root.AddComponent<DevCombatAttacker>();
        }

        static void Mark(Vector3 feet, string text)
        {
            var m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            m.name = "Mark " + text;
            m.transform.SetParent(levelRoot, false);
            m.transform.position = feet + new Vector3(0f, 0.005f, 0f);
            m.transform.localScale = new Vector3(0.3f, 0.005f, 0.3f);
            m.GetComponent<Renderer>().sharedMaterial = markMat;
            Object.DestroyImmediate(m.GetComponent<Collider>());
            Label(text, feet + new Vector3(0f, 0.05f, -0.5f), true);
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
            tm.characterSize = 0.05f;
            tm.fontSize = 48;
            tm.color = new Color(1f, 1f, 1f, 0.9f);
        }

        static Material EnsureMaterial(string name, Color color)
        {
            string path = $"{DataFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.GetColor("_BaseColor") != color)
            {
                mat.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }
    }
}
