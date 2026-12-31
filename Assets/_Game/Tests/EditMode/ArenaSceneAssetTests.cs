using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlicesLastHope.Arena;
using AlicesLastHope.Editor;
using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Tests
{
    /// <summary>Step 19-2 경기장: 가져온 에셋의 GUID·참조, 플레이 씬 구성과 아트 원본 유지, 이탈 방지 벽의 틈과 도달 가능 여부.</summary>
    public sealed class ArenaSceneAssetTests
    {
        const string Folder = "Assets/Alice project/3. Objects/Arena/";

        Scene scene;

        [OneTimeSetUp]
        public void Open()
        {
            scene = EditorSceneManager.OpenScene(ArenaSceneBuilder.GameScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
        }

        [OneTimeTearDown]
        public void Close() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        T[] All<T>() where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
        Transform Root(string name) => scene.GetRootGameObjects().Single(r => r.name == name).transform;

        [Test]
        public void Import_KeepsGuids_GateTexturesCappedAt4096()
        {
            foreach (var (path, guid) in new[]
            {
                (ArenaSceneBuilder.ArtScenePath, "377a8a2bfdf7e48619b38d0ae34eb815"), (Folder + "Meshes/ARV_Gate.asset", "c0fc222afe3b1417ebf797c03ca45502"),
                (Folder + "Meshes/outdoor_terrain.asset", "3f9e680e0a4494706b3287847534f79c"), (Folder + "Materials/MAT_ArenaGate.mat", "f365cd42202d3474db22641ae58c555f"),
                (Folder + "Textures/T_ArenaGate_BaseColor.png", "0dec2827cfeeb4bfeade148ce190777c"), (Folder + "Textures/T_ArenaGate_Normal.png", "93ece39e060604691958d61fe0a3cd87"),
            })
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid), path);
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder + "Textures" }))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
                Assert.That(Mathf.Max(tex.width, tex.height), Is.LessThanOrEqualTo(4096), tex.name);
            }
        }

        [Test]
        public void PlayScene_NoMissingReferences_NoPinkMaterials()
        {
            foreach (var t in All<Transform>()) Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), Is.Zero, t.name);
            foreach (var f in All<MeshFilter>()) Assert.That(f.sharedMesh, Is.Not.Null, f.name + " mesh");
            foreach (var c in All<MeshCollider>()) Assert.That(c.sharedMesh, Is.Not.Null, c.name + " collider mesh");
            foreach (var r in All<Renderer>())
                foreach (var m in r.sharedMaterials)
                    Assert.That(m != null && m.shader != null && m.shader.isSupported && !m.shader.name.Contains("InternalErrorShader"), Is.True, r.name + " material");
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Folder + "Materials" }))
            {
                var so = new SerializedObject(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)));
                var tex = so.FindProperty("m_SavedProperties.m_TexEnvs");
                for (int i = 0; i < tex.arraySize; i++)
                {
                    var p = tex.GetArrayElementAtIndex(i).FindPropertyRelative("second.m_Texture");
                    Assert.That(p.objectReferenceValue != null || p.objectReferenceInstanceIDValue == 0, Is.True, so.targetObject.name + " lost a texture");
                }
            }
        }

        [Test]
        public void PlayScene_Wired_SingleSystems_BlocksAndToysAsPlanned_RegisteredLast()
        {
            Assert.That(All<Camera>().Count(c => c.isActiveAndEnabled), Is.EqualTo(1));
            Assert.That(All<AudioListener>().Count(c => c.isActiveAndEnabled), Is.EqualTo(1));
            Assert.That(All<UnityEngine.EventSystems.EventSystem>().Length, Is.LessThanOrEqualTo(1));
            Assert.That(All<ArenaFlow>().Length == 1 && All<Chapter0Director>().Length == 1 && All<AlicesLastHope.UI.OfficialUi>().Length == 1, Is.True);
            var so = new SerializedObject(All<ArenaFlow>()[0]);
            foreach (var f in new[] { "director", "cutscenes", "inventory", "inventoryController", "completion", "recovery", "player", "playerCamera", "health", "fader", "arrivalSpawn", "insideSpawn", "arenaCenter", "finishTarget" })
                Assert.That(so.FindProperty(f).objectReferenceValue, Is.Not.Null, f);

            var ring = All<BoxCollider>().Where(c => c.name.StartsWith("Wall_")).ToArray();
            Assert.That(ring.Length == 32 && ring.All(c => c.gameObject.layer == 0 && c.gameObject.activeInHierarchy), Is.True, "arena walls block the camera");
            Assert.That(All<BoxCollider>().Single(c => c.name.StartsWith("Block_Entrance")).gameObject.activeSelf, Is.False);
            Assert.That(All<BoxCollider>().Single(c => c.name.StartsWith("Block_Exit")).gameObject.activeSelf, Is.True);
            var zone = Root("GameFlow").Find(ArenaSceneBuilder.BossZoneName).GetComponent<BoxCollider>();
            Assert.That(zone.gameObject.activeSelf && zone.isTrigger && All<ArenaFlow>()[0].BossStage.StartZone == zone, Is.True, "boss start zone");
            float zoneNear = Vector3.Distance(zone.transform.position, All<ArenaFlow>()[0].ArenaCenter.position) - zone.size.z * 0.5f;
            Assert.That(zone.size.x * 0.5f, Is.GreaterThan(Mathf.Sqrt(ArenaSceneBuilder.ArenaRadius * ArenaSceneBuilder.ArenaRadius - zoneNear * zoneNear)), "no way around the zone");

            var toys = Root(ArenaSceneBuilder.ToysRootName);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(toys.gameObject), Is.EqualTo(ArenaSceneBuilder.ToysPrefabPath));
            Assert.That((toys.childCount, toys.GetComponentsInChildren<Collider>(true).Length, toys.GetComponentsInChildren<Light>(true).Length), Is.EqualTo((29, 11, 13)), "11 fixed + 5 mobiles + 13 lights");

            var paths = EditorBuildSettings.scenes.Select(s => s.path).ToList();
            Assert.That(paths.Count(p => p == ArenaSceneBuilder.GameScenePath), Is.EqualTo(1));
            Assert.That(paths[^1], Is.EqualTo(ArenaSceneBuilder.GameScenePath));
            Assert.That(paths[^2], Is.EqualTo(MagicForestSceneBuilder.GameScenePath), "existing order kept");
        }

        [Test]
        public void PlayScene_KeepsArtLayoutAndLights()
        {
            var art = EditorSceneManager.OpenScene(ArenaSceneBuilder.ArtScenePath, OpenSceneMode.Additive);
            try
            {
                Dictionary<string, int> Describe(Transform root)
                {
                    var set = new Dictionary<string, int>();
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        var l = t.GetComponent<Light>();
                        string key = $"{t.name}|{t.position:F3}|{t.eulerAngles:F2}|{t.lossyScale:F3}|{t.gameObject.activeSelf}|{(l != null ? l.intensity + "/" + l.color : "")}";
                        set[key] = set.TryGetValue(key, out int n) ? n + 1 : 1;
                    }
                    return set;
                }
                foreach (var name in new[] { "Arena", "Directional Light" })
                    Assert.That(Describe(Root(name)), Is.EquivalentTo(Describe(art.GetRootGameObjects().Single(r => r.name == name).transform)), name);
            }
            finally { EditorSceneManager.CloseScene(art, true); }
        }

        [Test]
        public void UnicornBoss_ImportKeepsOriginal_VariantValues_SceneWired()
        {
            const string unicorn = "Assets/Alice project/2. Characters/UNI_Unicorn/";
            foreach (var (path, guid) in new[]
            {
                (unicorn + "Models/UNI_Model.fbx", "67fbb2497381a4ef3bc50c884c4d91aa"), (unicorn + "Battle/UNI_BossBattle.controller", "be739f53a118c44428dd33818f1c0698"),
                (unicorn + "Materials/M_Unicorn.mat", "1b49f2f242dd74f619ca1e2c0c67e6a3"), ("Assets/Alice project/3. Objects/GiantRoom/FX/fx_smoke.png", "f84ab38886290418aaafe817b9b54106"),
            })
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid), path);

            // 원본 프리팹은 기획자 값 그대로, 바꾼 값은 Variant에만
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(UnicornBossBuilder.SourceGuid)).GetComponent<AliceProto.UnicornBoss>();
            Assert.That((source.maxHp, source.dashWarn, source.wallDaze, source.dashAimLock, source.wakeWarnTime, source.hitBoxTrigger, source.applyHitKnock), Is.EqualTo((120, 0.3f, 0.5f, 0f, 0f, true, true)));
            var boss = All<AliceProto.UnicornBoss>().Single();
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(boss.gameObject), Is.EqualTo(UnicornBossBuilder.VariantPath));
            Assert.That((boss.maxHp, boss.dashWarn, boss.dashAimLock, boss.wallDaze, boss.wakeWarnTime, boss.hitBoxTrigger, boss.applyHitKnock), Is.EqualTo((400, 0.8f, 0.25f, 0.8f, 0.8f, false, false)));
            foreach (var b in new[] { source, boss })
            {
                Assert.That((b.hornDamage, b.swipeDamage, b.spinDamage, b.dashDamage, b.wakeDamage, b.dashCount), Is.EqualTo((20, 10, 25, 50, 20, 3)));
                Assert.That((b.chaseSpeed, b.farChaseSpeed, b.turnSpeed, b.patternRest, b.specialCooldown, b.groggyTime, b.bossScale, b.arenaRadius), Is.EqualTo((5f, 12f, 170f, 0.7f, 20f, 8f, 3.3f, 43.4f)));
            }

            var flow = All<ArenaFlow>()[0];
            Assert.That(boss.gameObject.activeSelf, Is.False, "off until the fight starts");
            Assert.That(Vector3.Distance(boss.transform.position, flow.ArenaCenter.position) < 0.01f && boss.useArenaCenter && Vector3.Distance(boss.arenaCenter, flow.ArenaCenter.position) < 0.01f, Is.True);
            Assert.That(All<AliceProto.UnicornBossTestKeys>(), Is.Empty, "no bare number keys");
            Assert.That(boss.GetComponent<AliceProto.UnicornBossFX>().shakeCamera, Is.False);
            Assert.That(boss.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer("Enemy")));
            Assert.That(boss.target != null && boss.target.gameObject == flow.Player.gameObject, Is.True);
            foreach (var (o, fields) in new (Object, string[])[]
            {
                (boss.GetComponent<AlicesLastHope.Enemies.UnicornBossLink>(), new[] { "boss", "player", "target" }), (boss.GetComponent<AlicesLastHope.Enemies.UnicornBossWarnings>(), new[] { "boss", "material" }),
                (flow.BossFight, new[] { "flow", "boss", "ui", "playerCamera", "gateWalls" }), (flow.BossStage, new[] { "flow", "fight", "ui", "startZone" }), (flow, new[] { "bossFight", "bossStage" }),
            })
            {
                var so = new SerializedObject(o);
                foreach (var f in fields) Assert.That(so.FindProperty(f).objectReferenceValue, Is.Not.Null, o.GetType().Name + "." + f);
            }
        }

        [Test]
        public void UnicornDefeat_PaysOncePerSession_NewGameClears()
        {
            GameSessionState.ResetForTests();
            try
            {
                Assert.That((GameSessionState.TryRecordUnicornDefeat(100), GameSessionState.TryRecordUnicornDefeat(100)), Is.EqualTo((true, false)));
                Assert.That((GameSessionState.UnicornDefeated, GameSessionState.Inventory.Chrono), Is.EqualTo((true, 100)));
                GameSessionState.StartNewGame();
                Assert.That((GameSessionState.UnicornDefeated, GameSessionState.Inventory.Chrono), Is.EqualTo((false, 0)));
            }
            finally { GameSessionState.ResetForTests(); }
        }

        /// <summary>보스 개발 키가 Unity 단축키와 겹치면 Editor가 먼저 받아 작동하지 않는다(검수에서 Ctrl+Shift+B와 N이 겹쳤다).</summary>
        [TestCase(AlicesLastHope.Dev.DevArenaTools.StartBossKey)]
        [TestCase(AlicesLastHope.Dev.DevArenaTools.SpecialDashKey)]
        [TestCase(AlicesLastHope.Dev.DevArenaTools.BossCameraKey)]
        public void BossDevKey_IsFreeInUnityShortcuts(UnityEngine.InputSystem.Key key)
        {
            Assert.That(System.Enum.TryParse(key.ToString(), true, out KeyCode code), Is.True);
            const UnityEditor.ShortcutManagement.ShortcutModifiers ctrlShift = UnityEditor.ShortcutManagement.ShortcutModifiers.Action | UnityEditor.ShortcutManagement.ShortcutModifiers.Shift;
            var manager = UnityEditor.ShortcutManagement.ShortcutManager.instance;
            var taken = manager.GetAvailableShortcutIds().Where(id => manager.GetShortcutBinding(id).keyCombinationSequence.Any(k => k.keyCode == code && k.modifiers == ctrlShift)).ToArray();
            Assert.That(taken, Is.Empty);
        }

        /// <summary>전투 중 투명벽을 켜면 중심에서 어느 방향이든 43.4m 근처에서 막혀, 보스 공격이 닿지 않는 관문 틈이 없다.</summary>
        [Test]
        public void BossGateWalls_CloseTheRing_OffByDefault()
        {
            var flow = All<ArenaFlow>()[0];
            var walls = flow.BossFight.GateWalls;
            Assert.That(walls.activeSelf, Is.False);
            Assert.That(walls.GetComponentsInChildren<BoxCollider>(true).All(c => c.gameObject.layer == 0 && !c.isTrigger), Is.True);
            var player = flow.Player.gameObject;
            player.SetActive(false);
            try
            {
                float Farthest()
                {
                    Physics.SyncTransforms();
                    float worst = 0f;
                    for (float a = 0f; a < 360f; a += 0.25f)
                        foreach (float h in new[] { 0.9f, 3f })
                            worst = Mathf.Max(worst, Physics.Raycast(flow.ArenaCenter.position + Vector3.up * h, Quaternion.Euler(0f, a, 0f) * Vector3.forward, out var hit, 60f, 1, QueryTriggerInteraction.Ignore) ? hit.distance : 60f);
                    return worst;
                }
                Assert.That(Farthest(), Is.GreaterThan(46f), "gates are open outside the fight");
                walls.SetActive(true);
                Assert.That(Farthest(), Is.LessThan(43.7f));
            }
            finally
            {
                walls.SetActive(false);
                player.SetActive(true);
                Physics.SyncTransforms();
            }
        }

        /// <summary>도착 지점에서 걸어서 갈 수 있는 칸(0.5m 격자)을 모두 채워, 중앙·북쪽 출구에 닿고 맵 밖으로는 새지 않는지 본다.</summary>
        [Test]
        public void Walls_ReachCenterAndExit_NoLeakOutside()
        {
            var flow = All<ArenaFlow>()[0];
            var player = flow.Player.gameObject;
            player.SetActive(false);
            Physics.SyncTransforms();
            try
            {
                const float cell = 0.5f;
                Vector3 start = flow.ArrivalSpawn.position, center = flow.ArenaCenter.position;
                var seen = new Dictionary<Vector2Int, float> { [Vector2Int.zero] = start.y };
                var queue = new Queue<Vector2Int>();
                queue.Enqueue(Vector2Int.zero);
                while (queue.Count > 0)
                {
                    var c = queue.Dequeue();
                    float y = seen[c];
                    var from = new Vector3(start.x + c.x * cell, y + 0.9f, start.z + c.y * cell);
                    foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                    {
                        var n = c + d;
                        if (seen.ContainsKey(n)) continue;
                        var to = new Vector3(start.x + n.x * cell, y + 0.9f, start.z + n.y * cell);
                        if (Physics.SphereCast(from, 0.25f, (to - from).normalized, out _, cell, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (Physics.CheckSphere(to, 0.25f, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                        if (!Physics.Raycast(to, Vector3.down, out var hit, 2.4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                        seen[n] = hit.point.y;
                        Assert.That(seen.Count, Is.LessThan(60000), "leaked: too many reachable cells");
                        Vector3 p = hit.point;
                        float r = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(center.x, center.z));
                        Assert.That(r < 51f || (p.x > -42.6f && p.x < 6f && p.z > -198.5f && p.z < -167f), Is.True, $"leaked outside at {p:F1}, {r:F1} m from the centre");
                        queue.Enqueue(n);
                    }
                }
                bool Reached(Vector3 p) => Enumerable.Range(-1, 3).SelectMany(x => Enumerable.Range(-1, 3).Select(z => new Vector2Int(Mathf.RoundToInt((p.x - start.x) / cell) + x, Mathf.RoundToInt((p.z - start.z) / cell) + z))).Any(seen.ContainsKey);
                Assert.That(Reached(flow.InsideSpawn.position), Is.True, "inside the gate");
                Assert.That(Reached(center), Is.True, "arena centre");
                Assert.That(Reached(flow.FinishTarget.transform.position), Is.True, "north exit");
                TestContext.WriteLine("reachable cells " + seen.Count);
            }
            finally { player.SetActive(true); }
        }
    }
}
