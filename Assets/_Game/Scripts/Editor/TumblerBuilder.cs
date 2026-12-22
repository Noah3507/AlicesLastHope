using System.IO;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 14 비눗방울 오뚝이 조정 데이터·비눗방울 재질·프리팹을 만든다(재실행 안전: 기존 조정 데이터 값은 덮어쓰지 않는다).
    /// 계층: Tumbler → Visual(기울기·크기·뛰기) → Model → MouthMarker, Tumbler → BreathEmitter(몸 기울기와 분리) → Pop.
    /// </summary>
    public static class TumblerBuilder
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Enemies/Tumbler.prefab";
        public const string TuningPath = "Assets/_Game/Data/Enemies/TumblerTuning.asset";
        const string BubbleTexturePath = BubbleTumblerImport.Root + "/Textures/T_Bubble.png";
        const string BubbleMaterialPath = BubbleTumblerImport.Root + "/Materials/M_Bubble.mat";

        /// <summary>충돌체(모델 실측: 높이 1.00m, 몸통 폭 0.66m)와 보이는 입 끝 위치(실측).</summary>
        public const float BodyRadius = 0.33f, BodyHeight = 1f, StepOffset = 0.25f;
        public static readonly Vector3 MouthPosition = new(0f, 0.63f, 0.39f);

        [MenuItem("AlicesLastHope/Dev/Enemies/Build Bubble Tumbler (Tuning, VFX, Prefab)")]
        static void BuildMenu() => Debug.Log("[TumblerBuilder]\n" + Build());

        /// <summary>명령줄: 가져오기 설정 → 프리팹 → CombatTest 씬.</summary>
        public static void BuildFromCommandLine()
        {
            CombatHudBuilder.ConfigureSprites();
            Debug.Log("[TumblerBuilder]\n" + BubbleTumblerImport.Configure() + Build() + CombatTestBuilder.Build(true));
        }

        public static string Build()
        {
            var log = new StringBuilder();
            int layer = LayerMask.NameToLayer(BabyDollBuilder.EnemyLayerName);
            if (layer < 0) throw new System.InvalidOperationException("Layer 'Enemy' is missing");
            var tuning = AssetDatabase.LoadAssetAtPath<TumblerTuning>(TuningPath);
            if (tuning == null)
            {
                PlayerPrototypeBuilder.EnsureFolder(Path.GetDirectoryName(TuningPath).Replace('\\', '/'));
                tuning = ScriptableObject.CreateInstance<TumblerTuning>();
                AssetDatabase.CreateAsset(tuning, TuningPath);
                log.AppendLine("created " + TuningPath);
            }
            BuildPrefab(tuning, EnsureBubbleMaterial(), layer);
            AssetDatabase.SaveAssets();
            log.AppendLine($"prefab {PrefabPath}: CC r {BodyRadius} h {BodyHeight}, HP {tuning.maxHealth}");
            return log.ToString();
        }

        static void BuildPrefab(TumblerTuning tuning, Material bubble, int layer)
        {
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BubbleTumblerImport.ModelPath) ?? throw new FileNotFoundException(BubbleTumblerImport.ModelPath);
            var root = new GameObject("Tumbler");
            try
            {
                root.AddComponent<EnemyHealth>().Configure(tuning.maxHealth);
                var cc = root.AddComponent<CharacterController>();
                cc.radius = BodyRadius;
                cc.height = BodyHeight;
                cc.center = new Vector3(0f, BodyHeight * 0.5f, 0f);
                cc.stepOffset = StepOffset;
                cc.slopeLimit = 45f;
                cc.skinWidth = 0.02f;
                cc.minMoveDistance = 0f;
                var controller = root.AddComponent<TumblerController>();
                root.AddComponent<EnemyDeathFade>();

                var visual = Child(root.transform, "Visual");
                var model = Child(visual, "Model"); // 모델은 이미 바닥 피벗·+Z 정면이라 보정값이 없다
                var mesh = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                mesh.transform.SetParent(model, false);
                var mouth = Child(model, "MouthMarker");
                mouth.localPosition = MouthPosition;
                root.AddComponent<TumblerVisual>().Configure(controller, visual);

                var emitter = Child(root.transform, "BreathEmitter");
                emitter.localPosition = MouthPosition;
                var vfx = emitter.gameObject.AddComponent<TumblerBreathVfx>();
                vfx.Configure(BuildBubbles(emitter.gameObject, bubble, tuning), mouth);
                controller.Configure(tuning, vfx);

                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static ParticleSystem BuildBubbles(GameObject go, Material material, TumblerTuning tuning)
        {
            var ps = NewSystem(go, material);
            var main = ps.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
            main.maxParticles = 100;
            TumblerBreathVfx.ApplyTuning(ps, tuning);
            var emission = ps.emission;
            emission.rateOverTime = 50f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = 0.02f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1f)));
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.8f;

            // V202: 방울이 사라질 때 작은 물방울로 터진다.
            var popGo = new GameObject("Pop");
            popGo.transform.SetParent(go.transform, false);
            var pop = NewSystem(popGo, material);
            var popMain = pop.main;
            popMain.startLifetime = 0.15f;
            popMain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            popMain.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            popMain.maxParticles = 300;
            var popEmission = pop.emission;
            popEmission.rateOverTime = 0f;
            popEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 4, 6) });
            var popShape = pop.shape;
            popShape.shapeType = ParticleSystemShapeType.Sphere;
            popShape.radius = 0.05f;
            var sub = ps.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(pop, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing);
            return ps;
        }

        static ParticleSystem NewSystem(GameObject go, Material material)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static Material EnsureBubbleMaterial()
        {
            if (!File.Exists(BubbleTexturePath))
            {
                File.WriteAllBytes(BubbleTexturePath, DrawBubble().EncodeToPNG());
                AssetDatabase.ImportAsset(BubbleTexturePath);
                var ti = (TextureImporter)AssetImporter.GetAtPath(BubbleTexturePath);
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 256;
                ti.SaveAndReimport();
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterialPath);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "M_Bubble" };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BubbleTexturePath));
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, BubbleMaterialPath);
            return m;
        }

        /// <summary>비눗방울 그림(자체 생성): 옅은 속, 무지개빛 테두리, 왼쪽 위 하이라이트.</summary>
        static Texture2D DrawBubble()
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    Vector2 p = new((x + 0.5f) / N * 2f - 1f, (y + 0.5f) / N * 2f - 1f);
                    float r = p.magnitude;
                    float inside = Mathf.Clamp01((0.96f - r) * N * 0.25f);
                    float rim = Mathf.Pow(Mathf.Clamp01(r / 0.96f), 6f);
                    float shine = Mathf.Clamp01(1f - (p - new Vector2(-0.38f, 0.42f)).magnitude / 0.2f);
                    float hue = Mathf.Repeat(Mathf.Atan2(p.y, p.x) / (2f * Mathf.PI) + 0.55f, 1f);
                    Color c = Color.Lerp(new Color(0.8f, 0.94f, 1f), Color.HSVToRGB(hue, 0.35f, 1f), rim);
                    c = Color.Lerp(c, Color.white, shine);
                    c.a = inside * Mathf.Clamp01(0.16f + 0.75f * rim + 0.85f * shine);
                    px[y * N + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
