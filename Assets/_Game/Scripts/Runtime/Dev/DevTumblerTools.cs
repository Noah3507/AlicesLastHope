using System.Collections.Generic;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// CombatTest 오뚝이 개발 도구(Step 14, Dev 씬 전용, 최종 UI 아님).
    /// <list type="bullet">
    /// <item>Ctrl+Shift+T: 오뚝이 재생성(처음 위치·HP 40·Idle)</item>
    /// <item>Ctrl+Shift+I: 적 AI 정지/재개</item>
    /// <item>Ctrl+Shift+[ : 상태·타이머 표시, Ctrl+Shift+] : 논리 원뿔·현재 도달 길이 표시</item>
    /// <item>Ctrl+Shift+, : 단독 구역으로, Ctrl+Shift+. : 혼합 구역으로 이동</item>
    /// <item>Ctrl+Shift+/ : 턱 위 오뚝이를 낭떠러지 밖으로 옮김(낙하 복구 확인)</item>
    /// </list>
    /// 기존 리셋(Ctrl+Shift+8)과 사망 뒤 재시작도 같은 재생성을 부른다. Development Build·에디터에서만 동작한다.
    /// </summary>
    public sealed class DevTumblerTools : MonoBehaviour
    {
        const int RimPoints = 24;

        [SerializeField] GameObject prefab;
        [SerializeField] PlayerHealth player;
        [SerializeField] DevCombatTestTools combatTools;
        [SerializeField] PlayerCameraController cameraController;
        [SerializeField] Transform soloEntry, mixedEntry;
        [SerializeField] Material lineMaterial;
        [SerializeField] bool showOverlay = true;
        [SerializeField] bool showCone;

        readonly List<(string name, Vector3 position, Quaternion rotation)> spawns = new();
        readonly List<TumblerController> tumblers = new();
        readonly List<LineRenderer> lines = new();
        readonly Vector3[] points = new Vector3[RimPoints + 1 + 8];
        readonly StringBuilder sb = new();
        GUIStyle style;

        public IReadOnlyList<TumblerController> Tumblers => tumblers;
        public bool Paused => EnemyActivity.IsSuspendedBy(this);
        public int DefeatedCount { get; private set; }
        public bool ShowCone { get => showCone; set => showCone = value; }

        public void Configure(GameObject tumblerPrefab, PlayerHealth target, DevCombatTestTools tools, PlayerCameraController cam, Transform solo, Transform mixed, Material line)
        {
            prefab = tumblerPrefab;
            player = target;
            combatTools = tools;
            cameraController = cam;
            soloEntry = solo;
            mixedEntry = mixed;
            lineMaterial = line;
        }

        void Awake()
        {
            foreach (var t in FindObjectsByType<TumblerController>(FindObjectsSortMode.InstanceID))
            {
                spawns.Add((t.name, t.transform.position, t.transform.rotation));
                Track(t);
            }
        }

        void OnEnable()
        {
            if (combatTools != null) combatTools.ResetPerformed += RespawnAll;
        }

        void OnDisable()
        {
            if (combatTools != null) combatTools.ResetPerformed -= RespawnAll;
            EnemyActivity.Resume(this);
        }

        void Track(TumblerController t)
        {
            tumblers.Add(t);
            t.Defeated += OnDefeated;
            if (player != null) t.SetTarget(player);
        }

        void OnDefeated(EncounterEnemy e) => DefeatedCount++;

        public void RespawnAll()
        {
            foreach (var t in tumblers)
            {
                if (t == null) continue;
                t.Defeated -= OnDefeated;
                t.gameObject.SetActive(false);
                Destroy(t.gameObject);
            }
            tumblers.Clear();
            foreach (var (n, position, rotation) in spawns)
            {
                var go = Instantiate(prefab, position, rotation);
                go.name = n;
                Track(go.GetComponent<TumblerController>());
            }
        }

        public void TogglePause()
        {
            if (Paused) EnemyActivity.Resume(this);
            else EnemyActivity.Suspend(this);
        }

        void Go(Transform entry)
        {
            if (entry == null || player == null || !player.IsAlive) return;
            player.GetComponent<AlicesLastHope.Player.PlayerController>().Teleport(entry.position, entry.eulerAngles.y);
            if (cameraController != null) cameraController.SnapBehind(entry.eulerAngles.y);
        }

        void DropLedgeTumbler()
        {
            foreach (var t in tumblers)
            {
                if (t == null || t.Brain.IsDead || !t.name.Contains("Ledge")) continue;
                var cc = t.GetComponent<CharacterController>();
                cc.enabled = false;
                t.transform.position = new Vector3(t.transform.position.x, 1.2f, -24f); // 바닥 끝 z −22 밖
                cc.enabled = true;
            }
        }

        void Update()
        {
            if (!Debug.isDebugBuild) return;
            var k = Keyboard.current;
            if (k == null || !k.ctrlKey.isPressed || !k.shiftKey.isPressed) return;
            if (k.tKey.wasPressedThisFrame) RespawnAll();
            else if (k.iKey.wasPressedThisFrame) TogglePause();
            else if (k.leftBracketKey.wasPressedThisFrame) showOverlay = !showOverlay;
            else if (k.rightBracketKey.wasPressedThisFrame) showCone = !showCone;
            else if (k.commaKey.wasPressedThisFrame) Go(soloEntry);
            else if (k.periodKey.wasPressedThisFrame) Go(mixedEntry);
            else if (k.slashKey.wasPressedThisFrame) DropLedgeTumbler();
        }

        void LateUpdate()
        {
            int used = 0;
            if (showCone && Debug.isDebugBuild)
                foreach (var t in tumblers)
                {
                    if (t == null || (t.Brain.State != TumblerState.Windup && t.Brain.State != TumblerState.Blow)) continue;
                    DrawCone(Line(used++), t, t.Tuning.breathReach, 0.015f);
                    if (t.Brain.CurrentLength > 0f) DrawCone(Line(used++), t, t.Brain.CurrentLength, 0.04f);
                }
            for (int i = 0; i < lines.Count; i++) lines[i].enabled = i < used;
        }

        LineRenderer Line(int index)
        {
            while (lines.Count <= index)
            {
                var l = new GameObject("Dev Breath Cone").AddComponent<LineRenderer>();
                l.transform.SetParent(transform, false);
                l.sharedMaterial = lineMaterial;
                l.positionCount = points.Length;
                lines.Add(l);
            }
            return lines[index];
        }

        /// <summary>논리 원뿔 윤곽(판정과 같은 원점·방향·각도): 끝 구면의 테두리 원과 원점에서 뻗는 선 4개.</summary>
        void DrawCone(LineRenderer line, TumblerController t, float length, float width)
        {
            Vector3 origin = t.BreathOrigin;
            var facing = Quaternion.LookRotation(t.AttackDirection);
            Vector3 Rim(float turn) => origin + facing * (Quaternion.Euler(0f, 0f, turn) * Quaternion.Euler(t.Tuning.breathHalfAngle, 0f, 0f) * Vector3.forward) * length;
            for (int i = 0; i <= RimPoints; i++) points[i] = Rim(360f * i / RimPoints);
            for (int i = 0; i < 4; i++)
            {
                points[RimPoints + 1 + i * 2] = origin;
                points[RimPoints + 2 + i * 2] = Rim(90f * (i + 1));
            }
            line.widthMultiplier = width;
            line.SetPositions(points);
        }

        void OnGUI()
        {
            if (!showOverlay || !Debug.isDebugBuild) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = false };
            sb.Clear();
            sb.AppendLine($"오뚝이 개발 진단(최종 UI 아님)  AI {(Paused ? "PAUSED" : "running")}  defeated {DefeatedCount}");
            foreach (var t in tumblers)
            {
                if (t == null) continue;
                var b = t.Brain;
                var s = t.LastSense;
                sb.AppendLine($"{t.name}: {b.State} {b.StateTime:F2}s HP {t.Health.Current}/{t.Health.Max} dist {s.centerDistance:F2} h {s.height:F2} angle {s.angle:F0} los {s.lineOfSight} " +
                              $"reach {b.CurrentLength:F2} hit {b.LastHitResult} ledge {t.LedgeBlocked} falls {t.Motor.FallRecoveries} ({b.LastReason})");
            }
            sb.Append("Ctrl+Shift+ T 재생성 · I AI 정지 · [ 이 표시 · ] 판정 원뿔 · , 단독 구역 · . 혼합 구역 · / 낙하 복구");
            float h = 18 * (tumblers.Count + 2) + 10;
            GUI.Box(new Rect(Screen.width - 910, Screen.height - h - 10, 900, h), sb.ToString(), style);
        }
    }
}
