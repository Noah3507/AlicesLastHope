using System.Collections.Generic;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 거인의 방 검수 도구(7-1, Editor·Development Build 전용). 출시 빌드에서는 꺼진다.
    /// - Ctrl+Shift+O: 초기 문 경로 투명벽 열기/닫기(가역). 두 문 조사 퍼즐의 완료가 아니며 진행 상태를 바꾸지 않는다(표시만).
    /// - Ctrl+Shift+J/K/L: 등산 경로 검수 출발 지점(바닥)으로 이동. 바닥에서 시작할 뿐 경로를 건너뛰지 않는다.
    /// 키는 기존 개발 키(Ctrl+F1~F12, Ctrl+Shift+F5·F9·F10)와 게임 키(WASD, Shift, Space, F, T, I, Esc, 1·2, E, C, Enter)와 겹치지 않는다.
    /// </summary>
    public sealed class DevGiantRoomTools : MonoBehaviour
    {
        [System.Serializable]
        public struct Spot
        {
            public string name;
            public Vector3 position;
            public float yaw;
        }

        [SerializeField] GiantRoomView view;
        [SerializeField] Chapter0Director director;
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [Tooltip("J, K, L 순서의 검수 출발 지점.")]
        [SerializeField] List<Spot> spots = new();
        [Tooltip("7-2 단계 이동·진단 표시 대상.")]
        [SerializeField] GiantRoomFlow flow;

        /// <summary>
        /// 7-2 단계 이동 키(Ctrl+Shift+). WASD·Shift·Space·F·T·I·Esc·1/2·E·C·Enter와 겹치지 않는다.
        /// U 두 문 직후, G 탁자 앞, H 자(줍기·튜토리얼 직전), B 다리 놓기 직전, N 절망 직전(다리 건너편), M 쿠키, P 물약(침수), Y 티스푼, X 티컵.
        /// Z 처음부터(같은 세션 재시작). Q 진단 표시.
        /// </summary>
        public static readonly (Key key, GiantRoomFlow.DevStage stage)[] StageKeys =
        {
            (Key.U, GiantRoomFlow.DevStage.Doors),
            (Key.G, GiantRoomFlow.DevStage.Table),
            (Key.H, GiantRoomFlow.DevStage.Ruler),
            (Key.B, GiantRoomFlow.DevStage.Bridge),
            (Key.N, GiantRoomFlow.DevStage.Despair),
            (Key.M, GiantRoomFlow.DevStage.Cookie),
            (Key.P, GiantRoomFlow.DevStage.Flood),
            (Key.Y, GiantRoomFlow.DevStage.Teaspoon),
            (Key.X, GiantRoomFlow.DevStage.Teacup),
        };

        bool showDiagnostics;
        public bool ShowDiagnostics { get => showDiagnostics; set => showDiagnostics = value; }
        public GiantRoomFlow Flow => flow;
        public string LastAction => lastAction;

        GUIStyle style;
        string lastAction = "-";
        float lastActionTime = -100f;

        public IReadOnlyList<Spot> Spots => spots;
        public bool DoorPathForcedOpen { get; private set; }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false; // 출시 빌드에서는 키와 표시 모두 끈다.
        }

        void OnDisable()
        {
            if (DoorPathForcedOpen) SetDoorPathOpen(false); // 검수용 개방은 도구가 꺼지면 되돌린다
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed)) return;
            if (!(k.leftShiftKey.isPressed || k.rightShiftKey.isPressed)) return;
            if (k.oKey.wasPressedThisFrame) SetDoorPathOpen(!DoorPathForcedOpen);
            if (k.jKey.wasPressedThisFrame) GoTo(0);
            if (k.kKey.wasPressedThisFrame) GoTo(1);
            if (k.lKey.wasPressedThisFrame) GoTo(2);
            foreach (var (key, stage) in StageKeys)
                if (k[key].wasPressedThisFrame) JumpToStage(stage);
            if (k.zKey.wasPressedThisFrame && director != null) Note(director.RequestRestart() ? "restart (same session)" : "restart refused");
            if (k.qKey.wasPressedThisFrame) showDiagnostics = !showDiagnostics;
        }

        /// <summary>
        /// 진행을 단계 직전까지 실제 확정 메서드로 앞당기고(되돌리지 않음) 단계 출발 위치 근처의 설 수 있는 곳으로 옮긴다(검수용).
        /// 연출 실행 중·입력 제한 중·재시작 중에는 무시한다.
        /// </summary>
        public bool JumpToStage(GiantRoomFlow.DevStage stage)
        {
            if (flow == null || player == null) { Note("stage jump ignored (no flow)"); return false; }
            if (director != null && (director.IsRestarting || director.InputGate != null && director.InputGate.IsBlocked))
            {
                Note("stage jump ignored (input blocked or restarting)");
                return false;
            }
            if (!flow.DevAdvanceTo(stage)) { Note("stage jump refused (" + stage + ")"); return false; }
            if (flow.TryGetDevStageAnchor(stage, out var anchor) && flow.TryFindStandSpot(anchor, 0.8f, 3.2f, out var feet))
            {
                Vector3 d = anchor - feet;
                d.y = 0f;
                float yaw = d.sqrMagnitude > 1e-4f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : player.FacingYaw;
                player.Teleport(feet + Vector3.up * 0.05f, yaw);
                if (playerCamera != null) playerCamera.SnapBehind(yaw);
                Note("DEV stage " + stage + " (progress advanced by commit methods; " + flow.Progress.DeriveObjective() + ")");
            }
            else Note("DEV stage " + stage + " progress advanced, but no stand spot found near the marker");
            return true;
        }

        /// <summary>검수용 경로 개방(가역). 진행 상태는 바꾸지 않는다.</summary>
        public void SetDoorPathOpen(bool open)
        {
            if (view == null) return;
            // 닫을 때는 실제 진행 상태에서 다시 계산한다(개방 중 진행이 바뀌었을 수 있다).
            var c = flow != null ? flow.Progress.ToViewState() : view.Current;
            view.Apply(open ? c.WithDoorPathOpen(true) : c);
            DoorPathForcedOpen = open;
            Note(open ? "DEV door path walls OFF (review only, not puzzle completion)" : "door path walls restored");
        }

        void GoTo(int index)
        {
            if (index >= spots.Count || player == null) return;
            if (director != null && (director.IsRestarting || director.InputGate != null && director.InputGate.IsBlocked))
            {
                Note("teleport ignored (input blocked or restarting)");
                return;
            }
            var s = spots[index];
            player.Teleport(s.position, s.yaw);
            if (playerCamera != null) playerCamera.SnapBehind(s.yaw);
            Note("moved to " + s.name);
        }

        void Note(string text)
        {
            lastAction = text;
            lastActionTime = Time.unscaledTime;
            Debug.Log("[DevGiantRoomTools] " + text, this);
        }

        void OnGUI()
        {
            if (showDiagnostics && flow != null)
            {
                style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.yellow } };
                var c = flow.Cutscenes;
                var inv = flow.PlayerInventory;
                string diag = "[GR] " + flow.Progress + "\n" +
                              "cutscene=" + (c != null ? (c.CurrentId ?? "-") + " step=" + c.CurrentStepLabel + " last=" + c.LastId + "/" + c.LastResult + (c.LastIssue != null ? " issue=" + c.LastIssue : "") : "-") + "\n" +
                              "inventory=" + (inv != null ? (inv.IsUnlocked ? "unlocked " : "locked ") + inv.Count + " item(s)" : "-") +
                              " open=" + (flow.InventoryController != null && flow.InventoryController.IsOpen) + " lastLine=" + (flow.LastGameplayLine ?? "-") +
                              (player != null ? " pos=" + player.transform.position.ToString("F1") : "");
                GUI.Label(new Rect(12f, 120f, 1400f, 90f), diag, style);
            }
            if (!DoorPathForcedOpen && Time.unscaledTime - lastActionTime > 4f) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.yellow } };
            string text = (DoorPathForcedOpen ? "DEV: 문 경로 투명벽 해제 중 (검수용, Ctrl+Shift+O로 복원)\n" : "") +
                          (Time.unscaledTime - lastActionTime <= 4f ? lastAction : "");
            GUI.Label(new Rect(12f, Screen.height - 64f, 900f, 56f), text, style);
        }
    }
}
