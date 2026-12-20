using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 적 사망 표시(Step 10, D9): 쓰러짐 시간이 지나면 자식 렌더러를 이 적 전용 복제 머티리얼(URP Lit 반투명)로 바꿔 알파를 줄이고, 끝나면 루트를 제거한다.
    /// 원본 sharedMaterial과 <c>CameraProximityFade</c>는 건드리지 않는다. 복제본은 이 컴포넌트가 파괴될 때 함께 해제한다.
    /// URP Lit 속성(_Surface, _BaseColor)이 없는 셰이더는 투명화 대신 페이드 끝에 숨긴다.
    /// </summary>
    public sealed class EnemyDeathFade : MonoBehaviour
    {
        static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        static readonly int BlendId = Shader.PropertyToID("_Blend");
        static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
        static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
        static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        readonly List<Material> copies = new();
        readonly List<(Material mat, Color color)> faded = new();
        Renderer[] renderers;
        float delay, duration, elapsed;
        bool running, swapped;

        public bool Running => running;
        /// <summary>현재 불투명도(1 → 0).</summary>
        public float Opacity { get; private set; } = 1f;
        public int CopyCount => copies.Count;

        /// <summary>delay초 뒤 fadeTime초 동안 투명화하고 제거한다. 다시 불러도 처음 한 번만 적용한다.</summary>
        public void Begin(float delaySeconds, float fadeSeconds)
        {
            if (running) return;
            running = true;
            delay = Mathf.Max(0f, delaySeconds);
            duration = Mathf.Max(0f, fadeSeconds);
            elapsed = 0f;
        }

        void Update()
        {
            if (!running) return;
            elapsed += Time.deltaTime;
            if (elapsed < delay) return;
            if (!swapped) Swap();
            float k = duration > 1e-4f ? Mathf.Clamp01((elapsed - delay) / duration) : 1f;
            Opacity = 1f - k;
            foreach (var (mat, color) in faded)
            {
                if (mat == null) continue;
                var c = color;
                c.a *= Opacity;
                mat.SetColor(BaseColorId, c);
            }
            if (k >= 1f)
            {
                running = false;
                Destroy(gameObject);
            }
        }

        void Swap()
        {
            swapped = true;
            renderers = GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                var shared = r.sharedMaterials;
                bool supported = shared.Length > 0;
                foreach (var m in shared) supported &= m != null && m.HasProperty(SurfaceId) && m.HasProperty(BaseColorId);
                if (!supported) continue; // 끝에 루트와 함께 사라진다
                var mats = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++)
                {
                    var m = new Material(shared[i]) { name = shared[i].name + " (Death Fade)", hideFlags = HideFlags.DontSave };
                    var c = m.GetColor(BaseColorId);
                    MakeTransparent(m);
                    copies.Add(m);
                    faded.Add((m, c));
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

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

        void OnDestroy()
        {
            foreach (var m in copies) if (m != null) Destroy(m);
            copies.Clear();
            faded.Clear();
        }
    }
}
