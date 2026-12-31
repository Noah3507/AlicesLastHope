using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 패링 시험 표시와 후보 바꾸기(시험 씬 전용, 최종 UI 아님).
    /// [ : 섬광 모양 바꾸기, ] : 슬로우모션 느낌 바꾸기, P : 1타 피해 끄기(2·3타 섬광 확인용), J : 두 층위의 시간 폭, K : 일반 패링 피해 감소율, \ : 이 표시 켜고 끄기. Development Build·에디터에서만 동작한다.
    /// </summary>
    public sealed class DevParryTools : MonoBehaviour
    {
        [SerializeField] PlayerParry parry;
        [SerializeField] PlayerHealth health;
        [SerializeField] bool showOverlay = true;

        readonly StringBuilder sb = new();
        GUIStyle style, bigStyle;
        ParrySuccessFeedback success;
        float noticeUntil;
        string last = "아직 없음";
        float pressedAt = float.NegativeInfinity;
        int hits, guardedFrame = -1;
        string notice;
        bool skipFirst;

        public void Configure(PlayerParry p, PlayerHealth h)
        {
            parry = p;
            health = h;
        }

        void OnEnable()
        {
            if (!Debug.isDebugBuild || parry == null || health == null) { enabled = false; return; }
            success = parry.GetComponent<ParrySuccessFeedback>();
            parry.Pressed += OnPressed;
            parry.Parried += OnParried;
            parry.Guarded += OnGuarded;
            health.Damaged += OnDamaged;
        }

        void OnDisable()
        {
            if (parry != null) { parry.Pressed -= OnPressed; parry.Parried -= OnParried; parry.Guarded -= OnGuarded; }
            if (health != null)
            {
                health.Damaged -= OnDamaged;
                health.ReleaseDamageSuppression(this);
            }
        }

        void OnPressed(ParryReject reject)
        {
            switch (reject)
            {
                case ParryReject.None: pressedAt = Time.time; last = "우클릭 받음"; break;
                case ParryReject.Waiting: last = "너무 빨리 다시 눌렀음 (대기 중)"; break;
                case ParryReject.Busy: last = "다른 행동 중이라 패링 안 됨"; break;
                case ParryReject.Invulnerable: last = "맞은 뒤 무적이라 패링 안 됨"; break;
                default: last = "지금은 패링할 수 없음"; break;
            }
        }

        void OnParried(GameObject attacker)
        {
            last = $"퍼펙트 (누르고 {Time.time - pressedAt:F2}초 뒤 타격, 피해 없음)";
            notice = null;
            noticeUntil = Time.unscaledTime + 1.5f;
        }

        void OnGuarded(GameObject attacker) => guardedFrame = Time.frameCount;

        /// <summary>효과의 모든 층에 그림이 붙어 있는지. 빠지면 흰 네모로 보인다.</summary>
        static string Picture(ParticleSystem effect)
        {
            if (effect == null) return "없음";
            foreach (var r in effect.GetComponentsInChildren<ParticleSystemRenderer>(true))
                if (r.sharedMaterial == null || r.sharedMaterial.GetTexture("_BaseMap") == null) return "그림 빠짐";
            return "정상";
        }

        /// <summary>K 키는 태엽 인형 시험 씬에서 돌진 후보를 바꾸는 데 쓰므로 패링 시험 씬에서만 받는다.</summary>
        bool InParryScene => gameObject.scene.name == "CombatTest_Parry";

        /// <summary>시험 씬에 새 연출이 아직 안 붙어 있으면 무엇을 눌러야 하는지 크게 알린다. 다른 시험 씬에서는 띄우지 않는다.</summary>
        void DrawOldScene()
        {
            if (!InParryScene || (parry.GetComponent<ParrySlowLens>() != null && parry.Tuning.colors.Length > 0)) return;
            bigStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 22, richText = false };
            GUI.Box(new Rect(Screen.width * 0.5f - 330, Screen.height - 130, 660, 110),
                "새 연출(두 패링의 색 등)이 아직 이 씬에 없습니다.\nPlay를 끄고 메뉴를 한 번 누르세요:\nAlicesLastHope > Dev > Combat > Update Parry Test Scene (All Effects)", bigStyle);
        }

        /// <summary>성공한 순간 슬로우모션이 실제로 걸렸는지 화면 위 가운데에 보여 준다.</summary>
        void DrawNotice()
        {
            if (success == null || Time.unscaledTime >= noticeUntil) return;
            bigStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 22, richText = false };
            if (notice != null) { GUI.Box(new Rect(Screen.width * 0.5f - 210, 10, 420, 40), notice, bigStyle); return; }
            string slow = success.IsSlowing ? $"슬로우모션 중 (게임 속도 {Time.timeScale * 100f:F0}%)" : $"슬로우모션 끝 ({success.LastSlowSeconds:F2}초)";
            GUI.Box(new Rect(Screen.width * 0.5f - 210, 10, 420, 40), "퍼펙트 패링 · " + slow, bigStyle);
        }

        void OnDamaged(DamageInfo info)
        {
            float early = Time.time - pressedAt;
            if (guardedFrame == Time.frameCount)
            {
                last = $"일반 (누르고 {early:F2}초 뒤 타격, 피해 {info.amount})";
                notice = $"일반 패링 · 피해 {info.amount}만 받음";
                noticeUntil = Time.unscaledTime + 1.5f;
                return;
            }
            hits++;
            last = early < 1f ? $"맞음 (누르고 {early:F2}초 뒤 타격, 너무 이름)" : "맞음 (누르지 않았거나 늦음)";
        }

        void Update()
        {
            SkipFirstSwing();
            var k = Keyboard.current;
            if (k == null || k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) return;
            if (k.leftBracketKey.wasPressedThisFrame) parry.FlashIndex++;
            else if (k.rightBracketKey.wasPressedThisFrame) parry.SlowIndex++;
            else if (k.pKey.wasPressedThisFrame) skipFirst = !skipFirst;
            else if (k.jKey.wasPressedThisFrame) parry.WindowIndex++;
            else if (k.kKey.wasPressedThisFrame && InParryScene) parry.ReductionIndex++;
            else if (k.backslashKey.wasPressedThisFrame) showOverlay = !showOverlay;
        }

        /// <summary>1타 휘두르기 동안만 피해를 막는다. 맞지 않으므로 무적이 생기지 않아 2·3타 섬광과 패링을 볼 수 있다.</summary>
        void SkipFirstSwing()
        {
            bool first = false;
            if (skipFirst)
                foreach (var doll in FindObjectsByType<BabyDollController>(FindObjectsSortMode.None))
                    first |= doll.Brain.State == BabyDollState.Swing && doll.Brain.SwingIndex == 0;
            if (first) health.SuppressDamage(this);
            else health.ReleaseDamageSuppression(this);
        }

        void OnGUI()
        {
            if (!showOverlay || parry.Tuning == null) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, richText = false };
            DrawNotice();
            DrawOldScene();
            sb.Clear();
            sb.AppendLine($"결과: {last}");
            sb.AppendLine($"퍼펙트 {parry.SuccessCount}번 · 일반 {parry.GuardCount}번 · 맞음 {hits}번 · \\ 표시 끄기");
            sb.AppendLine($"적용: 섬광 {Picture(parry.Flash.prefab)} · 퍼펙트 불꽃 {Picture(parry.Colors.perfect != null ? parry.Colors.perfect : parry.Tuning.successEffect)}");
            sb.AppendLine($"[ 섬광 모양: {parry.Flash.label}");
            sb.AppendLine($"] 슬로우모션: {parry.Slow.label}");
            sb.Append($"P 1타 피해 끄기: {(skipFirst ? "켜짐 (2·3타 섬광 확인용)" : "꺼짐")}");
            GUI.Box(new Rect(Screen.width - 440, 10, 430, 140), sb.ToString(), style);
            string color = parry.Tuning.colors.Length > 0 ? parry.Colors.label : "없음 (메뉴를 다시 눌러야 함)";
            GUI.Box(new Rect(Screen.width - 440, 383, 430, 74), $"J 시간: {parry.Window.label}\nK 일반 패링 피해 감소: {parry.Reduction * 100f:F0}%\n불꽃: {color}", style);
        }
    }
}
