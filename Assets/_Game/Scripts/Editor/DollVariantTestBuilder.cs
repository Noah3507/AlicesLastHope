using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 아기 인형 변형(찻잔 모자, 단발머리 인형) 시험용 프리팹과 씬 복사본을 만든다.
    /// 원본 BabyDoll 프리팹, 모델, 조정 데이터, CombatTest 씬은 바꾸지 않는다. 이미 있는 복사본은 덮어쓰지 않는다. Build Settings에도 넣지 않는다.
    /// </summary>
    public static class DollVariantTestBuilder
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest_DollVariants.unity";
        public const string TeacupPrefabPath = "Assets/_Game/Prefabs/Enemies/BabyDoll_Teacup.prefab";
        public const string GirlPrefabPath = "Assets/_Game/Prefabs/Enemies/GirlDoll.prefab";
        const string TeacupArt = "Assets/_Game/Art/Characters/TeacupHat";
        const string GirlArt = "Assets/_Game/Art/Characters/GirlDoll";
        const string TeacupModel = TeacupArt + "/PRP_TeacupHat.fbx";
        const string GirlModel = GirlArt + "/MOB_GirlDoll.fbx";
        const string TestDollName = "Baby Flat";

        /// <summary>원본 인형 머리에 맞춘 찻잔 위치와 크기 [초안]. 프리팹 루트 기준(발밑 원점, 정면 +Z), 단위 m.</summary>
        static readonly Vector3 HatPosition = new Vector3(-0.025f, 0.969f, -0.010f);
        const float HatScale = 0.42f;
        /// <summary>시작 위치: 인형 감지 거리(6m) 밖에서 세 인형을 마주 본다.</summary>
        static readonly Vector3 Start = new Vector3(-8f, 0f, 8.8f);

        [MenuItem("AlicesLastHope/Dev/Enemies/Create Or Open Doll Variant Test Scene")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[DollVariantTestBuilder] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log("[DollVariantTestBuilder] " + Build());
        }

        public static string Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                return "Opened existing " + ScenePath;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(CombatTestBuilder.ScenePath) == null) return "Stopped: missing " + CombatTestBuilder.ScenePath;
            var teacup = EnsureTeacup();
            var girl = EnsureGirl();
            if (teacup == null || girl == null) return "Stopped: test prefabs could not be created (see the messages above).";
            AssetDatabase.SaveAssets();
            if (!AssetDatabase.CopyAsset(CombatTestBuilder.ScenePath, ScenePath)) return "Stopped: could not copy the CombatTest scene.";
            var scene = EditorSceneManager.OpenScene(ScenePath);
            string error = SetUpScene(scene, teacup, girl);
            if (error != null)
            {
                EditorSceneManager.OpenScene(CombatTestBuilder.ScenePath);
                AssetDatabase.DeleteAsset(ScenePath);
                return "Stopped: " + error;
            }
            EditorSceneManager.SaveScene(scene);
            return "Created " + ScenePath + ". Press Play to test.";
        }

        static string SetUpScene(Scene scene, GameObject teacup, GameObject girl)
        {
            var roots = scene.GetRootGameObjects();
            var player = roots.Select(r => r.GetComponentInChildren<PlayerController>()).FirstOrDefault(p => p != null);
            var combatTools = roots.Select(r => r.GetComponentInChildren<DevCombatTestTools>()).FirstOrDefault(t => t != null);
            var dolls = roots.FirstOrDefault(r => r.name == "BabyDolls");
            var dollTools = roots.Select(r => r.GetComponentInChildren<DevBabyDollTools>()).FirstOrDefault(t => t != null);
            var original = dolls != null ? dolls.transform.Find(TestDollName) : null;
            if (player == null || combatTools == null || dollTools == null || original == null) return "CombatTest does not have the expected player, DevTools or '" + TestDollName + "'.";

            // 원본(왼쪽), 찻잔(가운데), 단발머리(오른쪽)만 남긴다.
            Vector3 center = original.position;
            Quaternion facing = original.rotation;
            foreach (Transform child in dolls.transform.Cast<Transform>().ToArray())
                if (child != original) Object.DestroyImmediate(child.gameObject);
            original.name = "Original";
            original.position = center + new Vector3(-2f, 0f, 0f);
            Record(original.gameObject);
            Record(original);
            Place(teacup, "Teacup", center, facing, dolls.transform, scene);
            Place(girl, "Girl", center + new Vector3(2f, 0f, 0f), facing, dolls.transform, scene);

            // 리셋 도구는 인형을 모두 원본으로 다시 만들므로 이 씬에서는 끈다. 대상 지정(Awake)은 꺼져 있어도 된다. 되살리려면 Play를 다시 누른다.
            dollTools.enabled = false;
            Record(dollTools);

            var tumblers = roots.FirstOrDefault(r => r.name == "Tumblers");
            if (tumblers != null) tumblers.SetActive(false);
            var tumblerTools = combatTools.GetComponent<DevTumblerTools>();
            if (tumblerTools != null) tumblerTools.enabled = false;

            Vector3 move = Start - player.transform.position;
            player.transform.position = Start;
            Record(player.transform);
            var spawn = roots.FirstOrDefault(r => r.name == "Spawn");
            if (spawn != null) spawn.transform.SetPositionAndRotation(Start, Quaternion.identity);
            var camera = roots.FirstOrDefault(r => r != player.gameObject && r.GetComponentInChildren<PlayerCamera.PlayerCameraController>() != null);
            if (camera != null) { camera.transform.position += move; Record(camera.transform); }
            EditorSceneManager.MarkSceneDirty(scene);
            return null;
        }

        /// <summary>프리팹 인스턴스에서 바꾼 값이 씬에 저장되게 한다.</summary>
        static void Record(Object target)
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        static void Place(GameObject prefab, string name, Vector3 position, Quaternion rotation, Transform parent, Scene scene)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.SetParent(parent, true);
            Record(go);
            Record(go.transform);
        }

        /// <summary>원본 프리팹 복사본의 머리뼈에 찻잔을 붙인다. 충돌체는 넣지 않는다.</summary>
        static GameObject EnsureTeacup()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(TeacupPrefabPath);
            if (existing != null) return existing;
            var material = EnsureMaterial(TeacupArt, "TeacupHat", 0.35f);
            var model = ConfigureModel(TeacupModel, material, false);
            if (model == null) return null;
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.PrefabPath, TeacupPrefabPath)) { Debug.LogError("[DollVariantTestBuilder] could not copy " + BabyDollBuilder.PrefabPath); return null; }
            var root = PrefabUtility.LoadPrefabContents(TeacupPrefabPath);
            bool ok = false;
            try
            {
                var visual = root.transform.Find("Visual");
                var head = visual != null ? visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Head") : null;
                if (head == null) Debug.LogError("[DollVariantTestBuilder] 'Visual' or 'Head' not found in " + TeacupPrefabPath);
                else
                {
                    var holder = new GameObject("TeacupHat");
                    holder.transform.SetParent(root.transform, false);
                    var hat = (GameObject)PrefabUtility.InstantiatePrefab(model, holder.transform);
                    holder.transform.localPosition = HatPosition;
                    holder.transform.localScale = Vector3.one * HatScale;
                    holder.transform.SetParent(head, true);
                    foreach (var c in hat.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    SetLayer(holder.transform, root.layer);
                    PrefabUtility.SaveAsPrefabAsset(root, TeacupPrefabPath);
                    ok = true;
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return Finish(ok, TeacupPrefabPath);
        }

        /// <summary>원본 프리팹 복사본의 모델만 단발머리 인형으로 바꾼다. AI, 수치, Animator Controller는 원본과 같다.</summary>
        static GameObject EnsureGirl()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(GirlPrefabPath);
            if (existing != null) return existing;
            var material = EnsureMaterial(GirlArt, "GirlDoll", 0.2f);
            var model = ConfigureModel(GirlModel, material, true);
            if (model == null) return null;
            var avatar = AssetDatabase.LoadAllAssetsAtPath(GirlModel).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman) { Debug.LogError("[DollVariantTestBuilder] GirlDoll Humanoid avatar is not valid"); return null; }
            if (!AssetDatabase.CopyAsset(BabyDollBuilder.PrefabPath, GirlPrefabPath)) { Debug.LogError("[DollVariantTestBuilder] could not copy " + BabyDollBuilder.PrefabPath); return null; }
            var root = PrefabUtility.LoadPrefabContents(GirlPrefabPath);
            bool ok = false;
            try
            {
                var old = root.transform.Find("Visual");
                var controller = root.GetComponent<BabyDollController>();
                var driver = root.GetComponent<BabyDollAnimatorDriver>();
                if (old == null || controller == null || driver == null) Debug.LogError("[DollVariantTestBuilder] BabyDoll prefab layout is different from expected");
                else
                {
                    var runtime = old.GetComponent<Animator>().runtimeAnimatorController;
                    Object.DestroyImmediate(old.gameObject);
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                    visual.name = "Visual";
                    var animator = visual.GetComponent<Animator>();
                    if (animator == null) animator = visual.AddComponent<Animator>();
                    animator.runtimeAnimatorController = runtime;
                    animator.avatar = avatar;
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    driver.Configure(controller, animator);
                    SetLayer(visual.transform, root.layer);
                    PrefabUtility.SaveAsPrefabAsset(root, GirlPrefabPath);
                    ok = true;
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return Finish(ok, GirlPrefabPath);
        }

        /// <summary>실패하면 반쯤 만든 복사본을 지워, 다음에 처음부터 다시 만들게 한다.</summary>
        static GameObject Finish(bool ok, string path)
        {
            if (ok) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            AssetDatabase.DeleteAsset(path);
            return null;
        }

        static void SetLayer(Transform root, int layer)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        static GameObject ConfigureModel(string path, Material material, bool humanoid)
        {
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null || material == null) { Debug.LogError("[DollVariantTestBuilder] missing model or material for " + path); return null; }
            mi.importAnimation = false;
            mi.animationType = humanoid ? ModelImporterAnimationType.Human : ModelImporterAnimationType.None;
            if (humanoid) mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            foreach (var name in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToArray())
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
            mi.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        static Material EnsureMaterial(string folder, string name, float smoothness)
        {
            string path = folder + "/M_" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var color = ConfigureTexture(folder + "/T_" + name + "_BaseColor.png", TextureImporterType.Default, true);
            var normal = ConfigureTexture(folder + "/T_" + name + "_Normal.png", TextureImporterType.NormalMap, false);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (color == null || normal == null || shader == null) { Debug.LogError("[DollVariantTestBuilder] missing textures or URP Lit shader for " + name); return null; }
            var m = new Material(shader) { name = "M_" + name };
            m.SetTexture("_BaseMap", color);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Texture2D ConfigureTexture(string path, TextureImporterType type, bool srgb)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return null;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = 2048;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
