using System.IO;
using AlicesLastHope.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Step 16 임시 타격 효과: 티스푼 같은 둔기에 맞은 짧은 자국·뻗는 선(자체 생성 그림)과 먼지(팀이 제공한 연기 재질)로 만든 프리팹 두 개.
    /// 최종 VFX가 오면 Player 프리팹 HitImpactFeedback의 칸을 바꾸고 이 파일과 Art/Combat을 지운다. 이미 있는 프리팹·연결은 덮어쓰지 않는다.
    /// </summary>
    public static class HitImpactBuilder
    {
        const string Root = "Assets/_Game/Art/Combat";
        public const string LightPath = "Assets/_Game/Prefabs/Combat/FX_HitLight.prefab";
        public const string HeavyPath = "Assets/_Game/Prefabs/Combat/FX_HitHeavy.prefab";
        const string SmokeMaterialPath = "Assets/Alice project/3. Objects/GiantRoom/FX/GR_FX_Smoke.mat";
        static readonly Color Warm = new(1f, 0.95f, 0.84f);

        /// <summary>효과 프리팹을 새 값으로 다시 만든다(GUID 유지).</summary>
        public static void RebuildFromCommandLine()
        {
            BuildEffect(LightPath, false);
            BuildEffect(HeavyPath, true);
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayerPrototypeBuilder] rebuilt hit effects");
        }

        /// <summary>프리팹이 없으면 만들고, Player에 HitImpactFeedback을 두고 빈 칸만 채운다. 바뀐 것이 있으면 true.</summary>
        internal static bool Ensure(GameObject player, PlayerCombat combat, System.Text.StringBuilder log)
        {
            foreach (var (path, heavy) in new[] { (LightPath, false), (HeavyPath, true) })
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { BuildEffect(path, heavy); log.AppendLine("Created " + path); }
            var feedback = player.GetComponent<HitImpactFeedback>();
            bool dirty = feedback == null;
            if (dirty) { feedback = player.AddComponent<HitImpactFeedback>(); log.AppendLine("Added HitImpactFeedback"); }
            var so = new SerializedObject(feedback);
            void Fill(string field, Object value)
            {
                var p = so.FindProperty(field);
                if (p.objectReferenceValue != null) return;
                p.objectReferenceValue = value;
                dirty = true;
            }
            Fill("combat", combat);
            Fill("lightEffect", AssetDatabase.LoadAssetAtPath<GameObject>(LightPath).GetComponent<ParticleSystem>());
            Fill("heavyEffect", AssetDatabase.LoadAssetAtPath<GameObject>(HeavyPath).GetComponent<ParticleSystem>());
            so.ApplyModifiedPropertiesWithoutUndo();
            return dirty;
        }

        static void BuildEffect(string path, bool heavy)
        {
            foreach (var folder in new[] { Root + "/Textures", Root + "/Materials", Path.GetDirectoryName(path).Replace('\\', '/') }) PlayerPrototypeBuilder.EnsureFolder(folder);
            var flashMaterial = EnsureMaterial("HitFlash", Flash);
            var smoke = AssetDatabase.LoadAssetAtPath<Material>(SmokeMaterialPath);

            var go = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                // 자국: 맞은 순간 짧게 번쩍인다. 피해 뒤 티스푼이 적에게 닿아 보이는 약 0.05초까지 남는 길이다.
                var flash = NewSystem(go, flashMaterial, 1);
                var main = flash.main;
                main.startLifetime = heavy ? 0.17f : 0.13f;
                main.startSize = heavy ? 1.15f : 0.70f;
                main.startColor = Warm;
                Grow(flash, 0.65f, 1.1f);
                Fade(flash, 0.4f);

                // 뻗는 선: 둔기에 맞아 사방으로 튀는 짧은 조각.
                var streaks = NewSystem(Child(go, "Streaks"), flashMaterial, heavy ? 9 : 5);
                main = streaks.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.10f, heavy ? 0.20f : 0.15f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 4f : 3f, heavy ? 7f : 4.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, heavy ? 0.10f : 0.07f);
                main.startColor = Warm;
                Hemisphere(streaks, 0.08f);
                Fade(streaks, 0.3f);
                var stretch = streaks.GetComponent<ParticleSystemRenderer>();
                stretch.renderMode = ParticleSystemRenderMode.Stretch;
                stretch.velocityScale = 0.06f;
                stretch.lengthScale = 1.5f;

                // 먼지: 맞은 곳에서 앨리스 쪽 반구로 퍼지고 금방 멎는다.
                var dust = NewSystem(Child(go, "Dust"), smoke, heavy ? 9 : 4);
                main = dust.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(heavy ? 0.35f : 0.22f, heavy ? 0.55f : 0.35f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 1.6f : 0.8f, heavy ? 3.0f : 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(heavy ? 0.35f : 0.25f, heavy ? 0.65f : 0.40f);
                main.startColor = new Color(0.80f, 0.76f, 0.70f, heavy ? 0.85f : 0.65f);
                Hemisphere(dust, 0.05f);
                Grow(dust, 0.5f, 1.2f);
                Fade(dust, 0.1f);
                var drag = dust.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 0.3f;
                drag.dampen = 0.18f;

                // 파편: 작고 빨리 떨어지는 조각 몇 개.
                var chips = NewSystem(Child(go, "Chips"), flashMaterial, heavy ? 8 : 3);
                main = chips.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.32f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 2.5f : 1.8f, heavy ? 4.5f : 3f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, heavy ? 0.07f : 0.05f);
                main.startColor = new Color(0.92f, 0.86f, 0.74f);
                main.gravityModifier = 1.2f;
                Hemisphere(chips, 0.05f);
                Fade(chips, 0.6f);
                PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally { Object.DestroyImmediate(go); }
        }

        static GameObject Child(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        static ParticleSystem NewSystem(GameObject go, Material material, int count)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.6f;
            main.startSpeed = 0f;
            main.maxParticles = 16;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static void Hemisphere(ParticleSystem ps, float radius)
        {
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = radius;
        }

        static void Grow(ParticleSystem ps, float from, float to)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, from, 0f, 2f * (to - from)), new Keyframe(1f, to, 0f, 0f)));
        }

        /// <summary>hold 비율까지 그대로 보이다가 끝에서 사라진다.</summary>
        static void Fade(ParticleSystem ps, float hold)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) });
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = g;
        }

        static Material EnsureMaterial(string name, System.Func<float, float, float> alpha)
        {
            string texturePath = $"{Root}/Textures/T_{name}.png", materialPath = $"{Root}/Materials/M_{name}.mat";
            if (!File.Exists(texturePath))
            {
                File.WriteAllBytes(texturePath, Draw(alpha).EncodeToPNG());
                AssetDatabase.ImportAsset(texturePath);
                var ti = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 256;
                ti.SaveAndReimport();
            }
            var m = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "M_" + name };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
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
            AssetDatabase.CreateAsset(m, materialPath);
            return m;
        }

        static Texture2D Draw(System.Func<float, float, float> alpha)
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                    px[y * N + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(Mathf.Sqrt(u * u + v * v), Mathf.Atan2(v, u))));
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>짧고 뭉툭한 돌기가 고르지 않게 난 자국(날카로운 베기 선이나 별 모양이 아님).</summary>
        static float Flash(float r, float angle)
        {
            float edge = 0.55f + 0.17f * Mathf.Sin(5f * angle + 0.6f) + 0.11f * Mathf.Sin(8f * angle + 2.1f) + 0.06f * Mathf.Sin(13f * angle);
            return Mathf.SmoothStep(0f, 1f, (edge - r) / 0.22f);
        }
    }
}
