using AlicesLastHope.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>막는 자세 후보 바꾸기(시험 씬 전용). ; : 다음 자세. Development Build·에디터에서만 동작한다.</summary>
    public sealed class DevParryGuardTools : MonoBehaviour
    {
        [SerializeField] ParryGuardMotion motion;

        GUIStyle style;

        public void Configure(ParryGuardMotion value) => motion = value;

        void OnEnable()
        {
            if (!Debug.isDebugBuild || motion == null || motion.Data == null) enabled = false;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) return;
            if (k.semicolonKey.wasPressedThisFrame) motion.PoseIndex++;
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            GUI.Box(new Rect(Screen.width - 440, 155, 430, 30), $"; 막는 자세: {motion.PoseLabel}", style);
        }
    }
}
