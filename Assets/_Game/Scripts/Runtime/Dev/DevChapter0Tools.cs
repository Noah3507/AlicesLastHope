using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용: 챕터 0 진행 상태·입력 제한·낙하 복구 검수 키와 진단 표시. Unity Editor와 Development Build에서만 동작한다
    /// (출시 빌드에서는 Awake에서 스스로 꺼진다). 키는 최종 기획 키가 아니며 게임 키(WASD·Shift·Space·1·2·E·C·Enter·F·T·Esc)와
    /// 기존 개발 키(F1~F9, [ ], Home, K, L, Delete, R, M, B)와 겹치지 않게 왼쪽·오른쪽 Ctrl + 기능 키를 쓴다.
    /// Ctrl+F1 진단 표시 · Ctrl+F2/F3 입력 제한 A/B · Ctrl+F5 재시작 · Ctrl+F6 맵 밖 낙하 · Ctrl+F7 높은 곳 맵 밖 낙하(자유 낙하 4초)
    /// · Ctrl+F8 자동 복구 중단 · Ctrl+F9 진행 상태 개발용 설정. (Ctrl+F4는 창 닫기와 겹칠 수 있어 쓰지 않는다.)
    /// </summary>
    public sealed class DevChapter0Tools : MonoBehaviour
    {
        [SerializeField] Chapter0Director director;
        [SerializeField] FallRecovery recovery;
        [SerializeField] PlayerInputReader reader;
        [Tooltip("시작할 때 진단 표시를 켤지.")]
        [SerializeField] bool showOverlay = true;

        readonly object blockA = new DevToken("Dev block A");
        readonly object blockB = new DevToken("Dev block B");
        readonly object suspendToken = new DevToken("Dev recovery suspend");
        GUIStyle style;
        string lastAction = "-";

        sealed class DevToken
        {
            readonly string name;
            public DevToken(string name) => this.name = name;
            public override string ToString() => name;
        }

        public bool ShowOverlay { get => showOverlay; set => showOverlay = value; }
        GameplayInputGate Gate => director != null ? director.InputGate : null;

        public void Configure(Chapter0Director stageDirector, FallRecovery fallRecovery, PlayerInputReader inputReader)
        {
            director = stageDirector;
            recovery = fallRecovery;
            reader = inputReader;
        }

        void Awake()
        {
            if (!Debug.isDebugBuild) enabled = false; // 출시 빌드에서는 키와 표시 모두 끈다.
        }

        void OnDisable()
        {
            if (Gate != null) { Gate.Unblock(blockA); Gate.Unblock(blockB); }
            if (recovery != null) recovery.Resume(suspendToken);
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (!(k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed)) return;
            if (k.f1Key.wasPressedThisFrame) showOverlay = !showOverlay;
            if (k.f2Key.wasPressedThisFrame) ToggleBlock(blockA);
            if (k.f3Key.wasPressedThisFrame) ToggleBlock(blockB);
            if (k.f5Key.wasPressedThisFrame) Restart();
            if (k.f6Key.wasPressedThisFrame) DropOffMap(2f);
            if (k.f7Key.wasPressedThisFrame) DropOffMap(200f);
            if (k.f8Key.wasPressedThisFrame) ToggleSuspend();
            if (k.f9Key.wasPressedThisFrame) MarkProgress();
        }

        public void ToggleBlock(object token)
        {
            var gate = Gate;
            if (gate == null) return;
            if (gate.IsBlockedBy(token)) gate.Unblock(token); else gate.Block(token);
            lastAction = $"{token} -> {(gate.IsBlockedBy(token) ? "ON" : "OFF")}";
        }

        void Restart()
        {
            if (director == null) return;
            lastAction = director.RequestRestart() ? "restart requested" : "restart ignored (already restarting)";
        }

        void ToggleSuspend()
        {
            if (recovery == null) return;
            if (recovery.IsSuspendedBy(suspendToken)) recovery.Resume(suspendToken); else recovery.Suspend(suspendToken);
            lastAction = $"recovery suspend -> {(recovery.IsSuspendedBy(suspendToken) ? "ON" : "OFF")}";
        }

        void MarkProgress()
        {
            if (director == null) return;
            var p = director.Progress;
            p.MarkMoveTutorialDone();
            p.MarkForestLineDone();
            p.MarkRabbitHoleEntered();
            p.SetObjective("dev.test_objective");
            lastAction = "progress set (restart should clear it)";
        }

        /// <summary>플레이어를 맵 밖 허공(아래에 아무 콜라이더도 없는 곳)으로 옮겨 떨어뜨린다. height = 현재 높이에서 더할 높이.</summary>
        void DropOffMap(float height)
        {
            if (recovery == null || recovery.Player == null) return;
            var player = recovery.Player;
            Vector3 origin = player.transform.position;
            for (float r = 20f; r <= 400f; r += 20f)
            {
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    Vector3 p = origin + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (Physics.Raycast(new Vector3(p.x, 500f, p.z), Vector3.down, 1000f, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                    p.y = origin.y + height;
                    player.Teleport(p, player.FacingYaw);
                    lastAction = $"dropped off map at {p:F0} (+{height:F0}m)";
                    return;
                }
            }
            lastAction = "no empty spot found off map";
        }

        void OnGUI()
        {
            if (!showOverlay) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true, wordWrap = false };
            var gate = Gate;
            var progress = director != null ? director.Progress : null;
            string text =
                "<b>[DEV] Chapter 0 game flow</b>  (Ctrl+F1 hide)\n" +
                $"Input blocked: {(gate != null && gate.IsBlocked ? "<color=#ff8080>YES</color>" : "no")}  owners: {(gate != null ? gate.DescribeOwners() : "(no gate)")}\n" +
                $"Jump suppressed until Space released: {(reader != null && reader.JumpSuppressed ? "YES" : "no")}\n" +
                $"OpeningSeen (session): {GameSessionState.OpeningSeen}   Restarting: {(director != null && director.IsRestarting)}\n" +
                $"Progress: {(progress != null ? progress.ToString() : "-")}\n";
            if (recovery != null)
            {
                var m = recovery.Monitor;
                text +=
                    $"Safe position: {(recovery.HasSafePosition ? recovery.SafePosition.ToString("F2") + $" yaw {recovery.SafeYaw:F0}" : "none")}\n" +
                    $"Ground {m.StableGroundTimer:F2}s  Free fall {m.FreeFallTimer:F2}s  Feet y {recovery.Player.transform.position.y:F2}\n" +
                    $"Auto recovery suspended: {recovery.IsSuspended} ({recovery.SuspensionCount})   Recovering: {recovery.IsRecovering}\n" +
                    $"Recoveries: {recovery.RecoveryCount}  last: {recovery.LastReason}{(recovery.LastUsedSpawn ? " -> spawn" : "")}" +
                    $"{(recovery.LastFallbackReason != null ? " (" + recovery.LastFallbackReason + ")" : "")}\n" +
                    (recovery.HasFailed ? $"<color=#ff8080>FAILED: {recovery.LastFailure}</color>\n" : "");
            }
            text +=
                $"Last dev action: {lastAction}\n" +
                "Ctrl+F2/F3 block A/B · F5 restart · F6 fall off map · F7 high fall · F8 suspend recovery · F9 set progress";
            var size = style.CalcSize(new GUIContent(text));
            GUI.Box(new Rect(10f, Screen.height - size.y - 10f, size.x + 8f, size.y), text, style);
        }
    }
}
