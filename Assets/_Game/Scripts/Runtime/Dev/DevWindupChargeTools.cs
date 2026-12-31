using AlicesLastHope.Enemies;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 태엽 인형 돌진 시험 표시와 후보 바꾸기(시험 씬 전용, 최종 UI 아님). N : 돌진 느낌 바꾸기. L : 부딪힘 피해 바꾸기. Development Build·에디터에서만 동작한다.
    /// 인형을 다시 만들어도(Ctrl+Shift+0) 고른 후보를 유지한다.
    /// </summary>
    public sealed class DevWindupChargeTools : MonoBehaviour
    {
        GUIStyle style;
        WindupChargeMover mover;
        int index = -1, damage = -1;
        int dashes, misses;
        WindupChargePhase lastPhase;

        void Update()
        {
            if (!Debug.isDebugBuild) { enabled = false; return; }
            if (mover == null)
            {
                mover = FindAnyObjectByType<WindupChargeMover>();
                if (mover == null || mover.Tuning == null) { mover = null; return; }
                if (index >= 0) mover.PresetIndex = index;
                if (damage >= 0) mover.DamageIndex = damage;
            }
            var phase = mover.Motion.Phase;
            if (phase != lastPhase)
            {
                if (phase == WindupChargePhase.Dash) dashes++;
                if (phase == WindupChargePhase.Dizzy) misses++;
                lastPhase = phase;
            }
            var k = Keyboard.current;
            if (k != null && k.nKey.wasPressedThisFrame) { mover.PresetIndex++; index = mover.PresetIndex; }
            if (k != null && k.lKey.wasPressedThisFrame) { mover.DamageIndex++; damage = mover.DamageIndex; }
        }

        void OnGUI()
        {
            if (mover == null) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            GUI.Box(new Rect(Screen.width - 440, 155, 430, 98),
                $"N 돌진 느낌: {mover.Preset.label}\nL 부딪힘 피해: {mover.ImpactDamage}\n지금: {Name(mover.Motion.Phase)}\n돌진 {dashes}번 · 맞음 {mover.ImpactCount}번 · 패링 {mover.ParriedCount}번 · 빗나감 {misses}번", style);
        }

        static string Name(WindupChargePhase phase) => phase switch
        {
            WindupChargePhase.Wind => "태엽 감기",
            WindupChargePhase.Dash => "돌진",
            WindupChargePhase.Brake => "미끄러지며 멈춤",
            WindupChargePhase.Aim => "다시 겨누기",
            WindupChargePhase.Impact => "부딪힌 뒤 멈칫",
            WindupChargePhase.Dizzy => "어지러움 (때릴 기회)",
            _ => "걷기 또는 공격",
        };
    }
}
