using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 10 아기 인형 에셋 Import 설정과 실측(재실행해도 같은 결과). 모델 MOB_Baby.fbx와 애니메이션 7개(MOB_Baby_*.fbx)를 다룬다.
    /// 분석 결과는 Logs/BabyDollAnalysis.txt에 쓴다(저장소에 넣지 않는다).
    /// </summary>
    public static class BabyDollImport
    {
        public const string Root = "Assets/_Game/Art/Characters/BabyDoll";
        public const string ModelPath = Root + "/Model/MOB_Baby.fbx";
        public const string AnimationFolder = Root + "/Animations";
        public const string TextureFolder = Root + "/Textures";
        public const string MaterialFolder = Root + "/Materials";
        public static readonly string[] ClipNames = { "Idle", "Chase", "Windup", "Swing", "Recover", "Hit", "Death" };
        public static string AnimationPath(string clip) => $"{AnimationFolder}/MOB_Baby_{clip}.fbx";

        public const string MaterialPath = MaterialFolder + "/M_Baby.mat";
        public const string BaseColorPath = TextureFolder + "/T_Baby_BaseColor.png";
        public const string NormalPath = TextureFolder + "/T_Baby_Normal.png";
        /// <summary>FBX 내장 ORM(R 차폐, G 거칠기, B 금속)에서 만든 URP Lit 마스크: R 금속, G 차폐, A 매끈함(1 − 거칠기).</summary>
        public const string MaskPath = TextureFolder + "/T_Baby_MetallicOcclusionSmoothness.png";
        const string ExtractFolder = Root + "/_Extracted";
        const int MaxTextureSize = 2048;
        static readonly HashSet<string> LoopClips = new HashSet<string> { "Idle", "Chase" };

        public static string ClipAssetName(string clip) => "MOB_Baby_" + clip;

        public static AnimationClip LoadClip(string clip) =>
            AssetDatabase.LoadAllAssetsAtPath(AnimationPath(clip)).OfType<AnimationClip>().FirstOrDefault(c => c.name == ClipAssetName(clip));

        public static Avatar LoadAvatar() => AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();

        [MenuItem("AlicesLastHope/Dev/Enemies/Configure Baby Doll Import")]
        static void ConfigureMenu() => Debug.Log("[BabyDollImport]\n" + Configure());

        public static void ConfigureFromCommandLine()
        {
            string log = Configure();
            Debug.Log("[BabyDollImport]\n" + log);
        }

        /// <summary>텍스처 추출·재질·Humanoid 리그·클립 설정. 이미 맞으면 바꾸지 않는다(재실행 안전).</summary>
        public static string Configure()
        {
            var log = new StringBuilder();
            EnsureTextures(log);
            var mat = EnsureMaterial(log);
            ConfigureModel(mat, log);
            var avatar = LoadAvatar();
            log.AppendLine($"model avatar {avatar?.name} valid {avatar?.isValid} human {avatar?.isHuman}");
            foreach (var clip in ClipNames) ConfigureClip(clip, log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static void EnsureTextures(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(TextureFolder)) AssetDatabase.CreateFolder(Root, "Textures");
            bool need = !File.Exists(BaseColorPath) || !File.Exists(NormalPath) || !File.Exists(MaskPath);
            if (need)
            {
                // FBX 내장 텍스처를 임시 폴더로 꺼내 최종 이름으로 옮기고, ORM은 URP 마스크로 바꾼 뒤 임시 폴더를 지운다.
                if (AssetDatabase.IsValidFolder(ExtractFolder)) AssetDatabase.DeleteAsset(ExtractFolder);
                AssetDatabase.CreateFolder(Root, "_Extracted");
                var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
                bool ok = mi.ExtractTextures(ExtractFolder);
                AssetDatabase.Refresh();
                var files = Directory.GetFiles(ExtractFolder).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToArray();
                log.AppendLine($"extract embedded textures: {ok} -> {string.Join(", ", files.Select(Path.GetFileName))}");
                string Find(string key) => files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant().Contains(key));
                string baseSrc = Find("base"), normalSrc = Find("normal"), ormSrc = Find("orm");
                if (baseSrc == null || normalSrc == null || ormSrc == null) throw new System.InvalidOperationException("embedded textures not found: " + string.Join(", ", files));
                File.Copy(baseSrc, BaseColorPath, true);
                File.Copy(normalSrc, NormalPath, true);
                WriteMask(ormSrc, MaskPath, log);
                // 모델이 임시 텍스처를 가리키지 않게 재질 연결을 먼저 바꾼 뒤 지운다(재질은 아래에서 M_Baby로 교체).
                AssetDatabase.DeleteAsset(ExtractFolder);
                AssetDatabase.Refresh();
            }
            ConfigureTexture(BaseColorPath, TextureImporterType.Default, true, log);
            ConfigureTexture(NormalPath, TextureImporterType.NormalMap, false, log);
            ConfigureTexture(MaskPath, TextureImporterType.Default, false, log);
        }

        static void WriteMask(string ormPath, string outPath, StringBuilder log)
        {
            var orm = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            orm.LoadImage(File.ReadAllBytes(ormPath));
            var src = orm.GetPixels32();
            var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var c = src[i];
                dst[i] = new Color32(c.b, c.r, 0, (byte)(255 - c.g));
            }
            var mask = new Texture2D(orm.width, orm.height, TextureFormat.RGBA32, false, true);
            mask.SetPixels32(dst);
            mask.Apply();
            File.WriteAllBytes(outPath, mask.EncodeToPNG());
            log.AppendLine($"mask {Path.GetFileName(outPath)} {orm.width}x{orm.height} from ORM (R metal<-B, G occl<-R, A smooth<-1-G)");
            Object.DestroyImmediate(orm);
            Object.DestroyImmediate(mask);
            AssetDatabase.ImportAsset(outPath);
        }

        static void ConfigureTexture(string path, TextureImporterType type, bool srgb, StringBuilder log)
        {
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) { log.AppendLine("WARNING missing texture " + path); return; }
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.maxTextureSize == MaxTextureSize && !ti.alphaIsTransparency) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = MaxTextureSize;
            ti.alphaIsTransparency = false;
            ti.SaveAndReimport();
            log.AppendLine($"texture {Path.GetFileName(path)}: {type} sRGB {srgb} max {MaxTextureSize}");
        }

        static Material EnsureMaterial(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Root, "Materials");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool created = mat == null;
            if (created) { mat = new Material(shader) { name = "M_Baby" }; AssetDatabase.CreateAsset(mat, MaterialPath); }
            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseColorPath);
            var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            var maskTex = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath);
            bool changed = created || mat.shader != shader || mat.GetTexture("_BaseMap") != baseTex || mat.GetTexture("_BumpMap") != normalTex
                           || mat.GetTexture("_MetallicGlossMap") != maskTex || mat.GetTexture("_OcclusionMap") != maskTex;
            if (changed)
            {
                mat.shader = shader;
                mat.SetTexture("_BaseMap", baseTex);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_MetallicGlossMap", maskTex);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_SmoothnessTextureChannel", 0f); // 금속 맵 알파
                mat.SetFloat("_Smoothness", 1f);               // 맵 알파 × 1
                mat.SetTexture("_OcclusionMap", maskTex);       // G 채널
                mat.SetFloat("_OcclusionStrength", 1f);
                mat.EnableKeyword("_OCCLUSIONMAP");
                EditorUtility.SetDirty(mat);
                log.AppendLine($"material M_Baby: base {baseTex?.name}, normal {normalTex?.name}, mask {maskTex?.name}");
            }
            return mat;
        }

        static void ConfigureModel(Material mat, StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; changed = true; }
            if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; changed = true; }
            if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Material>().Select(x => x.name)
                         .Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct().ToArray())
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), m);
                if (mi.GetExternalObjectMap().TryGetValue(id, out var cur) && cur == mat) continue;
                mi.AddRemap(id, mat);
                changed = true;
            }
            if (changed) { mi.SaveAndReimport(); log.AppendLine("model: Humanoid, avatar from this model, materials -> M_Baby"); }
        }

        /// <summary>
        /// 애니메이션 FBX(Mixamo 뼈대)는 각자 Humanoid 아바타를 만들어 모델 아바타로 리타깃한다.
        /// 위치(XZ·Y)는 원본 그대로 자세에 굽고(Original), 회전도 굽는다. Hit만 몸 방향(원본 약 58°)을 굽지 않아 정면을 유지한다.
        /// </summary>
        static void ConfigureClip(string clip, StringBuilder log)
        {
            string path = AnimationPath(clip);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; changed = true; }
            if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; changed = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (!mi.importAnimation) { mi.importAnimation = true; changed = true; }
            var clips = mi.clipAnimations;
            var c = clips.Length > 0 ? clips[0] : mi.defaultClipAnimations[0];
            bool loop = LoopClips.Contains(clip);
            bool bakeRot = clip != "Hit";
            bool want = clips.Length == 1 && c.name == ClipAssetName(clip) && c.loopTime == loop && !c.loopPose
                        && c.lockRootRotation == bakeRot && c.keepOriginalOrientation == bakeRot
                        && c.lockRootHeightY && c.keepOriginalPositionY && c.lockRootPositionXZ && c.keepOriginalPositionXZ;
            if (!want)
            {
                c.name = ClipAssetName(clip);
                c.loopTime = loop;
                c.loopPose = false;
                c.lockRootRotation = bakeRot; c.keepOriginalOrientation = bakeRot;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                mi.clipAnimations = new[] { c };
                changed = true;
            }
            if (changed) { mi.SaveAndReimport(); log.AppendLine($"clip {clip}: Humanoid, loop {loop}, bake rot {bakeRot}, Y/XZ original"); }
            var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            var ac = LoadClip(clip);
            log.AppendLine($"  {clip}: avatar valid {av?.isValid} human {av?.isHuman}, clip {ac?.name} len {ac?.length:F3}s human {ac?.humanMotion}");
        }

        public static void AnalyzeFromCommandLine()
        {
            var log = new StringBuilder();
            try { Analyze(log); }
            catch (System.Exception e) { log.AppendLine("EXCEPTION " + e); }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/BabyDollAnalysis.txt", log.ToString());
            Debug.Log("[BabyDollImport] analysis written (" + log.Length + " chars)");
        }

        public static void Analyze(StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            log.AppendLine($"model importer: type {mi.animationType} avatarSetup {mi.avatarSetup} scale {mi.globalScale} useFileScale {mi.useFileScale} fileScale {mi.fileScale} materialImport {mi.materialImportMode} location {mi.materialLocation}");
            var all = AssetDatabase.LoadAllAssetsAtPath(ModelPath);
            foreach (var a in all) if (a is Texture2D t) log.AppendLine($"  embedded texture {t.name} {t.width}x{t.height} {t.format}");
            foreach (var a in all) if (a is Material m)
            {
                log.AppendLine($"  material {m.name} shader {m.shader.name}");
                foreach (var p in new[] { "_MainTex", "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
                    if (m.HasProperty(p) && m.GetTexture(p) != null) log.AppendLine($"    {p} = {m.GetTexture(p).name}");
            }
            foreach (var a in all) if (a is Avatar av) log.AppendLine($"  avatar {av.name} valid {av.isValid} human {av.isHuman}");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var inst = Object.Instantiate(prefab);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                log.AppendLine("hierarchy:");
                Dump(inst.transform, 0, log);
                Bounds b = default; bool any = false;
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                {
                    log.AppendLine($"  renderer {r.name} {r.GetType().Name} bounds {r.bounds.min:F3}..{r.bounds.max:F3} mats {string.Join(",", r.sharedMaterials.Select(x => x != null ? x.name : "null"))}");
                    if (r is SkinnedMeshRenderer s) log.AppendLine($"    mesh {s.sharedMesh?.name} verts {s.sharedMesh?.vertexCount} bones {s.bones.Length} rootBone {s.rootBone?.name}");
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                log.AppendLine($"model bounds {b.min:F3}..{b.max:F3} size {b.size:F3}");

                var paths = new HashSet<string>();
                CollectPaths(inst.transform, "", paths);
                foreach (var clip in ClipNames)
                {
                    string path = AnimationPath(clip);
                    var ai = (ModelImporter)AssetImporter.GetAtPath(path);
                    var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                    log.AppendLine($"=== {clip}: importer type {ai.animationType} avatar {ai.avatarSetup} scale {ai.globalScale} fileScale {ai.fileScale} clips {clips.Length} default takes {string.Join(",", ai.defaultClipAnimations.Select(c => $"{c.name}[{c.firstFrame}-{c.lastFrame}]"))}");
                    foreach (var c in clips)
                    {
                        var binds = AnimationUtility.GetCurveBindings(c);
                        int matched = binds.Count(x => paths.Contains(x.path));
                        log.AppendLine($"  clip '{c.name}' len {c.length:F3}s fps {c.frameRate} frames {c.length * c.frameRate:F1} curves {binds.Length} pathMatch {matched}/{binds.Length} legacy {c.legacy} human {c.humanMotion}");
                        var unmatched = binds.Where(x => !paths.Contains(x.path)).Select(x => x.path).Distinct().Take(5).ToArray();
                        if (unmatched.Length > 0) log.AppendLine("    unmatched paths: " + string.Join(" | ", unmatched));
                        var own = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                        own.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        try { Sample(own, c, log); } finally { Object.DestroyImmediate(own); }
                    }
                }
            }
            finally { Object.DestroyImmediate(inst); }
        }

        static Transform FindBone(Transform root, params string[] keys)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
            {
                string n = t.name.ToLowerInvariant();
                if (keys.All(k => n.Contains(k))) return t;
            }
            return null;
        }

        static void Sample(GameObject inst, AnimationClip c, StringBuilder log)
        {
            var hips = FindBone(inst.transform, "hips") ?? FindBone(inst.transform, "pelvis");
            var lh = FindBone(inst.transform, "left", "hand") ?? FindBone(inst.transform, "l", "hand");
            var rh = FindBone(inst.transform, "right", "hand") ?? FindBone(inst.transform, "r", "hand");
            var head = FindBone(inst.transform, "head");
            var lf = FindBone(inst.transform, "left", "foot") ?? FindBone(inst.transform, "left", "toe");
            var rf = FindBone(inst.transform, "right", "foot") ?? FindBone(inst.transform, "right", "toe");
            log.AppendLine($"    bones hips {hips?.name} lh {lh?.name} rh {rh?.name} head {head?.name} lf {lf?.name} rf {rf?.name}");
            int steps = Mathf.Max(2, Mathf.CeilToInt(c.length * 30f));
            for (int i = 0; i <= steps; i++)
            {
                float t = c.length * i / steps;
                c.SampleAnimation(inst, t);
                string P(Transform x) => x == null ? "-" : $"({x.position.x:F2},{x.position.y:F2},{x.position.z:F2})";
                float yaw = hips != null ? hips.eulerAngles.y : 0f;
                log.AppendLine($"    t {t:F3} hips {P(hips)} yaw {yaw:F0} head {P(head)} lh {P(lh)} rh {P(rh)} lf {P(lf)} rf {P(rf)}");
            }
        }

        static void CollectPaths(Transform t, string prefix, HashSet<string> paths)
        {
            foreach (Transform child in t)
            {
                string p = prefix.Length == 0 ? child.name : prefix + "/" + child.name;
                paths.Add(p);
                CollectPaths(child, p, paths);
            }
        }

        static void Dump(Transform t, int depth, StringBuilder log)
        {
            log.AppendLine($"{new string(' ', depth * 2)}{t.name} pos {t.localPosition:F3} rot {t.localEulerAngles:F0} scale {t.localScale:F3}");
            if (depth > 12) return;
            foreach (Transform c in t) Dump(c, depth + 1, log);
        }
    }
}
