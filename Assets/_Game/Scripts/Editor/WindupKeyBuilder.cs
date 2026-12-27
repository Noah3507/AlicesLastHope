using System.Linq;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 돌진 시험 인형(<see cref="WindupChargeTestBuilder.PrefabPath"/>)의 임시 태엽을 3D 태엽으로 바꾼다.
    /// 시험용 프리팹 복사본만 고친다. 원본 BabyDoll 프리팹은 바꾸지 않는다.
    /// </summary>
    public static class WindupKeyBuilder
    {
        const string Art = "Assets/_Game/Art/Characters/WindupKey";
        const string ModelPath = Art + "/PRP_WindupKey.fbx", MaterialPath = Art + "/M_WindupKey.mat";
        const string ModelName = "Model";

        // ---- 배치 값 [초안]. 바꾼 뒤 메뉴를 다시 누르고 "Reset"을 고르면 적용된다.
        /// <summary>태엽 뿌리 위치. 인형 발밑이 원점, 정면이 +Z다.</summary>
        static readonly Vector3 KeyPosition = new Vector3(0f, 0.5f, -0.071f);
        /// <summary>태엽 각도. 로컬 +Z(회전축)가 등에서 뒤쪽 위로 나온다.</summary>
        static readonly Vector3 KeyEuler = new Vector3(-40f, 180f, 0f);
        /// <summary>모델 배율. 0.8이면 길이 약 0.79m.</summary>
        const float KeyScale = 0.8f;
        /// <summary>배율 1에서 모델 가운데부터 뿌리까지의 길이 m. 뿌리가 등에 닿게 민다.</summary>
        const float ModelHalfLength = 0.494f;
        const float Smoothness = 0.25f;

        [MenuItem("AlicesLastHope/Dev/Enemies/Attach Windup Key To Charge Test Doll")]
        static void Menu()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[WindupKeyBuilder] Stop Play Mode first."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindupChargeTestBuilder.PrefabPath);
            // 프리팹이 아직 없으면 시험 씬 메뉴가 3D 태엽을 붙여서 새로 만든다.
            if (prefab != null)
            {
                bool attached = prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name == WindupChargeMover.KeyName && t.Find(ModelName) != null);
                bool replace = !attached || EditorUtility.DisplayDialog("Windup Key", "The 3D key is already attached. Reset it to the default position, angle and size?", "Reset", "Keep");
                if (replace && !UpdatePrefab()) return;
            }
            string result = WindupChargeTestBuilder.Build();
            if (result.StartsWith("Stopped")) Debug.LogError("[WindupKeyBuilder] " + result);
            else Debug.Log("[WindupKeyBuilder] 3D key is ready. " + result);
        }

        static bool UpdatePrefab()
        {
            var root = PrefabUtility.LoadPrefabContents(WindupChargeTestBuilder.PrefabPath);
            try
            {
                var spine = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spine2");
                if (spine == null) { Debug.LogError("[WindupKeyBuilder] 'Spine2' not found in " + WindupChargeTestBuilder.PrefabPath); return false; }
                if (!TryAttach(root.transform, spine)) { Debug.LogError("[WindupKeyBuilder] the prefab was not changed (see the messages above)."); return false; }
                PrefabUtility.SaveAsPrefabAsset(root, WindupChargeTestBuilder.PrefabPath, out bool saved);
                if (!saved) Debug.LogError("[WindupKeyBuilder] could not save " + WindupChargeTestBuilder.PrefabPath);
                return saved;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>기본 자세인 인형에 3D 태엽을 붙이고 이전 태엽을 지운다. 태엽 파일이 없으면 아무것도 바꾸지 않고 false.</summary>
        internal static bool TryAttach(Transform root, Transform spine)
        {
            var model = ConfigureModel();
            var material = model != null ? EnsureMaterial() : null;
            if (material == null) return false;
            foreach (var old in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == WindupChargeMover.KeyName).ToArray())
                Object.DestroyImmediate(old.gameObject);

            var key = new GameObject(WindupChargeMover.KeyName).transform;
            key.SetParent(root, false);
            key.localPosition = KeyPosition;
            key.localRotation = Quaternion.Euler(KeyEuler);
            var holder = new GameObject(ModelName).transform;
            holder.SetParent(key, false);
            holder.localPosition = new Vector3(0f, 0f, ModelHalfLength * KeyScale);
            holder.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.forward); // 모델의 위쪽을 회전축(+Z)에 맞춘다
            holder.localScale = Vector3.one * KeyScale;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, holder); // FBX 자체의 기본 회전은 그대로 둔다
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
            foreach (var t in key.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.gameObject.layer;
            key.SetParent(spine, true);
            return true;
        }

        static GameObject ConfigureModel()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) { Debug.LogWarning("[WindupKeyBuilder] missing " + ModelPath); return null; }
            if (importer.importAnimation || importer.animationType != ModelImporterAnimationType.None)
            {
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        }

        static Material EnsureMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing != null) return existing;
            var color = ConfigureTexture(Art + "/T_WindupKey_BaseColor.png", TextureImporterType.Default, true);
            var normal = ConfigureTexture(Art + "/T_WindupKey_Normal.png", TextureImporterType.NormalMap, false);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (color == null || normal == null || shader == null) { Debug.LogError("[WindupKeyBuilder] missing textures or the URP Lit shader."); return null; }
            var material = new Material(shader) { name = "M_WindupKey" };
            material.SetTexture("_BaseMap", color);
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", Smoothness);
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        static Texture2D ConfigureTexture(string path, TextureImporterType type, bool srgb)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;
            importer.textureType = type;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.sRGBTexture = srgb;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
