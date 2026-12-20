using AlicesLastHope.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용(Step 8 사용자 검수 전용): 3.5m/s 걷기 모션 A/B 비교. Ctrl+Shift+V로 Animator Controller를 바꾼다.
    /// A(기본) = Run_F 약 1.25배, B(비교) = Walk_F 약 1.8배. 이동 물리·입력은 바꾸지 않는다.
    /// Unity Editor와 Development Build에서만 동작한다(출시 빌드에서는 Awake에서 스스로 꺼진다). 최종 게임 설정 메뉴가 아니다.
    /// 키: 게임 키와 기존 개발 키(Ctrl+F1~F12, Ctrl+Shift+U/G/H/B/N/M/P/Y/X/O/J/K)와 겹치지 않는 Ctrl+Shift+V.
    /// </summary>
    public sealed class DevLocomotionCompare : MonoBehaviour
    {
        [SerializeField] PlayerAnimatorBridge bridge;
        [Tooltip("비교용 B안 컨트롤러(Walk_F 1.8배). 비우면 기능이 꺼진다.")]
        [SerializeField] RuntimeAnimatorController variantB;

        RuntimeAnimatorController variantA;
        float labelUntil;

        public bool UsingVariantB { get; private set; }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false;
            if (bridge == null) bridge = GetComponent<PlayerAnimatorBridge>();
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || !k.vKey.wasPressedThisFrame) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            Toggle();
        }

        public void Toggle()
        {
            var animator = bridge != null ? bridge.Animator : null;
            if (animator == null || variantB == null) return;
            if (variantA == null) variantA = animator.runtimeAnimatorController;
            UsingVariantB = !UsingVariantB;
            animator.runtimeAnimatorController = UsingVariantB ? variantB : variantA;
            labelUntil = Time.unscaledTime + 2.5f;
            Debug.Log("[DevLocomotionCompare] walk motion " + (UsingVariantB ? "B (Walk_F x1.8)" : "A (Run_F x1.25)"));
        }

        void OnGUI()
        {
            if (!UsingVariantB && Time.unscaledTime > labelUntil) return;
            GUI.Label(new Rect(12, Screen.height - 36, 520, 24), UsingVariantB ? "걷기 비교 B안 (Walk_F x1.8) — Ctrl+Shift+V로 A안 복귀" : "걷기 A안 (Run_F x1.25, 기본)");
        }
    }
}
