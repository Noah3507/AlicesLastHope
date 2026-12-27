using AlicesLastHope.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>공격 잔상 후보 바꾸기(시험 씬 전용). 쉼표 : 앨리스 잔상, 마침표 : 인형 잔상. Development Build·에디터에서만 동작한다.</summary>
    public sealed class DevAttackTrailTools : MonoBehaviour
    {
        [SerializeField] AttackTrailFeedback feedback;

        GUIStyle style;

        public void Configure(AttackTrailFeedback value) => feedback = value;

        void OnEnable()
        {
            if (!Debug.isDebugBuild || feedback == null || feedback.Tuning == null) enabled = false;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) return;
            if (k.commaKey.wasPressedThisFrame) feedback.PresetIndex++;
            if (k.periodKey.wasPressedThisFrame) feedback.EnemyPresetIndex++;
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            GUI.Box(new Rect(Screen.width - 440, 225, 430, 52), $", (쉼표) 앨리스 잔상: {feedback.PresetLabel}\n. (마침표) 인형 잔상: {feedback.EnemyPresetLabel}", style);
        }
    }
}
