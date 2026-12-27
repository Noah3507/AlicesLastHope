using AlicesLastHope.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>공격 무게감 후보 바꾸기(시험 씬 전용). O : 다음 후보. Development Build·에디터에서만 동작한다.</summary>
    public sealed class DevAttackWeightTools : MonoBehaviour
    {
        [SerializeField] AttackWeightFeedback feedback;

        GUIStyle style;

        public void Configure(AttackWeightFeedback value) => feedback = value;

        void OnEnable()
        {
            if (!Debug.isDebugBuild || feedback == null || feedback.Tuning == null) enabled = false;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) return;
            if (k.oKey.wasPressedThisFrame) feedback.PresetIndex++;
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            GUI.Box(new Rect(Screen.width - 440, 190, 430, 30), $"O 공격 무게감: {feedback.PresetLabel}", style);
        }
    }
}
