using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// 패링 섬광 후보 3종과 성공 불꽃을 만든다. 직접 그린 빛 그림(T_ParryFx_*)을 파티클 여러 겹으로 겹친다.
    /// 밝기가 1을 넘는 층은 Bloom이 켜진 화면에서 더 번져 보인다. 이미 있는 프리팹과 재질은 덮어쓰지 않는다.
    /// </summary>
    public static class ParryFxBuilder
    {
        const string Art = "Assets/_Game/Art/Combat";
        const string Prefabs = "Assets/_Game/Prefabs/Combat";
        const string SuccessName = "FX_ParrySuccess_Burst";

        /// <summary>빛 한 겹. 크기는 m, 시간은 s.</summary>
        internal sealed class Layer
        {
            public string Texture;
            public Vector2 Size, Life, Speed;
            public bool Additive = true, RandomRotation;
            public int Count = 1;
            public float MinScale = 1f, Rotation, Brightness = 1f, Alpha = 1f, Radius, Stretch, Gravity;
            public AnimationCurve Width, Height, Fade;
            public Color Tint = Color.white;
        }

        static Layer[] CrossFlash() => new[]
        {
            new Layer { Texture = "Glow", Size = new Vector2(2.9f, 2.9f), Life = new Vector2(0.28f, 0.28f), Additive = false, Width = Curve(0f, 0.6f, 0.4f, 1f, 1f, 1.1f), Fade = Curve(0f, 1f, 0.25f, 0.8f, 1f, 0f) },
            new Layer { Texture = "Ray", Size = new Vector2(4.4f, 0.34f), Life = new Vector2(0.26f, 0.26f), Brightness = 2.2f, Width = Curve(0f, 0.25f, 0.35f, 1f, 1f, 1.1f), Height = Curve(0f, 1f, 0.3f, 0.7f, 1f, 0.12f) },
            new Layer { Texture = "Ray", Size = new Vector2(3.6f, 0.34f), Life = new Vector2(0.26f, 0.26f), Rotation = 90f, Brightness = 2.2f, Width = Curve(0f, 0.25f, 0.35f, 1f, 1f, 1.1f), Height = Curve(0f, 1f, 0.3f, 0.7f, 1f, 0.12f) },
            new Layer { Texture = "Burst", Size = new Vector2(1.7f, 1.7f), Life = new Vector2(0.16f, 0.16f), RandomRotation = true, Brightness = 1.8f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Dot", Size = new Vector2(0.9f, 0.9f), Life = new Vector2(0.11f, 0.11f), Brightness = 3f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Dot", Size = new Vector2(0.075f, 0.075f), Life = new Vector2(0.12f, 0.24f), Count = 22, MinScale = 0.5f, Brightness = 2.5f, Speed = new Vector2(3.5f, 7f), Radius = 0.15f, Stretch = 6f },
        };

        static Layer[] StarBurst() => new[]
        {
            new Layer { Texture = "Glow", Size = new Vector2(2.4f, 2.4f), Life = new Vector2(0.26f, 0.26f), Additive = false, Alpha = 0.95f, Width = Curve(0f, 0.6f, 0.4f, 1f, 1f, 1.1f), Fade = Curve(0f, 1f, 0.25f, 0.8f, 1f, 0f) },
            new Layer { Texture = "Burst", Size = new Vector2(2f, 2f), Life = new Vector2(0.17f, 0.17f), RandomRotation = true, Brightness = 1.7f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Dot", Size = new Vector2(0.7f, 0.7f), Life = new Vector2(0.12f, 0.12f), Brightness = 3f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Dot", Size = new Vector2(0.075f, 0.075f), Life = new Vector2(0.14f, 0.3f), Count = 34, MinScale = 0.4f, Brightness = 2.5f, Speed = new Vector2(3f, 7.5f), Radius = 0.12f, Stretch = 7f, Gravity = 0.8f },
            new Layer { Texture = "Twinkle", Size = new Vector2(0.22f, 0.22f), Life = new Vector2(0.18f, 0.34f), Count = 7, MinScale = 0.5f, Brightness = 2f, Speed = new Vector2(1.5f, 3f), Radius = 0.2f },
        };

        static Layer[] Stardust() => new[]
        {
            new Layer { Texture = "Glow", Size = new Vector2(2.1f, 2.1f), Life = new Vector2(0.3f, 0.3f), Additive = false, Alpha = 0.8f, Width = Curve(0f, 0.6f, 0.4f, 1f, 1f, 1.1f), Fade = Curve(0f, 1f, 0.25f, 0.8f, 1f, 0f) },
            new Layer { Texture = "Spike", Size = new Vector2(2f, 0.42f), Life = new Vector2(0.26f, 0.26f), Brightness = 2.2f, Width = Curve(0f, 0.3f, 0.3f, 1f, 1f, 0.6f), Height = Curve(0f, 1f, 0.3f, 1f, 1f, 0.3f) },
            new Layer { Texture = "Spike", Size = new Vector2(2.8f, 0.42f), Life = new Vector2(0.26f, 0.26f), Rotation = 90f, Brightness = 2.2f, Width = Curve(0f, 0.3f, 0.3f, 1f, 1f, 0.6f), Height = Curve(0f, 1f, 0.3f, 1f, 1f, 0.3f) },
            new Layer { Texture = "Spike", Size = new Vector2(1f, 0.22f), Life = new Vector2(0.16f, 0.16f), Rotation = 45f, Brightness = 1.6f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Spike", Size = new Vector2(1f, 0.22f), Life = new Vector2(0.16f, 0.16f), Rotation = 135f, Brightness = 1.6f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Dot", Size = new Vector2(0.7f, 0.7f), Life = new Vector2(0.14f, 0.14f), Brightness = 2.5f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
            new Layer { Texture = "Twinkle", Size = new Vector2(0.26f, 0.26f), Life = new Vector2(0.2f, 0.42f), Count = 14, MinScale = 0.35f, Brightness = 2f, Speed = new Vector2(1f, 3f), Radius = 0.2f, Gravity = 0.35f },
        };

        /// <summary>퍼펙트 패링 불꽃: 큰 노란 십자와 튀는 별.</summary>
        static Layer[] PerfectBurst() => CrossFlash().Concat(StarBurst().Where(l => l.Count > 1)).ToArray();

        /// <summary>일반 패링 불꽃: 십자 빛줄기 없이 작은 불꽃만. 색을 못 보아도 모양으로 구분된다.</summary>
        static Layer[] NormalBurst(Color tint)
        {
            var layers = new[]
            {
                new Layer { Texture = "SilverGlow", Size = new Vector2(1.2f, 1.2f), Life = new Vector2(0.2f, 0.2f), Additive = false, Alpha = 0.7f, Width = Curve(0f, 0.6f, 0.4f, 1f, 1f, 1.1f), Fade = Curve(0f, 1f, 0.3f, 0.7f, 1f, 0f) },
                new Layer { Texture = "SilverBurst", Size = new Vector2(0.8f, 0.8f), Life = new Vector2(0.12f, 0.12f), RandomRotation = true, Brightness = 1.8f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.7f) },
                new Layer { Texture = "SilverDot", Size = new Vector2(0.06f, 0.06f), Life = new Vector2(0.12f, 0.24f), Count = 10, MinScale = 0.5f, Brightness = 2f, Speed = new Vector2(2f, 4.5f), Radius = 0.1f, Stretch = 5f },
            };
            foreach (var l in layers) l.Tint = tint;
            return layers;
        }

        /// <summary>두 층위의 불꽃을 넣는다. 이미 들어 있으면 아무것도 바꾸지 않는다.</summary>
        static bool AddColors(ParryTuning tuning)
        {
            if (tuning.colors.Length > 0) return false;
            var normal = Ensure("FX_ParryNormal_Gold", NormalBurst(new Color(1f, 0.74f, 0.2f)), 1.2f, true);
            var perfect = Ensure(SuccessName, PerfectBurst(), 1.5f, true);
            if (normal == null || perfect == null) return false;
            tuning.colors = new[] { new ParryColorPreset { label = "일반 작은 노랑, 퍼펙트 큰 노란 십자", normal = normal, perfect = perfect } };
            EditorUtility.SetDirty(tuning);
            return true;
        }

        // 앨리스 타격 불꽃. 노란색은 패링 신호이므로 은색을 쓴다.

        /// <summary>가: 가는 빛살이 짧게 튄다.</summary>
        internal static Layer[] SharpHit() => new[]
        {
            new Layer { Texture = "SilverBurst", Size = new Vector2(0.9f, 0.9f), Life = new Vector2(0.09f, 0.09f), RandomRotation = true, Brightness = 1.6f, Width = Curve(0f, 0.5f, 0.3f, 1f, 1f, 0.6f) },
            new Layer { Texture = "SilverDot", Size = new Vector2(0.045f, 0.045f), Life = new Vector2(0.08f, 0.16f), Count = 12, MinScale = 0.5f, Brightness = 2f, Speed = new Vector2(3f, 6f), Radius = 0.08f, Stretch = 8f },
        };

        /// <summary>나: 큰 폭발빛과 굵은 불꽃이 아래로 떨어진다.</summary>
        internal static Layer[] HeavyHit() => new[]
        {
            new Layer { Texture = "SilverGlow", Size = new Vector2(1.5f, 1.5f), Life = new Vector2(0.2f, 0.2f), Additive = false, Alpha = 0.8f, Width = Curve(0f, 0.5f, 0.3f, 1f, 1f, 1.15f), Fade = Curve(0f, 1f, 0.3f, 0.7f, 1f, 0f) },
            new Layer { Texture = "SilverBurst", Size = new Vector2(1.3f, 1.3f), Life = new Vector2(0.15f, 0.15f), RandomRotation = true, Brightness = 1.8f, Width = Curve(0f, 0.45f, 0.25f, 1f, 1f, 0.8f) },
            new Layer { Texture = "SilverDot", Size = new Vector2(0.7f, 0.7f), Life = new Vector2(0.09f, 0.09f), Brightness = 2.2f, Width = Curve(0f, 0.6f, 0.3f, 1f, 1f, 0.6f) },
            new Layer { Texture = "SilverDot", Size = new Vector2(0.07f, 0.07f), Life = new Vector2(0.15f, 0.32f), Count = 18, MinScale = 0.5f, Brightness = 2f, Speed = new Vector2(2f, 5.5f), Radius = 0.1f, Stretch = 5f, Gravity = 1.2f },
        };

        /// <summary>다: 작은 반짝임이 퐁 하고 퍼진다.</summary>
        internal static Layer[] BouncyHit() => new[]
        {
            new Layer { Texture = "SilverGlow", Size = new Vector2(1f, 1f), Life = new Vector2(0.18f, 0.18f), Additive = false, Alpha = 0.6f, Width = Curve(0f, 0.5f, 0.3f, 1f, 1f, 1.1f), Fade = Curve(0f, 1f, 0.3f, 0.7f, 1f, 0f) },
            new Layer { Texture = "SilverTwinkle", Size = new Vector2(0.7f, 0.7f), Life = new Vector2(0.14f, 0.14f), Brightness = 1.8f, Width = Curve(0f, 0.4f, 0.3f, 1f, 1f, 0.3f) },
            new Layer { Texture = "SilverTwinkle", Size = new Vector2(0.24f, 0.24f), Life = new Vector2(0.2f, 0.4f), Count = 9, MinScale = 0.4f, Brightness = 1.6f, Speed = new Vector2(1.2f, 2.6f), Radius = 0.1f, Gravity = 0.4f },
        };

        /// <summary>숟가락 잔상에서 떨어지는 작은 은빛 반짝임.</summary>
        internal static Layer[] TrailSparkle() => new[]
        {
            new Layer { Texture = "SilverTwinkle", Size = new Vector2(0.13f, 0.13f), Life = new Vector2(0.14f, 0.3f), Count = 160, MinScale = 0.35f, Brightness = 1.6f, RandomRotation = true, Gravity = 0.25f },
        };

        /// <summary>잔상 띠 재질: 길이 방향으로 이어지는 그림, 양면, 알파 혼합.</summary>
        internal static Material EnsureTrailMaterial(string texture)
        {
            var m = EnsureMaterial(texture, 1f, false);
            if (m == null || m.GetFloat("_Cull") == (float)CullMode.Off) return m;
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{Art}/Textures/T_ParryFx_{texture}.png");
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            m.SetFloat("_Cull", (float)CullMode.Off);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>조정 데이터에 새 후보를 넣는다. 이미 들어 있으면 아무것도 바꾸지 않는다.</summary>
        internal static bool AddTo(ParryTuning tuning)
        {
            bool flashes = AddFlashes(tuning);
            return AddColors(tuning) || flashes;
        }

        static bool AddFlashes(ParryTuning tuning)
        {
            if (tuning.flashPresets.Any(p => p.prefab != null && p.prefab.name == "FX_ParryFlash_Cross")) return false;
            var fresh = new List<ParryFlashPreset>
            {
                new ParryFlashPreset { label = "1. 십자 섬광", prefab = Ensure("FX_ParryFlash_Cross", CrossFlash(), 1f, false) },
                new ParryFlashPreset { label = "2. 별꽃 폭죽", prefab = Ensure("FX_ParryFlash_StarBurst", StarBurst(), 1f, false) },
                new ParryFlashPreset { label = "3. 별가루", prefab = Ensure("FX_ParryFlash_Stardust", Stardust(), 1f, false) },
            };
            if (fresh.Any(p => p.prefab == null)) return false;
            tuning.flashPresets = fresh.ToArray();
            tuning.defaultFlash = 0;
            if (tuning.successEffect == null)
            {
                var success = Ensure(SuccessName, PerfectBurst(), 1.5f, true);
                if (success != null) tuning.successEffect = success;
            }
            EditorUtility.SetDirty(tuning);
            return true;
        }

        /// <param name="slower">재생 시간 배율. 성공 불꽃은 조금 더 오래 보인다.</param>
        internal static ParticleSystem Ensure(string name, Layer[] layers, float slower, bool realTime)
        {
            string path = $"{Prefabs}/{name}.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<ParticleSystem>(path);
            if (existing != null) return existing;
            var materials = layers.Select(l => EnsureMaterial(l.Texture, l.Brightness, l.Additive)).ToArray();
            if (materials.Any(m => m == null)) return null;
            PlayerPrototypeBuilder.EnsureFolder(Prefabs);
            var root = new GameObject(name);
            try
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    var go = root;
                    if (i > 0)
                    {
                        go = new GameObject($"{i} {layers[i].Texture}");
                        go.transform.SetParent(root.transform, false);
                    }
                    Build(go.AddComponent<ParticleSystem>(), layers[i], materials[i], i, slower, realTime);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
            return AssetDatabase.LoadAssetAtPath<ParticleSystem>(path);
        }

        static void Build(ParticleSystem ps, Layer l, Material material, int order, float slower, bool realTime)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.5f;
            main.simulationSpeed = 1f / slower;
            main.useUnscaledTime = realTime;
            main.startLifetime = new ParticleSystem.MinMaxCurve(l.Life.x, l.Life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(l.Speed.x, l.Speed.y);
            main.gravityModifier = l.Gravity;
            main.maxParticles = l.Count;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // 움직이는 손을 따라간다
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startColor = new Color(l.Tint.r, l.Tint.g, l.Tint.b, l.Alpha); // 파티클 색은 1에서 잘리므로 밝기는 재질로 준다
            if (l.Count == 1)
            {
                main.startSize3D = true;
                main.startSizeX = l.Size.x;
                main.startSizeY = l.Size.y;
                main.startSizeZ = 1f;
            }
            else main.startSize = new ParticleSystem.MinMaxCurve(l.Size.x * l.MinScale, l.Size.x);
            main.startRotation = l.RandomRotation ? new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI) : new ParticleSystem.MinMaxCurve(l.Rotation * Mathf.Deg2Rad);

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)l.Count) });

            var shape = ps.shape;
            shape.enabled = l.Radius > 0f;
            if (shape.enabled)
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = l.Radius;
            }

            if (l.Width != null)
            {
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.separateAxes = true;
                size.x = new ParticleSystem.MinMaxCurve(1f, l.Width);
                size.y = new ParticleSystem.MinMaxCurve(1f, l.Height ?? l.Width);
                size.z = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
            }

            var fade = l.Fade ?? Curve(0f, 1f, 0.4f, 1f, 1f, 0f);
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                fade.keys.Select(k => new GradientAlphaKey(k.value, k.time)).ToArray());
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.minParticleSize = 0f;
            r.maxParticleSize = 10f;
            r.sortingOrder = order;
            if (l.Stretch > 0f)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0f;
                r.lengthScale = l.Stretch;
            }
        }

        static AnimationCurve Curve(params float[] timeValue)
        {
            var keys = new Keyframe[timeValue.Length / 2];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(timeValue[2 * i], timeValue[2 * i + 1], 0f, 0f);
            return new AnimationCurve(keys);
        }

        /// <summary>
        /// 그림을 투명한 2D 텍스처로 가져온다. guid만 있는 .meta는 큐브맵으로 들어와 재질에 연결되지 않으므로 모양을 직접 정한다.
        /// 연결할 수 없으면 흰 네모로 보이는 효과를 만들지 않도록 오류를 남기고 null을 준다.
        /// </summary>
        internal static Texture2D ImportPicture(string path, int maxSize)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) { Debug.LogError("[ParryFxBuilder] missing " + path); return null; }
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = maxSize;
            importer.SaveAndReimport();
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (picture == null) Debug.LogError("[ParryFxBuilder] not a 2D texture: " + path);
            return picture;
        }

        static Material EnsureMaterial(string texture, float brightness, bool additive)
        {
            string name = $"M_ParryFx_{texture}_{Mathf.RoundToInt(brightness * 10f):00}";
            string texturePath = $"{Art}/Textures/T_ParryFx_{texture}.png", materialPath = $"{Art}/Materials/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (existing != null && existing.GetTexture("_BaseMap") != null) return existing;
            var picture = ImportPicture(texturePath, 1024);
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (picture == null) return null;
            if (existing != null)
            {
                existing.SetTexture("_BaseMap", picture);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            if (shader == null) { Debug.LogError("[ParryFxBuilder] missing URP Particles/Unlit shader"); return null; }
            PlayerPrototypeBuilder.EnsureFolder(Art + "/Materials");
            var m = new Material(shader) { name = name };
            m.SetTexture("_BaseMap", picture);
            // 재질 색은 선형 공간으로 바뀌어 들어가므로 미리 되돌려 brightness배가 되게 한다.
            m.SetColor("_BaseColor", new Color(brightness, brightness, brightness, 1f).gamma);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(m, materialPath);
            return m;
        }
    }
}
