using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 정식 앨리스 모델·애니메이션·텍스처 가져오기 설정(Step 8). 원본 FBX·PNG는 바꾸지 않고 임포터 설정·재질 에셋만 만든다.
    /// 메뉴 또는 <c>-executeMethod AlicesLastHope.Editor.AliceCharacterImport.ConfigureFromCommandLine</c>.
    /// </summary>
    public static class AliceCharacterImport
    {
        public const string Root = "Assets/_Game/Art/Characters/Alice";
        public const string ModelPath = Root + "/Model/Alice_Character.fbx";
        public const string AnimationFolder = Root + "/Animations";
        public const string TextureFolder = Root + "/Textures";
        public const string MaterialFolder = Root + "/Materials";

        public const string CutsceneFolder = AnimationFolder + "/Cutscene";
        public const string HairFolder = Root + "/Hair";

        public static string AnimationPath(string clip) => $"{(clip.StartsWith("ALC_CS_") ? CutsceneFolder : AnimationFolder)}/Alice@{clip}.fbx";

        /// <summary>기본 이동 7종(Step 8에서 Animator에 연결).</summary>
        public static readonly string[] LocomotionClips = { "ALC_Idle", "ALC_Walk_F", "ALC_Run_F", "ALC_Jump", "ALC_Jump_Run", "ALC_Fall", "ALC_Land" };
        /// <summary>전투·기타 14종(Step 8은 가져오기·검증만, Step 9에서 연결).</summary>
        public static readonly string[] CombatClips =
        {
            "ALC_Attack_01", "ALC_Attack_02", "ALC_Attack_03",
            "ALC_Dodge_F", "ALC_Dodge_B", "ALC_Dodge_L", "ALC_Dodge_R", "ALC_Dodge_FL", "ALC_Dodge_FR", "ALC_Dodge_BL", "ALC_Dodge_BR",
            "ALC_Hit_F", "ALC_Death", "ALC_Item_Heal",
        };
        /// <summary>가져오기만 하고 게임에 연결하지 않은 클립(Step 17): 패링 2종, 락온 걷기 3종. 기능을 만들 때 연결한다.</summary>
        public static readonly string[] ReservedClips = { "ALC_Parry_Start", "ALC_Parry_Success", "ALC_LockOn_Walk_B", "ALC_LockOn_Walk_L", "ALC_LockOn_Walk_R" };
        /// <summary>가져오기만 한 컷씬 클립 16종(Step 17). 반복 여부는 명세에 없어 끈 채로 두고 컷씬 통합 때 정한다.</summary>
        public static readonly string[] CutsceneClips =
        {
            "ALC_CS_CupHop", "ALC_CS_CupRow", "ALC_CS_CushionFall", "ALC_CS_CushionLand", "ALC_CS_CushionLie", "ALC_CS_Drink", "ALC_CS_HoleLook", "ALC_CS_HolePeek",
            "ALC_CS_HoleSlip", "ALC_CS_Lie", "ALC_CS_LieLookRight", "ALC_CS_LookAround", "ALC_CS_RubEyes", "ALC_CS_SitIdle", "ALC_CS_SitReach", "ALC_CS_SitUp",
        };
        /// <summary>머리카락 길이 단계 수(Step 17, 가져오기만). 1단계는 모델에 붙어 있는 머리와 같은 모양이다.</summary>
        public const int HairStageCount = 10;
        public static string HairPath(int stage) => $"{HairFolder}/Alice_Hair_{stage:00}.fbx";
        static readonly HashSet<string> LoopClips = new HashSet<string>
        {
            "ALC_Idle", "ALC_Walk_F", "ALC_Run_F", "ALC_Fall", "ALC_LockOn_Walk_B", "ALC_LockOn_Walk_L", "ALC_LockOn_Walk_R",
        };

        /// <summary>모델 안의 무기(티스푼) 렌더러 이름. 신장 계산에서 빼고 표시는 PlayerWeaponVisual이 정한다.</summary>
        public const string WeaponRendererName = "Teaspoon";
        /// <summary>Generic 루트 모션 노드. 모델 FBX는 최상위 노드가 여럿이라 `Alice` 아래에 hips가 있다.</summary>
        public const string RootNodePath = "Alice/hips";

        /// <summary>게임에서 쓰거나 파생 클립의 원본이 되는 21종.</summary>
        public static IEnumerable<string> AllClips => LocomotionClips.Concat(CombatClips);
        /// <summary>가져온 전체 42종(사용 21 + 보관 5 + 컷씬 16).</summary>
        public static IEnumerable<string> ImportedClips => AllClips.Concat(ReservedClips).Concat(CutsceneClips);

        public static AnimationClip LoadClip(string clip)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AnimationPath(clip)))
                if (o is AnimationClip c && c.name == clip) return c;
            return null;
        }

        public static Avatar LoadAvatar() => AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();

        [MenuItem("AlicesLastHope/Dev/Alice Character/Configure Import (Model, Clips, Materials)")]
        static void ConfigureMenu() => Debug.Log("[AliceCharacterImport]\n" + Configure());

        public static void ConfigureFromCommandLine()
        {
            var log = Configure();
            var analysis = new StringBuilder(log);
            Analyze(analysis);
            WriteReport(analysis.ToString());
            Debug.Log("[AliceCharacterImport]\n" + log);
        }

        /// <summary>
        /// 텍스처·재질·모델·애니메이션 임포트 설정을 맞춘다. 이미 맞으면 다시 가져오지 않는다(반복 실행해도 변경 없음).
        /// </summary>
        public static string Configure()
        {
            var log = new StringBuilder();
            ConfigureTextures(log);
            var materials = EnsureMaterials(log);
            ConfigureModel(materials, log);
            var avatar = LoadAvatar();
            if (avatar == null || !avatar.isValid) { log.AppendLine("Model avatar missing or invalid"); return log.ToString(); }
            foreach (var clip in ImportedClips) ConfigureClip(clip, avatar, log);
            for (int stage = 1; stage <= HairStageCount; stage++) ConfigureHair(stage, avatar, log);
            BuildInPlaceJumpClips(log);
            BuildInPlaceCombatClips(log);
            BuildStrideClip("ALC_Walk_F", WalkStrideScale, 0, StrideWalkPath, log);
            BuildStrideClip("ALC_Walk_F", GracefulWalkScale, GracefulSmoothFrames, GracefulWalkPath, log);
            BuildStrideClip("ALC_Run_F", RunStrideScale, RunSmoothFrames, StrideRunPath, log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static void ConfigureTextures(StringBuilder log)
        {
            foreach (var path in Directory.GetFiles(TextureFolder, "*.png").Select(p => p.Replace('\\', '/')))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool normal = Path.GetFileNameWithoutExtension(path).EndsWith("_Normal");
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType == type && ti.sRGBTexture == !normal) continue;
                ti.textureType = type;
                ti.sRGBTexture = !normal;
                ti.SaveAndReimport();
                log.AppendLine($"Texture {Path.GetFileName(path)}: {type}");
            }
        }

        static readonly Dictionary<string, (float metallic, float smoothness)> Surface = new Dictionary<string, (float, float)>
        {
            { "Teaspoon", (0.9f, 0.65f) }, { "Necklace", (0.5f, 0.5f) }, { "Hair", (0f, 0.3f) }, { "Face", (0f, 0.3f) },
        };

        /// <summary>Blender가 이름이 겹칠 때 붙이는 번호(`M_Neck.001`)를 뺀 재질 이름. 다시 내보낸 FBX도 기존 재질 에셋에 연결된다.</summary>
        public static string MaterialName(string fbxName) => System.Text.RegularExpressions.Regex.Replace(fbxName, @"\.\d{3}$", "");

        /// <summary>FBX 재질 이름(M_X)마다 URP Lit 재질을 만든다. 텍스처 T_X_BaseColor / T_X_Normal. 불투명(근접 반투명은 CameraProximityFade가 복사본으로 처리).</summary>
        static Dictionary<string, Material> EnsureMaterials(StringBuilder log)
        {
            var result = new Dictionary<string, Material>();
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder(Root, "Materials");
            var names = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Material>().Select(m => m.name)
                .Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var fbxName in names)
            {
                string name = MaterialName(fbxName);
                string key = name.StartsWith("M_") ? name.Substring(2) : name;
                string path = $"{MaterialFolder}/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool created = mat == null;
                if (created) { mat = new Material(shader) { name = name }; AssetDatabase.CreateAsset(mat, path); }
                var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/T_{key}_BaseColor.png");
                var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/T_{key}_Normal.png");
                if (baseTex == null) log.AppendLine($"WARNING base color texture missing for {name}");
                var (metallic, smoothness) = Surface.TryGetValue(key, out var s) ? s : (0f, 0.2f);
                bool changed = created || mat.shader != shader || mat.GetTexture("_BaseMap") != baseTex || mat.GetTexture("_BumpMap") != normalTex
                               || !Mathf.Approximately(mat.GetFloat("_Metallic"), metallic) || !Mathf.Approximately(mat.GetFloat("_Smoothness"), smoothness);
                if (changed)
                {
                    mat.shader = shader;
                    mat.SetTexture("_BaseMap", baseTex);
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetTexture("_BumpMap", normalTex);
                    if (normalTex != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
                    mat.SetFloat("_Metallic", metallic);
                    mat.SetFloat("_Smoothness", smoothness);
                    EditorUtility.SetDirty(mat);
                    log.AppendLine($"Material {name}: base {baseTex?.name}, normal {normalTex?.name ?? "-"}, metallic {metallic}, smoothness {smoothness}");
                }
                result[fbxName] = mat;
            }
            return result;
        }

        static void ConfigureModel(Dictionary<string, Material> materials, StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            bool changed = false;
            void Set<T>(T current, T value, System.Action<T> apply, string what)
            {
                if (EqualityComparer<T>.Default.Equals(current, value)) return;
                apply(value); changed = true; log.AppendLine($"Model {what}: {current} -> {value}");
            }
            Set(mi.animationType, ModelImporterAnimationType.Generic, v => mi.animationType = v, "rig");
            Set(mi.avatarSetup, ModelImporterAvatarSetup.CreateFromThisModel, v => mi.avatarSetup = v, "avatar");
            Set(mi.motionNodeName, RootNodePath, v => mi.motionNodeName = v, "root node");
            Set(mi.importAnimation, false, v => mi.importAnimation = v, "import animation");
            var map = mi.GetExternalObjectMap();
            foreach (var kv in materials)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                if (map.TryGetValue(id, out var existing) && existing == kv.Value) continue;
                mi.AddRemap(id, kv.Value);
                changed = true;
                log.AppendLine($"Model material remap {kv.Key}");
            }
            if (changed) mi.SaveAndReimport();
            else log.AppendLine("Model import already configured");
        }

        /// <summary>머리카락 단계 FBX: 모델 아바타를 같이 쓰고 재질은 기존 M_Hair 하나에 연결한다. 게임에는 아직 연결하지 않는다.</summary>
        static void ConfigureHair(int stage, Avatar avatar, StringBuilder log)
        {
            string path = HairPath(stage);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            if (mi == null) { log.AppendLine("Missing hair " + path); return; }
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Generic) { mi.animationType = ModelImporterAnimationType.Generic; changed = true; }
            if (!mi.preserveHierarchy) { mi.preserveHierarchy = true; changed = true; }
            if (mi.avatarSetup != ModelImporterAvatarSetup.CopyFromOther) { mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; changed = true; }
            if (mi.sourceAvatar != avatar) { mi.sourceAvatar = avatar; changed = true; }
            if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
            var map = mi.GetExternalObjectMap();
            foreach (var fbxName in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).ToArray())
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{MaterialName(fbxName)}.mat");
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), fbxName);
                if (mat == null) { log.AppendLine($"WARNING hair {stage}: no project material for {fbxName}"); continue; }
                if (map.TryGetValue(id, out var existing) && existing == mat) continue;
                mi.AddRemap(id, mat);
                changed = true;
            }
            if (changed) { mi.SaveAndReimport(); log.AppendLine($"Hair stage {stage}: configured"); }
        }

        static void ConfigureClip(string clipName, Avatar avatar, StringBuilder log)
        {
            string path = AnimationPath(clipName);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            if (mi == null) { log.AppendLine("Missing animation " + path); return; }
            bool changed = false;
            if (mi.animationType != ModelImporterAnimationType.Generic) { mi.animationType = ModelImporterAnimationType.Generic; changed = true; }
            // 애니메이션 FBX는 최상위 노드(Alice)가 하나라 기본 설정이면 이 노드가 루트로 접혀 경로가 hips/...가 된다. 모델(Alice/hips/...)과 맞춘다.
            if (!mi.preserveHierarchy) { mi.preserveHierarchy = true; changed = true; }
            if (mi.avatarSetup != ModelImporterAvatarSetup.CopyFromOther) { mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; changed = true; }
            if (mi.sourceAvatar != avatar) { mi.sourceAvatar = avatar; changed = true; }
            if (mi.motionNodeName != RootNodePath) { mi.motionNodeName = RootNodePath; changed = true; }
            if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }

            var clips = mi.clipAnimations;
            if (clips == null || clips.Length == 0) clips = mi.defaultClipAnimations;
            if (clips.Length != 1) { log.AppendLine($"{clipName}: expected 1 take, found {clips.Length}"); return; }
            var c = clips[0];
            bool attack = clipName.StartsWith("ALC_Attack"), dodge = clipName.StartsWith("ALC_Dodge"), jump = clipName == "ALC_Jump" || clipName == "ALC_Jump_Run";
            // 적용 명세 7장 Bake Into Pose. 점프 2종도 명세대로 Y를 굽는다: Generic 리그에서는 Y를 굽지 않아도(루트 노드 hips, applyRootMotion 끔)
            // hips 상승이 자세에 그대로 남는 것을 측정으로 확인했다(요청서 11.3 초기안 불채택). 상승 제거는 파생 클립이 맡는다(BuildInPlaceJumpClips, 11.4).
            bool bakeRot = !dodge, bakeY = true, bakeXZ = !(attack || dodge);
            _ = jump;
            bool want = c.name == clipName && c.loopTime == LoopClips.Contains(clipName) && !c.loopPose
                        && c.lockRootRotation == bakeRot && c.keepOriginalOrientation
                        && c.lockRootHeightY == bakeY && c.keepOriginalPositionY
                        && c.lockRootPositionXZ == bakeXZ && c.keepOriginalPositionXZ;
            if (!want)
            {
                c.name = clipName;
                c.loopTime = LoopClips.Contains(clipName);
                c.loopPose = false;
                c.lockRootRotation = bakeRot; c.keepOriginalOrientation = true;
                c.lockRootHeightY = bakeY; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = bakeXZ; c.keepOriginalPositionXZ = true;
                mi.clipAnimations = new[] { c };
                changed = true;
            }
            if (changed) { mi.SaveAndReimport(); log.AppendLine($"Clip {clipName}: loop {c.loopTime}, bake rot/Y/XZ {bakeRot}/{bakeY}/{bakeXZ}"); }
        }

        /// <summary>분석 결과 파일: 명령줄 <c>-alhAnalyzeOut &lt;path&gt;</c>, 없으면 프로젝트 <c>Logs/AliceCharacterAnalysis.txt</c>(저장소에 들어가지 않음).</summary>
        static void WriteReport(string text)
        {
            string path = "Logs/AliceCharacterAnalysis.txt";
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-alhAnalyzeOut");
            if (i >= 0 && i + 1 < args.Length) path = args[i + 1];
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, text, Encoding.UTF8);
                Debug.Log("[AliceCharacterImport] analysis written to " + path);
            }
            catch (System.Exception e) { Debug.LogWarning("[AliceCharacterImport] could not write analysis: " + e.Message); }
        }

        public static void AnalyzeFromCommandLine()
        {
            var log = new StringBuilder();
            Analyze(log);
            WriteReport(log.ToString());
            Debug.Log("[AliceCharacterImport]\n" + log);
        }

        public static void Analyze(StringBuilder log)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            log.AppendLine($"model importer: type {mi.animationType} avatar {mi.avatarSetup} root '{mi.motionNodeName}' scale {mi.globalScale} useFileScale {mi.useFileScale} fileScale {mi.fileScale} materials {mi.materialImportMode}");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            log.AppendLine("hierarchy:");
            Dump(model.transform, 0, log);
            var inst = Object.Instantiate(model);
            try
            {
                int tris = 0;
                var b = new Bounds(); bool first = true;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                    int t = mesh != null ? mesh.triangles.Length / 3 : 0;
                    tris += t;
                    string bones = r is SkinnedMeshRenderer sk ? $" bones {sk.bones.Length} root {sk.rootBone?.name} quality {sk.quality}" : "";
                    log.AppendLine($"renderer {r.GetType().Name} '{r.name}' tris {t} verts {mesh?.vertexCount} bounds y {r.bounds.min.y:F3}..{r.bounds.max.y:F3} x {r.bounds.min.x:F2}..{r.bounds.max.x:F2} z {r.bounds.min.z:F2}..{r.bounds.max.z:F2} mats [{string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : m.name))}]{bones}");
                    if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                }
                log.AppendLine($"total tris {tris}, all-renderer bounds {b.min} .. {b.max}");
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.name == WeaponRendererName) continue;
                    var baked = new Mesh();
                    r.BakeMesh(baked, true);
                    foreach (var v in baked.vertices) { var w = r.transform.TransformPoint(v); minY = Mathf.Min(minY, w.y); maxY = Mathf.Max(maxY, w.y); }
                    Object.DestroyImmediate(baked);
                }
                log.AppendLine($"baked bind pose (no weapon) y {minY:F4} .. {maxY:F4}");
                var footL = inst.transform.Find("Alice/hips/thigh.L/shin.L/foot.L");
                var toeL = inst.transform.Find("Alice/hips/thigh.L/shin.L/foot.L/toe.L/toe.L_end");
                if (footL != null && toeL != null) log.AppendLine($"foot.L {footL.position:F3} toe end {toeL.position:F3}");
                foreach (var clip in ImportedClips)
                {
                    var c = LoadClip(clip);
                    if (c == null) { log.AppendLine("clip missing " + clip); continue; }
                    int bound = 0, total = 0;
                    foreach (var bnd in AnimationUtility.GetCurveBindings(c)) { total++; if (AnimationUtility.GetAnimatedObject(inst, bnd) != null) bound++; }
                    log.AppendLine($"bind {clip}: {bound}/{total} curves resolve on model, generic root {c.hasGenericRootTransform}, motion curves {c.hasMotionCurves}, root curves {c.hasRootCurves}, avg speed {c.averageSpeed:F3}, avg angular {c.averageAngularSpeed:F1}");
                }
                var anim = inst.GetComponent<Animator>();
                log.AppendLine($"model avatar {LoadAvatar()?.name} valid {LoadAvatar()?.isValid} human {LoadAvatar()?.isHuman}");
                if (anim != null && anim.avatar != null) log.AppendLine($"animator avatar {anim.avatar.name} valid {anim.avatar.isValid} human {anim.avatar.isHuman}");
                else log.AppendLine($"animator {anim != null}, no avatar");
                int boneCount = inst.GetComponentsInChildren<Transform>(true).Count(t => t.GetComponent<Renderer>() == null);
                log.AppendLine($"transforms without renderer {boneCount}");
            }
            finally { Object.DestroyImmediate(inst); }

            foreach (var path in Directory.GetFiles(TextureFolder, "*.png").Select(p => p.Replace('\\', '/')).OrderBy(p => p))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                ti.GetSourceTextureWidthAndHeight(out int w, out int h);
                log.AppendLine($"texture {Path.GetFileName(path)} source {w}x{h} imported {tex.width}x{tex.height} type {ti.textureType} max {ti.maxTextureSize} alphaSrc {ti.alphaSource} hasAlpha {ti.DoesSourceTextureHaveAlpha()} format {tex.format}");
            }
            foreach (var path in Directory.GetFiles(AnimationFolder, "*.fbx", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p))
            {
                var ai = (ModelImporter)AssetImporter.GetAtPath(path);
                var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().Count();
                foreach (var c in clips)
                {
                    var settings = AnimationUtility.GetAnimationClipSettings(c);
                    var binds = AnimationUtility.GetCurveBindings(c);
                    var hipsY = binds.FirstOrDefault(x => x.path.EndsWith("hips") && x.propertyName == "m_LocalPosition.y");
                    var hipsZ = binds.FirstOrDefault(x => x.path.EndsWith("hips") && x.propertyName == "m_LocalPosition.z");
                    var hipsX = binds.FirstOrDefault(x => x.path.EndsWith("hips") && x.propertyName == "m_LocalPosition.x");
                    string Range(EditorCurveBinding bind)
                    {
                        if (string.IsNullOrEmpty(bind.propertyName)) return "-";
                        var cv = AnimationUtility.GetEditorCurve(c, bind);
                        if (cv == null || cv.length == 0) return "-";
                        float mn = float.MaxValue, mx = float.MinValue;
                        for (float t = 0; t <= c.length; t += 1f / 60f) { float v = cv.Evaluate(t); mn = Mathf.Min(mn, v); mx = Mathf.Max(mx, v); }
                        return $"{cv.Evaluate(0):F3}->{cv.Evaluate(c.length):F3} [{mn:F3},{mx:F3}]";
                    }
                    var wscale = binds.Where(x => x.path.EndsWith("weapon") && x.propertyName.StartsWith("m_LocalScale")).ToArray();
                    string ws = wscale.Length == 0 ? "none" : Range(wscale[0]);
                    log.AppendLine($"clip {Path.GetFileName(path)} '{c.name}' len {c.length:F3}s frames {c.length * c.frameRate:F1} fps {c.frameRate} loop {settings.loopTime} curves {binds.Length} meshes {meshes} type {ai.animationType} hips x {Range(hipsX)} y {Range(hipsY)} z {Range(hipsZ)} weaponScale {ws} hipsPath '{hipsY.path}'");
                }
            }
        }

        // ---------------------------------------------------------------- 점프 제자리 파생 클립 (요청서 11.4)

        public const string DerivedFolder = AnimationFolder + "/Derived";
        public static string InPlaceJumpPath(string clip) => $"{DerivedFolder}/{clip}_InPlace.anim";
        public static AnimationClip LoadInPlaceJump(string clip) => AssetDatabase.LoadAssetAtPath<AnimationClip>(InPlaceJumpPath(clip));

        /// <summary>점프 클립 공중 구간(발이 떨어짐 → 착지, 적용 명세 5장 프레임). 이 구간에서만 클립 자체 상승을 뺀다.</summary>
        public static readonly (string clip, int takeoff, int land)[] JumpAirWindows = { ("ALC_Jump", 41, 71), ("ALC_Jump_Run", 10, 46) };
        public const string HipsPath = "Alice/hips";
        // 발 바닥 높이 추정: 발끝(toe_end)과 발목 뼈 높이에서 발목~발바닥 거리(바인드 포즈 0.12m)를 뺀 값 중 낮은 쪽.
        internal const float AnkleHeight = 0.12f;

        /// <summary>
        /// 점프 2종의 hips 상승을 뺀 파생 클립(.anim)을 만든다. 원본 FBX·클립은 그대로 둔다.
        /// 공중 구간의 각 프레임에서 두 발 중 낮은 발의 바닥 높이가 서 있을 때(Idle 0프레임)보다 높은 만큼 hips Y를 내린다:
        /// 공중에서도 가장 낮은 발이 캡슐 바닥(물리 루트)에 머물고, 실제 높이는 PlayerController의 물리 점프(1m)만 만든다(시각 이중 상승 방지).
        /// 다리 접기 자세는 남는다(몸이 발 쪽으로 내려온 모양). 나머지 곡선(무기 크기 곡선 포함)은 원본 그대로 복사한다. 이미 같으면 다시 쓰지 않는다.
        /// </summary>
        static void BuildInPlaceJumpClips(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(DerivedFolder)) AssetDatabase.CreateFolder(AnimationFolder, "Derived");
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Transform t = model.transform;
                var feet = new[] { t.Find(HipsPath + "/thigh.L/shin.L/foot.L"), t.Find(HipsPath + "/thigh.R/shin.R/foot.R") };
                var toes = new[] { feet[0].Find("toe.L/toe.L_end"), feet[1].Find("toe.R/toe.R_end") };
                float Sole() => Mathf.Min(Mathf.Min(toes[0].position.y, toes[1].position.y), Mathf.Min(feet[0].position.y, feet[1].position.y) - AnkleHeight);
                LoadClip("ALC_Idle").SampleAnimation(model, 0f);
                float reference = Sole();
                foreach (var (name, takeoff, land) in JumpAirWindows)
                {
                    var src = LoadClip(name);
                    var hipsY = AnimationUtility.GetCurveBindings(src).Single(b => b.path == HipsPath && b.propertyName == "m_LocalPosition.y");
                    var srcCurve = AnimationUtility.GetEditorCurve(src, hipsY);
                    int frames = Mathf.RoundToInt(src.length * 60f);
                    var keys = new Keyframe[frames + 1];
                    float maxLift = 0f;
                    for (int f = 0; f <= frames; f++)
                    {
                        float time = f / 60f;
                        float lift = 0f;
                        if (f >= takeoff && f <= land)
                        {
                            src.SampleAnimation(model, time);
                            lift = Mathf.Max(0f, Sole() - reference);
                        }
                        maxLift = Mathf.Max(maxLift, lift);
                        keys[f] = new Keyframe(time, (float)System.Math.Round(srcCurve.Evaluate(time) - lift, 5));
                    }
                    var curve = new AnimationCurve(keys);
                    for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0f);

                    string path = InPlaceJumpPath(name);
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (existing != null && SameDerived(existing, src, hipsY, curve)) continue;
                    var clip = existing != null ? existing : new AnimationClip { name = name + "_InPlace" };
                    if (existing != null) clip.ClearCurves();
                    clip.frameRate = src.frameRate;
                    foreach (var b in AnimationUtility.GetCurveBindings(src))
                        AnimationUtility.SetEditorCurve(clip, b, b == hipsY ? curve : AnimationUtility.GetEditorCurve(src, b));
                    var settings = AnimationUtility.GetAnimationClipSettings(src);
                    settings.loopTime = false;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    if (existing == null) AssetDatabase.CreateAsset(clip, path);
                    else EditorUtility.SetDirty(clip);
                    log.AppendLine($"In-place jump clip {path}: removed up to {maxLift:F3} m of clip lift in frames {takeoff}-{land}");
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        // ------------------------------------------------------------------ Step 9 전투 제자리 파생 클립(Q-106 B안)

        /// <summary>제자리 파생을 만드는 전투 클립(공격 3종, 앞·뒤 회피). 측면·대각선 회피 6종과 피격·사망·회복은 원본 그대로 둔다.</summary>
        public static readonly string[] InPlaceCombatClipNames = { "ALC_Attack_01", "ALC_Attack_02", "ALC_Attack_03", "ALC_Dodge_F", "ALC_Dodge_B" };
        public static string InPlaceCombatPath(string clip) => $"{DerivedFolder}/{clip}_InPlace.anim";
        public static AnimationClip LoadInPlaceCombat(string clip) => AssetDatabase.LoadAssetAtPath<AnimationClip>(InPlaceCombatPath(clip));

        /// <summary>
        /// 전투 클립의 hips 수평 이동을 뺀 파생 클립(.anim)을 만든다(Q-106 B안, 요청서 10.3). 원본 FBX·클립·무기 크기 곡선은 그대로 둔다.
        /// 실측(Step 9, CombatClipAnalysis): applyRootMotion=false에서 공격 3종 hips가 모델 기준 0.25/0.73/0.73m, Dodge_F/B 2.46/2.62m 수평으로 움직였다
        /// (Bake·Root Motion 설정만으로 빠지지 않음, Step 8 점프와 같은 현상). 물리 이동은 CharacterController 강제 이동이 하므로 시각 이동이 두 번 더해진다.
        /// 각 프레임에서 hips의 모델 기준 수평 위치를 0프레임 위치로 되돌리는 만큼 부모(Alice) 공간 hips 위치 곡선을 고친다. 높이(구르기·숙임)와 회전(공격 자세의 몸 비틀기)은 남긴다.
        /// 이미 같으면 다시 쓰지 않는다(반복 실행 0바이트 변경).
        /// </summary>
        static void BuildInPlaceCombatClips(StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(DerivedFolder)) AssetDatabase.CreateFolder(AnimationFolder, "Derived");
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Transform root = model.transform;
                Transform hips = root.Find(HipsPath);
                Transform parent = hips.parent;
                foreach (var name in InPlaceCombatClipNames)
                {
                    var src = LoadClip(name);
                    if (src == null) { log.AppendLine("Missing combat clip " + name); continue; }
                    var bindings = AnimationUtility.GetCurveBindings(src);
                    var axes = new[] { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };
                    var hipsBindings = axes.Select(a => bindings.FirstOrDefault(b => b.path == HipsPath && b.propertyName == a)).ToArray();
                    if (hipsBindings.Any(b => string.IsNullOrEmpty(b.propertyName))) { log.AppendLine("Hips position curves missing in " + name); continue; }
                    var srcCurves = hipsBindings.Select(b => AnimationUtility.GetEditorCurve(src, b)).ToArray();
                    int frames = Mathf.RoundToInt(src.length * 60f);
                    var keys = new Keyframe[3][];
                    for (int a = 0; a < 3; a++) keys[a] = new Keyframe[frames + 1];
                    var maxDelta = new float[3];
                    float maxRemoved = 0f;
                    src.SampleAnimation(model, 0f);
                    Vector3 start = root.InverseTransformPoint(hips.position);
                    for (int f = 0; f <= frames; f++)
                    {
                        float time = f / 60f;
                        src.SampleAnimation(model, time);
                        Vector3 p = root.InverseTransformPoint(hips.position);
                        Vector3 drift = new Vector3(p.x - start.x, 0f, p.z - start.z);
                        maxRemoved = Mathf.Max(maxRemoved, drift.magnitude);
                        Vector3 local = parent.InverseTransformVector(root.TransformVector(drift));
                        for (int a = 0; a < 3; a++)
                        {
                            maxDelta[a] = Mathf.Max(maxDelta[a], Mathf.Abs(local[a]));
                            keys[a][f] = new Keyframe(time, (float)System.Math.Round(srcCurves[a].Evaluate(time) - local[a], 5));
                        }
                    }
                    var overrides = new Dictionary<EditorCurveBinding, AnimationCurve>();
                    for (int a = 0; a < 3; a++)
                    {
                        if (maxDelta[a] < 1e-5f) continue; // 이 축은 원본 곡선 그대로(높이 곡선 보존)
                        var curve = new AnimationCurve(keys[a]);
                        for (int i = 0; i < keys[a].Length; i++) curve.SmoothTangents(i, 0f);
                        overrides[hipsBindings[a]] = curve;
                    }

                    string path = InPlaceCombatPath(name);
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (existing != null && SameDerived(existing, src, overrides)) continue;
                    var clip = existing != null ? existing : new AnimationClip { name = name + "_InPlace" };
                    if (existing != null) clip.ClearCurves();
                    clip.frameRate = src.frameRate;
                    foreach (var b in bindings)
                        AnimationUtility.SetEditorCurve(clip, b, overrides.TryGetValue(b, out var o) ? o : AnimationUtility.GetEditorCurve(src, b));
                    var settings = AnimationUtility.GetAnimationClipSettings(src);
                    settings.loopTime = false;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    if (existing == null) AssetDatabase.CreateAsset(clip, path);
                    else EditorUtility.SetDirty(clip);
                    log.AppendLine($"In-place combat clip {path}: removed up to {maxRemoved:F3} m of hips horizontal travel");
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        // ------------------------------------------------------------------ Step 16 보폭을 넓힌 걷기 파생 클립

        public const string StrideWalkPath = DerivedFolder + "/ALC_Walk_F_Stride.anim";
        public static AnimationClip LoadStrideWalk() => AssetDatabase.LoadAssetAtPath<AnimationClip>(StrideWalkPath);
        /// <summary>허벅지가 앞뒤로 흔들리는 폭 배율. 원본 걸음은 1배속에서 약 1.2m/s라, 그대로 빠르게만 돌리면 게임 걷기 속도에서 종종걸음이 된다.</summary>
        public const float WalkStrideScale = 1.25f;
        public const string GracefulWalkPath = DerivedFolder + "/ALC_Walk_F_Graceful.anim";
        /// <summary>게임 기본 걷기(Step 16 2차 검수): 보폭을 조금만 넓히고 몸의 위아래 흔들림을 줄여 원본의 곧은 자세에 가깝게 둔다.</summary>
        public static AnimationClip LoadGracefulWalk() => AssetDatabase.LoadAssetAtPath<AnimationClip>(GracefulWalkPath);
        public const float GracefulWalkScale = 1.15f;
        const int GracefulSmoothFrames = 5;
        public const string StrideRunPath = DerivedFolder + "/ALC_Run_F_Stride.anim";
        public static AnimationClip LoadStrideRun() => AssetDatabase.LoadAssetAtPath<AnimationClip>(StrideRunPath);
        /// <summary>달리기 허벅지 폭 배율. 낮은 배속에서도 6m/s를 따라가게 한다. 1.3배를 넘으면 골반이 눈에 띄게 낮아진다.</summary>
        public const float RunStrideScale = 1.3f; // Step 17 원본에서 1.25는 보폭이 1.18배에 그쳐 비교 후보의 뜻(보폭 1.2배 이상)이 유지되도록 올렸다. 게임에는 쓰지 않는다.
        /// <summary>달리기 골반 높이 보정을 섞는 앞뒤 프레임 수. 보정하지 않으면 디딘 발이 바뀔 때 골반이 프레임당 20mm까지 튄다(원본·보정 후 7mm).</summary>
        const int RunSmoothFrames = 3;

        /// <summary>
        /// 걷기·달리기에서 허벅지 흔들림만 넓힌 파생 클립을 만든다. 원본 FBX·클립은 그대로 둔다.
        /// 한 주기 평균 자세를 기준으로 허벅지 회전 차이를 키우고, 발의 방향은 원본대로 되돌리고, 낮은 발의 바닥 높이가 원본과 같도록 hips 높이를 맞춘다.
        /// 나머지 곡선(상체·팔·치마·무기 크기)은 원본 그대로다. 이미 같으면 다시 쓰지 않는다.
        /// </summary>
        static void BuildStrideClip(string source, float swing, int smoothFrames, string path, StringBuilder log)
        {
            if (!AssetDatabase.IsValidFolder(DerivedFolder)) AssetDatabase.CreateFolder(AnimationFolder, "Derived");
            var src = LoadClip(source);
            var overrides = StrideOverrides(src, swing, smoothFrames);
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null && SameDerived(existing, src, overrides, true)) return;
            var clip = existing != null ? existing : new AnimationClip { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            if (existing != null) clip.ClearCurves();
            ApplyStride(clip, src, overrides);
            if (existing == null) AssetDatabase.CreateAsset(clip, path);
            else EditorUtility.SetDirty(clip);
            log.AppendLine($"Stride clip {path}: thigh swing x{swing:F2}");
        }

        /// <summary>저장하지 않는 보폭 파생 클립(측정·비교용).</summary>
        public static AnimationClip MakeStrideClip(string source, float swing, int smoothFrames)
        {
            var src = LoadClip(source);
            var clip = new AnimationClip { name = $"{source}_Stride{swing:F2}", hideFlags = HideFlags.HideAndDontSave };
            ApplyStride(clip, src, StrideOverrides(src, swing, smoothFrames));
            return clip;
        }

        /// <summary>반복 클립의 높이 보정을 앞뒤 프레임과 섞는다(가까울수록 큰 비중). 디딘 발이 바뀌는 순간 골반이 튀지 않게 한다. 첫·끝 프레임은 같은 자세다.</summary>
        static float[] SmoothLoop(float[] v, int half)
        {
            int n = v.Length - 1;
            var r = new float[v.Length];
            for (int f = 0; f <= n; f++)
            {
                float sum = 0f, weight = 0f;
                for (int d = -half; d <= half; d++)
                {
                    float w = half + 1 - Mathf.Abs(d);
                    sum += w * v[((f + d) % n + n) % n];
                    weight += w;
                }
                r[f] = sum / weight;
            }
            return r;
        }

        static void ApplyStride(AnimationClip clip, AnimationClip src, Dictionary<EditorCurveBinding, AnimationCurve> overrides)
        {
            clip.frameRate = src.frameRate;
            foreach (var b in AnimationUtility.GetCurveBindings(src))
                AnimationUtility.SetEditorCurve(clip, b, overrides.TryGetValue(b, out var o) ? o : AnimationUtility.GetEditorCurve(src, b));
            var settings = AnimationUtility.GetAnimationClipSettings(src);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        static Dictionary<EditorCurveBinding, AnimationCurve> StrideOverrides(AnimationClip src, float swing, int smoothFrames)
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Transform root = model.transform, hips = root.Find(HipsPath);
                string[] thighPaths = { HipsPath + "/thigh.L", HipsPath + "/thigh.R" };
                string[] footPaths = { thighPaths[0] + "/shin.L/foot.L", thighPaths[1] + "/shin.R/foot.R" };
                Transform[] thighs = thighPaths.Select(p => root.Find(p)).ToArray(), feet = footPaths.Select(p => root.Find(p)).ToArray();
                Transform[] toes = { feet[0].Find("toe.L/toe.L_end"), feet[1].Find("toe.R/toe.R_end") };
                float Sole() => Mathf.Min(Mathf.Min(toes[0].position.y, toes[1].position.y), Mathf.Min(feet[0].position.y, feet[1].position.y) - AnkleHeight);

                int frames = Mathf.RoundToInt(src.length * 60f);
                var mean = new Quaternion[2];
                for (int s = 0; s < 2; s++)
                {
                    Vector4 sum = Vector4.zero;
                    for (int f = 0; f < frames; f++)
                    {
                        src.SampleAnimation(model, f / 60f);
                        var q = thighs[s].localRotation;
                        var v = new Vector4(q.x, q.y, q.z, q.w);
                        sum += Vector4.Dot(sum, v) < 0f ? -v : v;
                    }
                    sum.Normalize();
                    mean[s] = new Quaternion(sum.x, sum.y, sum.z, sum.w);
                }

                var rotations = new Dictionary<string, Quaternion[]>();
                foreach (var p in thighPaths.Concat(footPaths)) rotations[p] = new Quaternion[frames + 1];
                var position = new Vector3[frames + 1];
                var lift = new float[frames + 1];
                for (int f = 0; f <= frames; f++)
                {
                    src.SampleAnimation(model, f / 60f);
                    float sole = Sole();
                    var footWorld = new[] { feet[0].rotation, feet[1].rotation };
                    for (int s = 0; s < 2; s++)
                    {
                        thighs[s].localRotation = mean[s] * Quaternion.SlerpUnclamped(Quaternion.identity, Shortest(Quaternion.Inverse(mean[s]) * thighs[s].localRotation), swing);
                        feet[s].rotation = footWorld[s];
                        rotations[thighPaths[s]][f] = thighs[s].localRotation;
                        rotations[footPaths[s]][f] = feet[s].localRotation;
                    }
                    lift[f] = sole - Sole();
                }
                if (smoothFrames > 0) lift = SmoothLoop(lift, smoothFrames);
                for (int f = 0; f <= frames; f++)
                {
                    src.SampleAnimation(model, f / 60f);
                    hips.position += Vector3.up * lift[f];
                    position[f] = hips.localPosition;
                }

                var overrides = new Dictionary<EditorCurveBinding, AnimationCurve>();
                var bindings = AnimationUtility.GetCurveBindings(src);
                void Override(string path, string property, System.Func<int, float> value)
                {
                    var binding = bindings.Single(b => b.path == path && b.propertyName == property);
                    var keys = new Keyframe[frames + 1];
                    for (int f = 0; f <= frames; f++) keys[f] = new Keyframe(f / 60f, (float)System.Math.Round(value(f), 5));
                    var curve = new AnimationCurve(keys);
                    for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0f);
                    overrides[binding] = curve;
                }
                foreach (var pair in rotations)
                {
                    var q = pair.Value;
                    for (int f = 1; f <= frames; f++) if (Quaternion.Dot(q[f - 1], q[f]) < 0f) q[f] = new Quaternion(-q[f].x, -q[f].y, -q[f].z, -q[f].w);
                    for (int c = 0; c < 4; c++) { int axis = c; Override(pair.Key, "m_LocalRotation." + "xyzw"[c], f => q[f][axis]); }
                }
                for (int c = 0; c < 3; c++) { int axis = c; Override(HipsPath, "m_LocalPosition." + "xyz"[c], f => position[f][axis]); }

                return overrides;
            }
            finally { Object.DestroyImmediate(model); }
        }

        static Quaternion Shortest(Quaternion q) => q.w < 0f ? new Quaternion(-q.x, -q.y, -q.z, -q.w) : q;

        static bool SameDerived(AnimationClip existing, AnimationClip src, Dictionary<EditorCurveBinding, AnimationCurve> overrides, bool loop = false)
        {
            if (existing.frameRate != src.frameRate || !SameSettings(existing, src, loop)) return false;
            var srcBindings = AnimationUtility.GetCurveBindings(src);
            if (AnimationUtility.GetCurveBindings(existing).Length != srcBindings.Length) return false;
            foreach (var binding in srcBindings)
            {
                var expected = overrides.TryGetValue(binding, out var o) ? o : AnimationUtility.GetEditorCurve(src, binding);
                if (!SameCurve(AnimationUtility.GetEditorCurve(existing, binding), expected)) return false;
            }
            return true;
        }

        static bool SameSettings(AnimationClip existing, AnimationClip src, bool loop)
        {
            var a = AnimationUtility.GetAnimationClipSettings(existing);
            var b = AnimationUtility.GetAnimationClipSettings(src);
            return a.loopTime == loop && a.loopBlend == b.loopBlend && a.keepOriginalPositionY == b.keepOriginalPositionY && a.keepOriginalPositionXZ == b.keepOriginalPositionXZ
                && a.keepOriginalOrientation == b.keepOriginalOrientation && a.loopBlendPositionY == b.loopBlendPositionY && a.loopBlendPositionXZ == b.loopBlendPositionXZ
                && a.loopBlendOrientation == b.loopBlendOrientation && Mathf.Abs(a.stopTime - b.stopTime) <= 1e-5f;
        }

        /// <summary>파생 클립이 지금 원본으로 다시 만든 것과 같은지: 보정한 hips Y, 나머지 모든 곡선의 키, 클립 설정(반복 제외).</summary>
        static bool SameDerived(AnimationClip existing, AnimationClip src, EditorCurveBinding hipsY, AnimationCurve hipsCurve)
        {
            if (existing.frameRate != src.frameRate) return false;
            var a = AnimationUtility.GetAnimationClipSettings(existing);
            var b = AnimationUtility.GetAnimationClipSettings(src);
            if (a.loopTime || a.loopBlend != b.loopBlend || a.keepOriginalPositionY != b.keepOriginalPositionY || a.keepOriginalPositionXZ != b.keepOriginalPositionXZ
                || a.keepOriginalOrientation != b.keepOriginalOrientation || a.loopBlendPositionY != b.loopBlendPositionY || a.loopBlendPositionXZ != b.loopBlendPositionXZ
                || a.loopBlendOrientation != b.loopBlendOrientation || Mathf.Abs(a.stopTime - b.stopTime) > 1e-5f) return false;
            var srcBindings = AnimationUtility.GetCurveBindings(src);
            if (AnimationUtility.GetCurveBindings(existing).Length != srcBindings.Length) return false;
            foreach (var binding in srcBindings)
            {
                var expected = binding == hipsY ? hipsCurve : AnimationUtility.GetEditorCurve(src, binding);
                if (!SameCurve(AnimationUtility.GetEditorCurve(existing, binding), expected)) return false;
            }
            return true;
        }

        static bool SameCurve(AnimationCurve a, AnimationCurve b)
        {
            if (a == null || b == null || a.length != b.length) return false;
            for (int i = 0; i < a.length; i++)
                if (Mathf.Abs(a[i].time - b[i].time) > 1e-5f || Mathf.Abs(a[i].value - b[i].value) > 1e-5f) return false;
            return true;
        }

        static void Dump(Transform t, int depth, StringBuilder log)
        {
            if (depth > 12) return;
            var comps = string.Join(",", t.GetComponents<Component>().Where(c => !(c is Transform)).Select(c => c.GetType().Name));
            log.AppendLine($"{new string(' ', depth * 2)}{t.name} pos {t.localPosition.ToString("F3")} rot {t.localEulerAngles.ToString("F1")} scale {t.localScale.ToString("F3")} {comps}");
            foreach (Transform c in t) Dump(c, depth + 1, log);
        }
    }
}
