using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 14 비눗방울 오뚝이 에셋 Import 설정과 실측(재실행해도 같은 결과). 제공 모델 MOB_Tumbler.fbx(뼈대·애니메이션 없음)와 텍스처 4장을 다룬다.
    /// 원본 FBX는 바꾸지 않는다. 실측 결과·미리보기는 Logs에만 쓴다(저장소에 넣지 않는다).
    /// </summary>
    public static class BubbleTumblerImport
    {
        public const string Root = "Assets/_Game/Art/Characters/BubbleTumbler";
        public const string ModelPath = Root + "/Model/MOB_Tumbler.fbx";
        public const string MaterialPath = Root + "/Materials/M_Tumbler.mat";
        const string Tex = Root + "/Textures/MOB_Tumbler_";
        const int MaxTextureSize = 2048;

        [MenuItem("AlicesLastHope/Dev/Enemies/Configure Bubble Tumbler Import")]
        static void ConfigureMenu() => Debug.Log("[BubbleTumblerImport]\n" + Configure());

        public static void AnalyzeFromCommandLine()
        {
            var log = Configure() + Analyze();
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/BubbleTumblerAnalysis.txt", log);
            Debug.Log("[BubbleTumblerImport]\n" + log);
        }

        public static string Configure()
        {
            var log = new StringBuilder();
            Texture("BaseColor", TextureImporterType.Default, true);
            Texture("Normal", TextureImporterType.NormalMap, false);
            Texture("MetallicSmoothness", TextureImporterType.Default, false);
            Texture("Occlusion", TextureImporterType.Default, false);
            var mat = EnsureMaterial();
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            bool dirty = false;
            if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; dirty = true; }
            if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
            if (mi.importCameras || mi.importLights) { mi.importCameras = mi.importLights = false; dirty = true; }
            if (mi.addCollider) { mi.addCollider = false; dirty = true; }
            var map = mi.GetExternalObjectMap();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Material>())
            {
                var id = new AssetImporter.SourceAssetIdentifier(m);
                if (map.TryGetValue(id, out var cur) && cur == mat) continue;
                mi.AddRemap(id, mat);
                dirty = true;
            }
            if (dirty) mi.SaveAndReimport();
            log.AppendLine($"model reimported {dirty}, scale {mi.globalScale}, fileScale {mi.fileScale}, material {mat.name}");
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static void Texture(string name, TextureImporterType type, bool srgb)
        {
            string path = Tex + name + ".png";
            var ti = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == MaxTextureSize) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = MaxTextureSize;
            ti.SaveAndReimport();
        }

        static Material EnsureMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat != null) return mat;
            PlayerPrototypeBuilder.EnsureFolder(Root + "/Materials");
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_Tumbler" };
            Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + n + ".png");
            mat.SetTexture("_BaseMap", T("BaseColor"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", T("Normal"));
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", T("MetallicSmoothness"));
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetFloat("_Smoothness", 1f);
            mat.SetTexture("_OcclusionMap", T("Occlusion"));
            mat.EnableKeyword("_OCCLUSIONMAP");
            AssetDatabase.CreateAsset(mat, MaterialPath);
            return mat;
        }

        static string Analyze()
        {
            var log = new StringBuilder();
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            try
            {
                foreach (var t in go.GetComponentsInChildren<Transform>()) log.AppendLine($"node {t.name} pos {t.localPosition} rot {t.localEulerAngles} scale {t.localScale}");
                var rs = go.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds;
                foreach (var r in rs)
                {
                    b.Encapsulate(r.bounds);
                    var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
                    log.AppendLine($"{r.GetType().Name} {r.name} verts {mesh.vertexCount} tris {mesh.triangles.Length / 3} submeshes {mesh.subMeshCount} materials {r.sharedMaterials.Length}");
                    log.AppendLine("silhouette radius by height:");
                    var v = mesh.vertices.Select(p => r.transform.TransformPoint(p)).ToArray();
                    for (int i = 0; i < 16; i++)
                    {
                        float y0 = r.bounds.min.y + r.bounds.size.y * i / 16f, y1 = y0 + r.bounds.size.y / 16f;
                        var ring = v.Where(p => p.y >= y0 && p.y <= y1).ToArray();
                        if (ring.Length > 0) log.AppendLine($"  y {y0:F2}: x {ring.Min(p => p.x):F2}..{ring.Max(p => p.x):F2} z {ring.Min(p => p.z):F2}..{ring.Max(p => p.z):F2}");
                    }
                }
                log.AppendLine($"bounds min {b.min:F3} max {b.max:F3} size {b.size:F3}; clips {AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().Count()}");
                var light = new GameObject("L").AddComponent<Light>();
                light.type = LightType.Directional;
                var cam = new GameObject("C").AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = b.size.y * 0.6f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.gray;
                const int S = 512;
                var rt = new RenderTexture(S, S, 24);
                var sheet = new Texture2D(S * 4, S, TextureFormat.RGB24, false);
                for (int i = 0; i < 4; i++) // 카메라가 보는 면: +Z, +X, −Z, −X
                {
                    Vector3 dir = Quaternion.Euler(0f, 90f * i, 0f) * Vector3.forward;
                    cam.transform.position = b.center + dir * 5f;
                    cam.transform.LookAt(b.center);
                    light.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.5f);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, S, S), S * i, 0);
                }
                RenderTexture.active = null;
                Directory.CreateDirectory("Logs");
                File.WriteAllBytes("Logs/BubbleTumblerViews.png", sheet.EncodeToPNG());
                Object.DestroyImmediate(cam.gameObject);
                Object.DestroyImmediate(light.gameObject);
            }
            finally { Object.DestroyImmediate(go); }
            return log.ToString();
        }
    }
}
