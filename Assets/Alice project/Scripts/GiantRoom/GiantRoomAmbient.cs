// 거인방 방 안 간접광(라이트 프로브).
// 구운 프로브는 천장이 뚫려 있던 때의 하늘빛이 섞여서 난로 쪽이 오히려 어둡고 먼 곳이 밝았음 → 그대로 쓰면 이질적.
// 그래서 방 안 프로브를 다음으로 다시 만듦 (원본 값은 originalProbes 파일에 보관, 매번 원본에서 계산하므로 여러 번 적용돼도 같음):
//   침수 전: 원본 × dryBase (아주 약하게) + 난로 불빛이 방에 튕겨 퍼지는 빛 (난로에서 멀어질수록 약해짐, 불빛 색)
//   침수 후: 원본 × floodedBase (난로 불은 꺼짐)
//   침대방(x > bedroomMinX)은 난로에서 멀어 어두우므로 bedroomBoost 만큼 따뜻한 간접광을 더함 (문턱에서 서서히)
// GiantRoomState 가 침수 전/후 전환 때 ApplyState 를 부름.
using UnityEngine;
using UnityEngine.Rendering;

namespace AliceGiantRoom
{
    [ExecuteAlways]
    public class GiantRoomAmbient : MonoBehaviour
    {
        public Bounds interior = new Bounds(new Vector3(-18f, 1.7f, 26.25f), new Vector3(76f, 32f, 51f));
        [Tooltip("구운 원본 프로브 값 (방 안 것만). 라이트 프로브를 새로 구우면 CaptureOriginal 로 다시 저장")]
        public TextAsset originalProbes;

        [Header("침수 전: 난로 불빛 기준")]
        [Range(0f, 0.5f)] public float dryBase = 0.05f;
        public Light fireLight;
        [Tooltip("난로 바로 앞 간접광 세기")]
        public float fireBounce = 0.8f;
        [Tooltip("이 거리(m)에서 간접광이 절반으로 줄어듦")]
        public float fireHalfDistance = 11f;
        public Color fireBounceColor = new Color(1f, 0.6f, 0.32f);
        [Range(0f, 1f), Tooltip("간접광 중 난로 방향에서 오는 비율 (나머지는 사방에서 고르게)")]
        public float fireDirectional = 0.5f;

        [Header("침대방 보정 (벽 x > bedroomMinX 쪽)")]
        public float bedroomMinX = -6f;
        [Tooltip("침대방에 더하는 간접광 세기 (0 = 보정 없음)")]
        public float bedroomBoost = 0.06f;
        public Color bedroomColor = new Color(1f, 0.8f, 0.6f);
        [Tooltip("문턱에서 이 폭(m)에 걸쳐 서서히 섞임")]
        public float bedroomBlend = 3f;

        [Header("침수 후")]
        [Range(0f, 1f)] public float floodedBase = 0.15f;

        [SerializeField, HideInInspector] bool flooded;

        int[] idx; SphericalHarmonicsL2[] orig; int origProbeCount = -1;

        void OnEnable() { ApplyState(flooded); }
        void OnValidate() { ApplyState(flooded); }

        bool LoadOriginal()
        {
            if (orig != null) return true;
            if (originalProbes == null) return false;
            var b = originalProbes.bytes; if (b == null || b.Length < 8) return false;
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(b)))
            {
                origProbeCount = r.ReadInt32(); int n = r.ReadInt32();
                idx = new int[n]; orig = new SphericalHarmonicsL2[n];
                for (int i = 0; i < n; i++)
                {
                    idx[i] = r.ReadInt32(); var s = new SphericalHarmonicsL2();
                    for (int c = 0; c < 3; c++) for (int k = 0; k < 9; k++) s[c, k] = r.ReadSingle();
                    orig[i] = s;
                }
            }
            return true;
        }

        public void ApplyState(bool isFlooded)
        {
            flooded = isFlooded;
            var lp = LightmapSettings.lightProbes; if (lp == null || !LoadOriginal()) return;
            var pos = lp.positions; var sh = lp.bakedProbes;
            if (pos == null || sh == null || pos.Length != origProbeCount) return;   // 프로브가 다시 구워졌으면 CaptureOriginal 필요
            Vector3 fp = fireLight ? fireLight.transform.position : Vector3.zero;
            Color fc = fireBounceColor.linear;
            for (int i = 0; i < idx.Length; i++)
            {
                int j = idx[i];
                var s = orig[i] * (flooded ? floodedBase : dryBase);
                if (!flooded && fireLight != null)
                {
                    var d = fp - pos[j]; float dist = d.magnitude;
                    float x = dist / Mathf.Max(0.1f, fireHalfDistance);
                    float I = fireBounce / (1f + x * x);
                    if (dist > 0.01f) s.AddDirectionalLight(d / dist, fc, I * fireDirectional);
                    s.AddAmbientLight(fc * (I * (1f - fireDirectional)));
                }
                if (bedroomBoost > 0f)
                {
                    float w = Mathf.Clamp01((pos[j].x - bedroomMinX) / Mathf.Max(0.01f, bedroomBlend) + 0.5f);
                    w = w * w * (3f - 2f * w);
                    if (w > 0f) s.AddAmbientLight(bedroomColor.linear * (bedroomBoost * w));
                }
                sh[j] = s;
            }
            lp.bakedProbes = sh;
        }

#if UNITY_EDITOR
        // 지금 프로브 값을 '원본'으로 저장 (currentScale: 지금 값에 이미 곱해져 있는 배수 → 나눠서 원본 복원)
        public void CaptureOriginal(string assetPath, float currentScale = 1f)
        {
            var lp = LightmapSettings.lightProbes; if (lp == null) return;
            var pos = lp.positions; var sh = lp.bakedProbes;
            var list = new System.Collections.Generic.List<int>();
            for (int i = 0; i < pos.Length; i++) if (interior.Contains(pos[i])) list.Add(i);
            using (var ms = new System.IO.MemoryStream())
            using (var w = new System.IO.BinaryWriter(ms))
            {
                w.Write(pos.Length); w.Write(list.Count);
                float k = 1f / Mathf.Max(1e-6f, currentScale);
                foreach (var i in list) { w.Write(i); for (int c = 0; c < 3; c++) for (int j = 0; j < 9; j++) w.Write(sh[i][c, j] * k); }
                System.IO.File.WriteAllBytes(assetPath, ms.ToArray());
            }
            UnityEditor.AssetDatabase.ImportAsset(assetPath);
            originalProbes = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
            orig = null; UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        // 라이트 프로브를 새로 구운 뒤 호출 (GiantRoomLighting): 새 값을 원본으로 저장하고 다시 적용
        public void ResetReference()
        {
#if UNITY_EDITOR
            var path = originalProbes ? UnityEditor.AssetDatabase.GetAssetPath(originalProbes) : "Assets/Alice project/3. Objects/GiantRoom/GR_InteriorProbes_Original.bytes";
            CaptureOriginal(path, 1f);
#endif
            ApplyState(flooded);
        }
    }
}
