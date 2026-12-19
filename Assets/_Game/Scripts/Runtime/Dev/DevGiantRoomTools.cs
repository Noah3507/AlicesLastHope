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
        }

        /// <summary>검수용 경로 개방(가역). 진행 상태는 바꾸지 않는다.</summary>
        public void SetDoorPathOpen(bool open)
        {
            if (view == null) return;
            var c = view.Current;
            view.Apply(new GiantRoomViewState(c.Flooded, c.BridgePlaced, open));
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
            if (!DoorPathForcedOpen && Time.unscaledTime - lastActionTime > 4f) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.yellow } };
            string text = (DoorPathForcedOpen ? "DEV: 문 경로 투명벽 해제 중 (검수용, Ctrl+Shift+O로 복원)\n" : "") +
                          (Time.unscaledTime - lastActionTime <= 4f ? lastAction : "");
            GUI.Label(new Rect(12f, Screen.height - 64f, 900f, 56f), text, style);
        }
    }
}
