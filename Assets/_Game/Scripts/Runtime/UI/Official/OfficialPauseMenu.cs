using AlicesLastHope.Combat;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.PlayerCamera;
using AliceUISystem;
using TMPro;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// ESC 일시 정지 메뉴(Step 18-2, DD-177). 게임 진행을 멈추는 것은 <see cref="GamePause"/> 하나이며, 메뉴·설정·확인창은 같은 소유자가 이어서 잡는다.
    /// <para>공격·회피·피격·물약·점프 중에도 열 수 있다. 입력 제한(<see cref="GameplayInputGate"/>)은 걸지 않는다: 제한은 진행 중인 전투 행동을 취소하기 때문이다.
    /// 대신 입력을 읽는 쪽이 <see cref="GamePause.IsPaused"/> 동안 입력을 버리고, 재개 뒤에는 키를 떼고 다시 눌러야 받는다.</para>
    /// <para>컷신·암전·낙하 복구·사망·재시작·완료 화면에서는 열리지 않고, 열린 동안 그 상태가 되면 스스로 닫힌다.</para>
    /// 실행 순서 20: 인벤토리(0)가 이번 프레임의 ESC를 먼저 쓰고, <see cref="EscapeKeyClaim"/>이 같은 누름을 다시 쓰지 못하게 한다.
    /// </summary>
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed class OfficialPauseMenu : OfficialMenu
    {
        public enum Page { Closed, Main, Settings, Confirm, Leaving }

        public const string TitleScenePath = "Assets/_Game/Scenes/Title.unity";
        public const string ConfirmText = "타이틀로 돌아가면 현재 진행 상황이 사라집니다.\n돌아가시겠습니까?";
        public const string ConfirmYes = "돌아가기";
        public const string ConfirmNo = "취소";
        public const string LeavingText = "타이틀로 돌아가는 중…";
        /// <summary>확인 문구가 들어가는 동안 줄 목록을 내리는 거리(px).</summary>
        const float ConfirmMenuDrop = 90f;

        [Tooltip("타이틀로 돌아가기 확인 문구.")]
        [SerializeField] TMP_Text confirm;

        Chapter0Director director;
        FallRecovery recovery;
        DialogueRunner runner;
        ScreenFader fader;
        PlayerHealth health;
        StageNoticeView notices;
        StageCompletionView completion;
        PlayerCameraController playerCamera;
        RectTransform list;
        Vector2 listHome;
        AsyncOperation directLoad;

        public Page Current { get; private set; }
        public bool IsOpen => Current != Page.Closed;
        public string LastRefusal { get; private set; }
        public TMP_Text ConfirmLabel => confirm;

        protected override AliceMenuList List => ui.pauseMenu.menu;

        // 씬마다 있는 장치가 달라(초원: 알림 없음, CombatTest: 디렉터 없음) 시작할 때 이 씬에서 찾는다.
        void Start()
        {
            director = FindAnyObjectByType<Chapter0Director>();
            recovery = FindAnyObjectByType<FallRecovery>();
            runner = FindAnyObjectByType<DialogueRunner>();
            fader = FindAnyObjectByType<ScreenFader>();
            health = FindAnyObjectByType<PlayerHealth>();
            notices = FindAnyObjectByType<StageNoticeView>();
            completion = FindAnyObjectByType<StageCompletionView>();
            playerCamera = FindAnyObjectByType<PlayerCameraController>();
            list = (RectTransform)List.transform;
            listHome = list.anchoredPosition;
            ApplyLook();
        }

        void OnEnable() => GameSettings.Changed += ApplyLook;

        void OnDisable()
        {
            GameSettings.Changed -= ApplyLook;
            if (IsOpen) Close(false);
        }

        void ApplyLook() { if (playerCamera != null) playerCamera.SensitivityScale = GameSettings.Look; }

        void Update()
        {
            if (Current == Page.Leaving)
            {
                // 성공하면 씬과 함께 사라진다. 로드가 시작되지 못했으면 메뉴로 돌아가 계속할 수 있게 한다.
                if (directLoad == null && !(director != null && (director.IsRestarting || director.IsLoadRequested))) ShowMain(2);
                return;
            }
            if (IsOpen && StateReason() is { } reason)
            {
                LastRefusal = "forced close: " + reason;
                Close(true);
                return;
            }
            if (!EscapePressed) return;
            switch (Current)
            {
                case Page.Closed: TryOpen(); break;
                case Page.Main: Close(true); break;
                case Page.Settings: LeaveSettings(); break;
                case Page.Confirm: ShowMain(2); break;
            }
        }

        /// <summary>메뉴를 둘 수 없는 게임 상태(둘 수 있으면 null). 열 때와 열려 있는 동안 같은 조건을 쓴다.</summary>
        string StateReason()
        {
            if (health != null && !health.IsAlive) return "dead";
            if (director != null)
            {
                if (!director.isActiveAndEnabled) return "no director";
                if (!director.HasGameplayStarted) return "gameplay not started";
                if (director.IsRestarting || director.IsLoadRequested) return "restarting or loading";
                if (director.InputGate != null && director.InputGate.IsBlocked) return "input blocked";
            }
            if (recovery != null && recovery.IsRecovering) return "fall recovery";
            if (runner != null && runner.IsPlaying && runner.CurrentMode == DialoguePlayMode.Cutscene) return "cutscene";
            if (fader != null && fader.Alpha > 0.001f) return "blackout";
            if (completion != null && completion.CompletionVisible) return "completion screen";
            return null;
        }

        public bool TryOpen()
        {
            if (IsOpen) return false;
            string refuse = !isActiveAndEnabled ? "inactive" : !EscapeKeyClaim.IsFreeThisFrame ? "ESC in use" : GamePause.IsPaused ? "another menu" : StateReason();
            if (refuse != null)
            {
                LastRefusal = refuse;
                return false;
            }
            EscapeKeyClaim.Claim(this);
            CursorClaim.Claim(this);
            GamePause.Acquire(this);
            if (notices != null) notices.BeginInventoryHold(); // 안내의 남은 시간을 붙잡는다
            ui.OpenPause();
            Bind();
            ShowMain(0);
            return true;
        }

        void Close(bool relockCursor)
        {
            Unbind();
            Current = Page.Closed;
            SetConfirm(null);
            if (ui != null) ui.CloseMenu();
            if (notices != null) notices.EndInventoryHold();
            GamePause.Release(this);
            EscapeKeyClaim.Release(this);
            CursorClaim.Release(this, relockCursor);
        }

        void ShowMain(int at)
        {
            Current = Page.Main;
            directLoad = null;
            SetConfirm(null);
            ShowRows(new[] { ui.texts.pauseResume, ui.texts.titleSettings, ui.texts.pauseTitleScreen }, at);
        }

        protected override void LeaveSettings() => ShowMain(1);

        /// <summary>확인 문구를 보이고 줄 목록을 그 아래로 내린다. null이면 되돌린다.</summary>
        void SetConfirm(string text)
        {
            confirm.gameObject.SetActive(text != null);
            if (text != null) confirm.text = text;
            list.anchoredPosition = listHome + (text != null ? Vector2.down * ConfirmMenuDrop : Vector2.zero);
            list.gameObject.SetActive(Current != Page.Leaving);
        }

        protected override void Choose(int row)
        {
            if (Current == Page.Main)
            {
                if (row == 0) Close(true);
                else if (row == 1)
                {
                    Current = Page.Settings;
                    ShowSettings();
                }
                else
                {
                    Current = Page.Confirm;
                    SetConfirm(ConfirmText);
                    ShowRows(new[] { ConfirmNo, ConfirmYes }, 0);
                }
            }
            else if (Current == Page.Confirm)
            {
                if (row == 0) ShowMain(2);
                else Leave();
            }
        }

        /// <summary>
        /// 타이틀 씬을 기존 전환 경로로 불러온다. 씬이 바뀔 때까지 게임을 멈춘 채 두어 그동안 적이 움직이거나 피해를 주지 않게 하고,
        /// 멈춤·커서·ESC는 이 컴포넌트가 씬과 함께 꺼질 때 돌려준다. 진행 상태는 새 게임을 시작할 때 초기화된다.
        /// </summary>
        void Leave()
        {
            Current = Page.Leaving;
            bool started = director != null ? director.RequestLoad(TitleScenePath) : (directLoad = StageSceneLoader.LoadSingle(TitleScenePath)) != null;
            if (started) SetConfirm(LeavingText);
            else ShowMain(2);
        }
    }
}
