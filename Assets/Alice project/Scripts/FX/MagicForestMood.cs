// 마력숲 분위기: 길을 따라 뒤로 갈수록 서서히 어두워진다. 안개의 짙기는 그대로 두고 안개 색만 같이 어두워진다.
// 진행도는 ChasePath 의 WP_ 지점 중 카메라에 가장 가까운 곳으로 정한다 (0 = 시작, 1 = 콜로세움).
// 빛나는 버섯·무늬는 덜 어두워져서 어두운 곳에서 더 도드라진다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AliceFX
{
    [ExecuteAlways, RequireComponent(typeof(MagicForestAtmosphere)), DefaultExecutionOrder(50)]
    public class MagicForestMood : MonoBehaviour
    {
        [Tooltip("0 이면 처음과 똑같이 밝고, 1 이면 끝에서 가장 어두움")][Range(0, 1)] public float strength = 1f;
        [Tooltip("길의 이 지점(0~1)부터 어두워지기 시작")][Range(0, 1)] public float darkStart = 0.15f;
        [Tooltip("길의 이 지점(0~1)에서 가장 어두움")][Range(0, 1)] public float darkEnd = 0.9f;
        [Header("햇빛")]
        public Light sun;
        public float sunBright = 1.114f;
        [Tooltip("가장 어두운 곳의 햇빛 세기")] public float sunDark = 0.38f;
        public Color sunColorBright = Color.white, sunColorDark = new Color(0.72f, 0.78f, 1f);
        [Header("안개 색")]
        [Tooltip("가장 어두운 곳의 안개 색")] public Color fogDark = new Color(0.33f, 0.31f, 0.42f);
        [Header("화면 전체 (노출·색은 볼륨 프로필에서 조절)")]
        public Volume darkVolume;

        MagicForestAtmosphere atm; readonly List<Vector3> way = new List<Vector3>(); float now = -1f;
        public float Darkness => now;

        void OnEnable() { atm = GetComponent<MagicForestAtmosphere>(); CachePath(); now = -1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += EditTick;
#endif
        }
        void OnDisable() {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditTick;
#endif
            Set(0f);
        }

        public void CachePath()
        {
            way.Clear(); var l = new List<Transform>(); foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("WP_")) l.Add(t);
            l.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); foreach (var t in l) way.Add(t.position);
        }

        public float Progress(Vector3 p)
        {
            if (way.Count < 2) return 0f; float best = float.MaxValue, at = 0f; p.y = 0f;
            for (int i = 0; i < way.Count - 1; i++)
            {
                Vector3 a = way[i], b = way[i + 1]; a.y = b.y = 0f; var d = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-4f)); float q = (a + d * t - p).sqrMagnitude;
                if (q < best) { best = q; at = i + t; }
            }
            return at / (way.Count - 1);
        }

        public float Target(Vector3 camPos) => strength * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(darkStart, darkEnd, Progress(camPos)));

        void LateUpdate()
        {
            if (!Application.isPlaying || Camera.main == null) return;
            float t = Target(Camera.main.transform.position); Set(now < 0f ? t : Mathf.MoveTowards(now, t, Time.deltaTime * 0.35f));   // 순간이동해도 확 바뀌지 않게
        }

        public void Set(float k)
        {
            now = k; if (sun != null) { sun.intensity = Mathf.Lerp(sunBright, sunDark, k); sun.color = Color.Lerp(sunColorBright, sunColorDark, k); }
            if (atm != null && atm.fog) RenderSettings.fogColor = Color.Lerp(atm.fogColor, fogDark, k);
            if (darkVolume != null) darkVolume.weight = k;
        }

#if UNITY_EDITOR
        void EditTick()
        {
            if (Application.isPlaying || this == null) return; var sv = UnityEditor.SceneView.lastActiveSceneView; if (sv == null) return;
            float t = Target(sv.camera.transform.position); if (Mathf.Abs(t - now) > 0.002f) Set(t);
        }
#endif
    }
}
