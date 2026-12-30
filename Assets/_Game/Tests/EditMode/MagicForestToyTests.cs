using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlicesLastHope.Editor;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Tests
{
    /// <summary>
    /// Step 19-1 마력숲 장난감: 가져온 에셋의 GUID·참조·텍스처 연결, 플레이 씬의 장식 구성(루트 1개, 고정 39·모빌 14·조명 42),
    /// 승인된 조우·체크포인트·스폰 위치 유지와 장난감 충돌체 겹침 없음.
    /// </summary>
    public sealed class MagicForestToyTests
    {
        const string PropsFolder = "Assets/Alice project/Proto Maps/Kit/Props/";
        const string ArenaToysPath = "Assets/Alice project/Toy_Patch/Arena_Toys.prefab";

        // 받은 패키지의 모델 GUID
        static readonly (string toy, string guid)[] Models =
        {
            ("Q_CribMobile", "3a72cb3ba019a439bba929e0247adb01"), ("Q_MossBear", "393729332155f4506a8903d20cc9fc5f"),
            ("Q_MusicBox", "0f6ec561e15724f4bada40fc929c0012"), ("Q_SpinningTop", "9f9f80419155f4cf785082ce196c4196"),
            ("Q_StackRings", "ef3490f51fee6475cbdb93d3c62619f8"), ("Q_StumpHouse", "f7dff4f5990b84e8ca987220a2e4fb3d"),
            ("Q_ToyBlocks", "5dd19313efb5b4614ae479f6ebfb5582"), ("Q_ToySoldier", "9803313c83f574a93acb58bb3317b147"),
            ("Q_ToyTrain", "5c11223c104f949d7bd344150ffa73db"), ("Q_WindupMushroom", "564a80efe9d834a8e9180f4de862cab5"),
        };

        // 장난감을 넣기 전 플레이 씬에서 읽은 승인 좌표(main 2954756)
        static readonly (Vector3 center, Vector3 checkpoint, Vector3[] enemies)[] Approved =
        {
            (new(-71.5342f, -5.0557f, -94.1002f), new(-63.9905f, -4.9030f, -91.4956f), new Vector3[] { new(-73.0966f, -5.0129f, -99.5480f), new(-76.0253f, -5.0086f, -101.1898f) }),
            (new(-31.3351f, -4.7417f, -116.4224f), new(-38.7892f, -4.7818f, -119.2343f), new Vector3[] { new(-24.7395f, -4.6691f, -116.9917f), new(-21.2431f, -4.6208f, -116.8321f) }),
            (new(27.1302f, -5.0433f, -121.9368f), new(20.4365f, -5.0891f, -119.6578f), new Vector3[] { new(33.9414f, -4.9561f, -121.4025f), new(35.5510f, -4.8004f, -124.3451f), new(37.4943f, -4.9388f, -122.7724f) }),
            (new(7.8596f, -4.9856f, -145.6801f), new(18.0727f, -4.9200f, -147.5442f), new Vector3[] { new(1.2526f, -5.0026f, -144.0792f), new(-2.1730f, -4.9869f, -144.6969f) }),
            (new(-51.2946f, -4.7442f, -152.4215f), new(-44.5201f, -4.6826f, -148.8819f), new Vector3[] { new(-57.3580f, -4.6417f, -154.8990f), new(-59.5627f, -4.6989f, -152.3713f), new(-60.6384f, -4.6756f, -154.1997f) }),
        };
        static readonly Vector3 ApprovedArrival = new(-15.6800f, -5.2931f, -70.8700f);
        static readonly Vector3 ApprovedNpc = new(-22.1213f, -5.1272f, -77.1283f);
        static readonly Vector3 ApprovedNpcGate = new(-27.7861f, -5.0211f, -76.8468f);
        static readonly Vector3 ApprovedApproach = new(-45.3951f, -4.8970f, -176.9971f);

        static void CheckReferences(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), Is.Zero, t.name + " missing script");
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true)) Assert.That(f.sharedMesh, Is.Not.Null, f.name + " mesh");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Assert.That(r.sharedMaterials, Is.Not.Empty, r.name);
                foreach (var m in r.sharedMaterials)
                    Assert.That(m != null && m.shader != null && m.shader.isSupported && m.shader.name.StartsWith("Universal Render Pipeline/"), Is.True, $"{r.name} material {(m != null ? m.name + " / " + m.shader.name : "missing")}");
            }
        }

        [Test]
        public void Assets_KeepGuids_NoMissingReferences_EachToyUsesItsOwnTextures()
        {
            foreach (var (toy, guid) in Models)
                Assert.That(AssetDatabase.AssetPathToGUID(PropsFolder + toy + "/" + toy + ".fbx"), Is.EqualTo(guid), toy);
            Assert.That(File.Exists("Assets/Alice project/Toy_Patch/Editor/ToyPatchMenu.cs"), Is.False, "the builder places the toys, not the patch menu");

            foreach (string path in new[] { MagicForestSceneBuilder.ToysPrefabPath, ArenaToysPath })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.That(prefab, Is.Not.Null, path);
                CheckReferences(prefab);
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Q_")))
                    foreach (var m in r.sharedMaterials)
                        foreach (var (property, file) in new[] { ("_BaseMap", "base_color.png"), ("_BumpMap", "normal.png") })
                        {
                            string texture = AssetDatabase.GetAssetPath(m.GetTexture(property));
                            Assert.That(texture, Is.EqualTo(PropsFolder + r.name + "/" + file), $"{path}: {r.name} material '{m.name}' {property}");
                        }
            }
        }

        [Test]
        public void PlayScene_OneToyRoot_Counts_ApprovedPositionsKept_NoOverlap()
        {
            var scene = EditorSceneManager.OpenScene(MagicForestSceneBuilder.GameScenePath, OpenSceneMode.Additive);
            try
            {
                Physics.SyncTransforms();
                var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList();
                var roots = all.Where(t => t.name == MagicForestSceneBuilder.ToysRootName).ToList();
                Assert.That(roots.Count, Is.EqualTo(1), "exactly one toy root");
                var toys = roots[0];
                Assert.That(toys.parent, Is.Null);
                Assert.That(toys.position, Is.EqualTo(Vector3.zero));
                Assert.That(toys.rotation, Is.EqualTo(Quaternion.identity));
                Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(toys.gameObject), Is.EqualTo(MagicForestSceneBuilder.ToysPrefabPath), "prefab link kept");
                CheckReferences(toys.gameObject);

                var models = toys.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("Q_")).ToList();
                Assert.That(models.Count(r => r.name != "Q_CribMobile"), Is.EqualTo(39), "fixed toys");
                Assert.That(models.Count(r => r.name == "Q_CribMobile"), Is.EqualTo(14), "mobiles");
                var colliders = toys.GetComponentsInChildren<Collider>(true);
                Assert.That(colliders.Length, Is.EqualTo(39));
                Assert.That(colliders.All(c => c is BoxCollider && c.enabled && !c.isTrigger), Is.True);
                var lights = toys.GetComponentsInChildren<Light>(true);
                Assert.That(lights.Length, Is.EqualTo(42));
                Assert.That(lights.All(l => l.type == LightType.Point && l.shadows == LightShadows.None), Is.True);
                Assert.That(toys.GetComponentsInChildren<MonoBehaviour>(true).Count(b => b.GetType().Name == "FloatBob" && b.enabled), Is.EqualTo(14), "moving mobiles");

                // 승인 좌표
                var flow = scene.GetRootGameObjects().Select(r => r.GetComponentInChildren<ForestFlow>(true)).First(f => f != null);
                var problems = new List<string>();
                void Same(string what, Vector3 actual, Vector3 approved)
                {
                    if (Vector3.Distance(actual, approved) > 0.001f) problems.Add($"{what}: {actual:F4}, approved {approved:F4}");
                }
                void Clear(string what, Vector3 feet, float radius, float height)
                {
                    foreach (var c in colliders)
                        for (float y = radius + 0.05f; y <= height - radius + 0.01f; y += 0.1f)
                            if ((c.ClosestPoint(feet + Vector3.up * y) - (feet + Vector3.up * y)).magnitude < radius) { problems.Add($"{what} overlaps {c.transform.parent.name}"); break; }
                }
                Same("arrival", flow.ArrivalSpawn.position, ApprovedArrival);
                Same("npc", flow.NpcTarget.transform.position, ApprovedNpc);
                Same("npc gate", flow.NpcGate.transform.position, ApprovedNpcGate);
                Same("entrance approach", flow.FinaleApproach.position, ApprovedApproach);
                Clear("arrival", flow.ArrivalSpawn.position, 0.3f, 1.65f);
                Clear("npc", flow.NpcTarget.transform.position, 0.3f, 1.65f);
                Clear("entrance approach", flow.FinaleApproach.position, 0.3f, 1.65f);
                Assert.That(flow.Encounters.Count, Is.EqualTo(Approved.Length));
                for (int i = 0; i < Approved.Length; i++)
                {
                    var e = flow.Encounters[i];
                    Same(e.Id, e.transform.position, Approved[i].center);
                    Same(e.Id + " checkpoint", e.Checkpoint.position, Approved[i].checkpoint);
                    Clear(e.Id + " checkpoint", e.Checkpoint.position, 0.3f, 1.65f);
                    Assert.That(e.Enemies.Count, Is.EqualTo(Approved[i].enemies.Length), e.Id);
                    for (int k = 0; k < e.Enemies.Count; k++)
                    {
                        Same(e.Enemies[k].name, e.Enemies[k].transform.position, Approved[i].enemies[k]);
                        Clear(e.Enemies[k].name, e.Enemies[k].transform.position, 0.5f, 1.2f);
                    }
                }
                foreach (var c in colliders)
                    Assert.That(Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, flow.FinaleZone, flow.FinaleZone.transform.position, flow.FinaleZone.transform.rotation, out _, out _), Is.False, c.transform.parent.name + " in the arena entrance");
                Assert.That(problems, Is.Empty, string.Join("\n", problems));
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
