// 마력숲 분위기: 안개 + 초원용 배경 흐림(BackdropBlur) 끄기.
// BackdropBlur 는 초원(챕터 0-1)용인데 공용 렌더러에 걸려 있어 다른 씬에도 적용됨 → 이 컴포넌트가 켜진 동안만 건너뛰게 함(거인방과 같은 방식).
// 안개는 카메라 위치에 따라 바뀜: 숲길에서는 짙고, 집·호수 쪽으로 나오면 서서히 옅어진다.
// 씬의 MagicForest 오브젝트에 붙여 쓰고, 값은 인스펙터에서 바꾸면 바로 보임.
using UnityEngine;

namespace AliceFX
{
    [ExecuteAlways]
    public class MagicForestAtmosphere : MonoBehaviour
    {
        [Header("숲길 안개")]
        public bool fog = true;
        public Color fogColor = new Color(0.64f, 0.60f, 0.69f);
        [Tooltip("카메라에서 이 거리(m)부터 안개가 끼기 시작")] public float fogStart = 1f;
        [Tooltip("이 거리(m)에서 완전히 안개색. 작을수록 짙음")] public float fogEnd = 70f;

        [Header("집·호수 쪽 안개 (더 옅게)")]
        [Tooltip("호수 쪽에서 안개가 시작되는 거리")] public float lakeFogStart = 15f;
        [Tooltip("호수 쪽에서 완전히 안개색이 되는 거리. 클수록 집이 또렷함")] public float lakeFogEnd = 210f;
        [Tooltip("카메라 z 가 이 값보다 작으면 완전히 숲길 안개")] public float forestZ = -98f;
        [Tooltip("카메라 z 가 이 값보다 크면 완전히 호수 안개")] public float lakeZ = -74f;

        static readonly int NoBackdropBlur = Shader.PropertyToID("_AliceNoBackdropBlur");

        void OnEnable()
        {
            Apply();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += EditTick;
#endif
        }
        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditTick;
#endif
            Set(0f); Shader.SetGlobalFloat(NoBackdropBlur, 0f);
        }
        void OnValidate() { if (isActiveAndEnabled) Apply(); }
        void Update() { Shader.SetGlobalFloat(NoBackdropBlur, 1f); }

        public void Apply()
        {
            Shader.SetGlobalFloat(NoBackdropBlur, 1f);
            RenderSettings.fog = fog; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = fogColor; Set(0f);
        }

        // 플레이 중에는 게임 카메라, 편집 중에는 씬 화면 카메라 위치에 맞춘다
        void LateUpdate() { if (Application.isPlaying) Follow(Camera.main); }

        public void Follow(Camera cam)
        {
            if (fog && cam != null) Set(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(forestZ, lakeZ, cam.transform.position.z)));
        }

#if UNITY_EDITOR
        void EditTick()
        {
            if (Application.isPlaying || this == null) return;
            var sv = UnityEditor.SceneView.lastActiveSceneView; if (sv != null) Follow(sv.camera);
        }
#endif

        void Set(float lake)
        {
            RenderSettings.fogStartDistance = Mathf.Lerp(fogStart, lakeFogStart, lake);
            // 거리의 역수로 섞어야 옅어지는 정도가 고르게 느껴짐
            RenderSettings.fogEndDistance = 1f / Mathf.Lerp(1f / Mathf.Max(fogStart + 1f, fogEnd), 1f / Mathf.Max(lakeFogStart + 1f, lakeFogEnd), lake);
        }
    }
}
