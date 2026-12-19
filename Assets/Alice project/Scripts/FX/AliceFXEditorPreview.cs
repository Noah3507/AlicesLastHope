// 편집 화면(Scene/Game 뷰, 플레이 전)에서도 파티클(불, 연기)이 계속 움직이게 미리보기.
// 플레이 중에는 아무것도 안 함(파티클이 원래대로 재생됨).
using UnityEngine;

namespace AliceFX
{
    [ExecuteAlways]
    public class AliceFXEditorPreview : MonoBehaviour
    {
#if UNITY_EDITOR
        ParticleSystem[] systems; double last;

        void OnEnable()
        {
            systems = GetComponentsInChildren<ParticleSystem>(true);
            last = UnityEditor.EditorApplication.timeSinceStartup;
            UnityEditor.EditorApplication.update += Tick;
        }
        void OnDisable() { UnityEditor.EditorApplication.update -= Tick; }

        void Tick()
        {
            if (Application.isPlaying || this == null || !isActiveAndEnabled) return;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - last), 0f, 0.1f); last = now;
            if (systems == null) return;
            foreach (var ps in systems) if (ps) ps.Simulate(dt, false, false, true);
            UnityEditor.SceneView.RepaintAll();
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        }
#endif
    }
}
