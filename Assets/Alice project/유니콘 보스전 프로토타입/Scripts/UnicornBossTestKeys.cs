// 유니콘 보스전 테스트 화면: 패턴 바로 보기 + 보스 체력·상태 표시 (실제 게임에서는 이 부품을 끄거나 지우면 됨)
// 5 뿔찌르기 · 6 앞발 · 7 뒷발 · 8 돌진 · 9 그로기 · 0 보스 체력 10 깎기 · - 앨리스 무적 켜고 끄기
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace AliceProto
{
    public class UnicornBossTestKeys : MonoBehaviour
    {
        public UnicornBoss boss; [Tooltip("버튼 목록 표시")] public bool show = true; [Tooltip("보스 체력과 상태 표시")] public bool showHp = true; [Tooltip("보스가 꺼져 있을 때 숫자키를 누르면 먼저 부름")] public UnityEvent beforeStart = new UnityEvent();
        static readonly string[] Names = { "5  뿔찌르기", "6  앞발 휘두르기", "7  뒷발 휘두르기", "8  돌진 (특수)", "9  그로기" }; bool god; string line = ""; float lineUntil; int hits, lastDmg; float hitUntil; bool hooked;

        void Awake() { if (!boss) boss = GetComponent<UnicornBoss>(); }
        void Update()
        {
            if (!boss) return; if (!hooked) { hooked = true; boss.onLine.AddListener(t => { line = t; lineUntil = Time.time + 3f; }); boss.onEvent += OnEvent; }
            var kb = Keyboard.current; if (kb == null) return; var k = new[] { kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key }; for (int i = 0; i < k.Length; i++) if (k[i].wasPressedThisFrame) Go(i);
            if (kb.digit0Key.wasPressedThisFrame) boss.TakeDamage(10); if (kb.minusKey.wasPressedThisFrame) { god = !god; if (boss.target) boss.target.invincible = god; }
        }
        void OnEvent(string e) { if (!e.StartsWith("hit:")) return; int.TryParse(e.Substring(e.LastIndexOf(':') + 1), out lastDmg); hits++; hitUntil = Time.time + 0.8f; }
        public void Go(int i) { if (!boss) return; if (!boss.gameObject.activeInHierarchy) { beforeStart.Invoke(); boss.gameObject.SetActive(true); if (isActiveAndEnabled) StartCoroutine(Later(i)); } else boss.Force(i); }
        System.Collections.IEnumerator Later(int i) { yield return null; yield return null; boss.Force(i); }

        void OnGUI()
        {
            if (!boss) return; var st = new GUIStyle(GUI.skin.label) { fontSize = 14 }; var big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            if (show)
            {
                float x = 22, y = 110; Box(new Rect(x - 6, y - 4, 210, 158), 0.45f); GUI.Label(new Rect(x, y, 200, 22), "패턴 바로 보기 (숫자키)", st); for (int i = 0; i < Names.Length; i++) if (GUI.Button(new Rect(x, y + 22 + i * 20, 196, 19), Names[i])) Go(i); GUI.Label(new Rect(x, y + 124, 200, 24), "0 보스 피해 10 · - 무적 " + (god ? "켜짐" : "꺼짐"), st);
            }
            if (showHp && boss.gameObject.activeInHierarchy)
            {
                float w = Screen.width * 0.5f, x = Screen.width * 0.25f, y = Screen.height - 64; Box(new Rect(x, y, w, 16), 0.5f); GUI.color = new Color(0.7f, 0.25f, 0.42f); GUI.DrawTexture(new Rect(x + 2, y + 2, (w - 4) * boss.hp / Mathf.Max(1, boss.maxHp), 12), Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.Label(new Rect(x, y - 26, w, 24), "흔들말  " + boss.hp + " / " + boss.maxHp, st); GUI.Label(new Rect(x, y + 18, w, 24), boss.groggy ? "그로기! 받는 피해 2배" : (boss.invincible ? "무적 · " : "") + boss.state, st);
                if (Time.time < hitUntil) { GUI.color = new Color(1f, 0.35f, 0.3f); GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 30), "앨리스 피격  -" + lastDmg, big); GUI.color = Color.white; }
                if (Time.time < lineUntil) { Box(new Rect(0, Screen.height * 0.3f, Screen.width, 44), 0.5f); GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 44), "흔들말: " + line, big); }
            }
        }
        static void Box(Rect r, float a) { GUI.color = new Color(0, 0, 0, a); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }
    }
}
