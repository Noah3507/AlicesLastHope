using AlicesLastHope.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>패링 성공 반응 후보 바꾸기(시험 씬 전용). 작은따옴표 : 인형 휘청임, 슬래시 : 화면 흔들림, 등호 : 슬로우모션 중 일렁임과 줌인, 백스페이스 : 세 연출의 세기. Development Build·에디터에서만 동작한다.</summary>
    public sealed class DevParryReactionTools : MonoBehaviour
    {
        [SerializeField] ParryReactionFeedback feedback;

        [SerializeField] ParrySlowLens lens;

        GUIStyle style;

        public void Configure(ParryReactionFeedback value, ParrySlowLens slowLens)
        {
            feedback = value;
            lens = slowLens;
        }

        void OnEnable()
        {
            if (!Debug.isDebugBuild || feedback == null || feedback.Tuning == null) enabled = false;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) return;
            if (k.quoteKey.wasPressedThisFrame) feedback.GuardBreakIndex++;
            if (k.slashKey.wasPressedThisFrame) feedback.ShakeIndex++;
            if (k.equalsKey.wasPressedThisFrame && lens != null) lens.Index++;
            if (k.backspaceKey.wasPressedThisFrame) feedback.LevelIndex++;
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            string lensText = lens == null ? "없음 (메뉴를 다시 눌러야 함)" : lens.Tuning.lensShader == null ? "그림 셰이더 빠짐" : lens.Preset.label;
            GUI.Box(new Rect(Screen.width - 440, 282, 430, 96), $"Backspace 세기: {feedback.Level.label}\n' (작은따옴표) 인형 휘청임: {feedback.GuardBreak.label}\n/ (슬래시) 패링 화면: {feedback.Shake.label}\n= (등호) 일렁임과 줌인: {lensText}", style);
        }
    }
}
