using System.Collections.Generic;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// CombatTest 아기 인형 개발 도구(Step 10, Dev 씬 전용, 최종 UI 아님).
    /// <list type="bullet">
    /// <item>Ctrl+Shift+0: 아기 인형 재생성(처음 위치·HP 40·Idle)</item>
    /// <item>Ctrl+Shift+1: 아기 AI 정지/재개(<see cref="EnemyActivity"/> 개발 중지 사유)</item>
    /// <item>Ctrl+Shift+2: 아기 진단 표시(상태·HP·거리·판정)</item>
    /// </list>
    /// 기존 리셋(Ctrl+Shift+8)과 사망 뒤 재시작도 같은 재생성을 부른다(<see cref="DevCombatTestTools.ResetPerformed"/>).
    /// 씬에 놓인 아기 인스턴스의 처음 위치를 재생성 기준으로 기억한다. 일반 콘텐츠에서는 쓰지 않는다. Development Build·에디터에서만 단축키가 동작한다.
    /// </summary>
    public sealed class DevBabyDollTools : MonoBehaviour
    {
        [SerializeField] GameObject babyPrefab;
        [SerializeField] PlayerHealth player;
        [SerializeField] DevCombatTestTools combatTools;
        [SerializeField] bool showOverlay;

        readonly List<(string name, Vector3 position, Quaternion rotation)> spawns = new();
        readonly List<BabyDollController> babies = new();
        readonly StringBuilder sb = new();
        GUIStyle style;
        bool hooked;

        public IReadOnlyList<BabyDollController> Babies => babies;
        public bool Paused => EnemyActivity.IsSuspendedBy(this);
        public int RespawnCount { get; private set; }
        public int DefeatedCount { get; private set; }
        public bool ShowOverlay { get => showOverlay; set => showOverlay = value; }

        public void Configure(GameObject prefab, PlayerHealth target, DevCombatTestTools tools)
        {
            babyPrefab = prefab;
            player = target;
            combatTools = tools;
        }

        void Awake()
        {
            foreach (var b in FindObjectsByType<BabyDollController>(FindObjectsSortMode.InstanceID))
            {
                spawns.Add((b.name, b.transform.position, b.transform.rotation));
                Track(b);
            }
        }

        void OnEnable()
        {
            if (combatTools != null && !hooked) { combatTools.ResetPerformed += RespawnAll; hooked = true; }
        }

        void OnDisable()
        {
            if (combatTools != null && hooked) { combatTools.ResetPerformed -= RespawnAll; hooked = false; }
            EnemyActivity.Resume(this);
        }

        void Update()
        {
            if (!Debug.isDebugBuild) return;
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) || !(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            if (k.digit0Key.wasPressedThisFrame) RespawnAll();
            else if (k.digit1Key.wasPressedThisFrame) TogglePause();
            else if (k.digit2Key.wasPressedThisFrame) showOverlay = !showOverlay;
        }

        void Track(BabyDollController b)
        {
            babies.Add(b);
            b.Defeated += OnDefeated;
            if (player != null) b.SetTarget(player);
        }

        void OnDefeated(BabyDollController b) => DefeatedCount++;

        /// <summary>남아 있는 아기를 모두 지우고 처음 위치에 새로 만든다(HP 40, Idle). 지연 콜백은 파괴된 인스턴스와 함께 사라진다.</summary>
        public void RespawnAll()
        {
            foreach (var b in babies)
            {
                if (b == null) continue;
                b.Defeated -= OnDefeated;
                b.gameObject.SetActive(false); // 같은 프레임 남은 처리에서 빠지게 먼저 끈다
                Destroy(b.gameObject);
            }
            babies.Clear();
            if (babyPrefab == null) return;
            foreach (var (n, pos, rot) in spawns)
            {
                var go = Instantiate(babyPrefab, pos, rot);
                go.name = n;
                var c = go.GetComponent<BabyDollController>();
                if (c != null) Track(c);
            }
            RespawnCount++;
        }

        public void TogglePause()
        {
            if (Paused) EnemyActivity.Resume(this);
            else EnemyActivity.Suspend(this);
        }

        void OnGUI()
        {
            if (!showOverlay) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = false };
            sb.Clear();
            sb.AppendLine($"BabyDoll 개발 진단(최종 UI 아님)  AI {(Paused ? "PAUSED" : "running")}  respawns {RespawnCount}  defeated {DefeatedCount}");
            foreach (var b in babies)
            {
                if (b == null) continue;
                var br = b.Brain;
                var s = b.LastSense;
                string dist = float.IsInfinity(s.centerDistance) ? "-" : $"{s.centerDistance:F2}m";
                sb.AppendLine($"{b.name}: {br.State} {br.StateTime:F2}s swing {br.SwingIndex + 1} window {br.InHitWindow} HP {b.Health.Current}/{b.Health.Max} " +
                              $"center {dist} surface {(float.IsInfinity(b.SurfaceDistance) ? "-" : b.SurfaceDistance.ToString("F2"))}m h {s.height:F2} reach {s.inReach} los {s.lineOfSight} " +
                              $"active {s.active} ledge {b.LedgeBlocked} last {br.LastHitResult} ({br.LastReason})");
            }
            sb.AppendLine("Ctrl+Shift+ 0 아기 재생성 · 1 아기 AI 정지/재개 · 2 이 표시");
            GUI.Box(new Rect(10, Screen.height - 40 - 18 * (babies.Count + 2), 1180, 18 * (babies.Count + 2) + 20), sb.ToString(), style);
        }
    }
}
