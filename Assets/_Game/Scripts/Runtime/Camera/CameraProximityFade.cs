using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.PlayerCamera
{
    /// <summary>
    /// 카메라가 회전 중심에 가까워지면 자식 Renderer를 점진적으로 반투명하게 만든다.
    /// 원본 머티리얼과 sharedMaterials는 바꾸지 않는다. 반투명 동안만 렌더러별 복제 머티리얼을 쓰고,
    /// 불투명으로 돌아오면 원본 sharedMaterials를 다시 지정한다. 복제본은 렌더러당 한 번만 만들고 파괴 시 정리한다.
    /// URP Lit 계열(_Surface, _BaseColor)만 실제 반투명을 지원한다. 그 외 셰이더는 경고 후 그림자만 남기고 숨긴다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class CameraProximityFade : MonoBehaviour
    {
        [SerializeField] PlayerCameraTuning tuning;
        [Tooltip("거리 측정 기준점. 비우면 부모 계층의 CameraPivot.")]
        [SerializeField] Transform pivot;
        [Tooltip("비우면 Camera.main.")]
        [SerializeField] Camera targetCamera;

        static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        static readonly int BlendId = Shader.PropertyToID("_Blend");
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
        static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
        static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        sealed class Entry
        {
            public Renderer renderer;
            public Material[] originals;
            public Material[] faded;
            public Color[] baseColors;
            public ShadowCastingMode shadowMode;
            public bool supported;
            public bool usingFaded;
        }

        readonly List<Entry> entries = new();
        float opacity = 1f;

        public float CurrentOpacity => opacity;
        /// <summary>현재까지 만든 복제 머티리얼 수. 반복 전환에도 늘어나지 않아야 한다.</summary>
        public int CreatedMaterialCount { get; private set; }

        void Awake()
        {
            if (pivot == null)
            {
                var root = transform.root;
                pivot = root.Find("CameraPivot");
            }
            Collect();
        }

        /// <summary>자식 Renderer 목록을 다시 수집한다. 시각 모델을 교체한 뒤 호출한다.</summary>
        public void Collect()
        {
            RestoreAll();
            DestroyCopies();
            entries.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var originals = r.sharedMaterials;
                bool supported = originals.Length > 0;
                foreach (var m in originals)
                    supported &= m != null && m.HasProperty(SurfaceId) && m.HasProperty(BaseColorId);
                if (!supported)
                    Debug.LogWarning($"[CameraProximityFade] '{r.name}' uses a shader without URP Lit transparency " +
                                     "properties. It will be hidden (shadows only) instead of faded.", r);
                entries.Add(new Entry { renderer = r, originals = originals, supported = supported, shadowMode = r.shadowCastingMode });
            }
        }

        public void SetTuning(PlayerCameraTuning newTuning) => tuning = newTuning;
        public void SetCamera(Camera cam) => targetCamera = cam;

        void LateUpdate()
        {
            if (tuning == null || pivot == null) return;
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;
            float distance = Vector3.Distance(cam.transform.position, pivot.position);
            float target = tuning.TargetOpacity(distance);
            float rate = (1f - tuning.minOpacity) / tuning.fadeTime;
            opacity = Mathf.MoveTowards(opacity, target, rate * Time.deltaTime);
            Apply(opacity);
        }

        void Apply(float alpha)
        {
            bool opaque = alpha >= 0.999f;
            foreach (var e in entries)
            {
                if (e.renderer == null) continue;
                if (!e.supported)
                {
                    e.renderer.shadowCastingMode = alpha < 0.65f ? ShadowCastingMode.ShadowsOnly : e.shadowMode;
                    continue;
                }
                if (opaque)
                {
                    if (e.usingFaded)
                    {
                        e.renderer.sharedMaterials = e.originals;
                        e.usingFaded = false;
                    }
                    continue;
                }
                EnsureCopies(e);
                for (int i = 0; i < e.faded.Length; i++)
                {
                    var c = e.baseColors[i];
                    c.a *= alpha;
                    e.faded[i].SetColor(BaseColorId, c);
                }
                if (!e.usingFaded)
                {
                    e.renderer.sharedMaterials = e.faded;
                    e.usingFaded = true;
                }
            }
        }

        void EnsureCopies(Entry e)
        {
            if (e.faded != null) return;
            e.faded = new Material[e.originals.Length];
            e.baseColors = new Color[e.originals.Length];
            for (int i = 0; i < e.originals.Length; i++)
            {
                var m = new Material(e.originals[i]) { name = e.originals[i].name + " (Fade)", hideFlags = HideFlags.DontSave };
                e.baseColors[i] = m.GetColor(BaseColorId);
                MakeTransparent(m);
                e.faded[i] = m;
                CreatedMaterialCount++;
            }
        }

        /// <summary>URP Lit 머티리얼을 알파 블렌딩 반투명으로 설정한다.</summary>
        static void MakeTransparent(Material m)
        {
            m.SetFloat(SurfaceId, 1f);
            if (m.HasProperty(BlendId)) m.SetFloat(BlendId, 0f);
            m.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
            m.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty(SrcBlendAlphaId)) m.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
            if (m.HasProperty(DstBlendAlphaId)) m.SetFloat(DstBlendAlphaId, (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat(ZWriteId, 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
        }

        void RestoreAll()
        {
            foreach (var e in entries)
            {
                if (e.renderer == null) continue;
                if (e.usingFaded) e.renderer.sharedMaterials = e.originals;
                e.usingFaded = false;
                e.renderer.shadowCastingMode = e.shadowMode;
            }
            opacity = 1f;
        }

        void DestroyCopies()
        {
            foreach (var e in entries)
            {
                if (e.faded == null) continue;
                foreach (var m in e.faded)
                {
                    if (m == null) continue;
                    if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
                }
                e.faded = null;
            }
        }

        void OnDisable() => RestoreAll();

        void OnDestroy()
        {
            RestoreAll();
            DestroyCopies();
        }
    }
}
