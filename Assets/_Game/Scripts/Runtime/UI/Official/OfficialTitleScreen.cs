using System;
using System.Collections;
using AlicesLastHope.GameFlow;
using AliceUISystem;
using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 타이틀 화면(Step 18-2, DD-176). 타이틀 씬에만 있으며 플레이어·적·진행 컴포넌트 없이 정식 UI의 타이틀 메뉴만 연다.
    /// 새 게임은 초원 로드가 실제로 시작된 뒤에만 세션을 초기화한다. 이어하기는 저장 기능이 없어 고를 수 없다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OfficialTitleScreen : OfficialMenu
    {
        [SerializeField] string newGameScenePath;
        [Tooltip("타이틀 화면 전체. 새 게임을 시작하면 검은 화면으로 사라진다.")]
        [SerializeField] CanvasGroup group;
        [SerializeField, Min(0f)] float fadeSeconds = 0.6f;

        const int RowContinue = 0, RowNewGame = 1, RowSettings = 2;

        /// <summary>이어 할 기록이 있는지. 저장 기능을 만들면 여기서 저장 기록을 확인하고 <see cref="Choose"/>의 이어하기에 불러오기를 연결한다.</summary>
        public bool CanContinue => false;
        public string NewGameScenePath => newGameScenePath;
        public bool IsStarting { get; private set; }
        /// <summary>테스트: 씬 로드를 대신한다.</summary>
        internal Func<string, AsyncOperation> SceneLoaderForTests { get; set; }

        protected override AliceMenuList List => ui.titleMenu.menu;

        void Start()
        {
            EscapeKeyClaim.Claim(this);
            CursorClaim.Claim(this);
            ui.OpenTitle(CanContinue);
            Bind();
            ShowMain(RowNewGame);
        }

        void OnDisable()
        {
            EscapeKeyClaim.Release(this);
            CursorClaim.Release(this, false); // 다음 씬이 스스로 잠근다
        }

        void Update()
        {
            if (InSettings && EscapePressed) LeaveSettings();
        }

        void ShowMain(int at)
        {
            var t = ui.texts;
            ShowRows(new[] { t.titleContinue, t.titleNew, t.titleSettings, t.titleQuit }, at, new[] { !CanContinue, false, false, false });
        }

        protected override void LeaveSettings() => ShowMain(RowSettings);

        protected override void Choose(int row)
        {
            if (row == RowNewGame) StartNewGame();
            else if (row == RowSettings) ShowSettings();
            else if (row != RowContinue) Quit();
        }

        /// <summary>초원 오프닝부터 새 게임을 시작한다. 이미 시작했거나 로드가 시작되지 못하면 false이고 세션은 그대로다.</summary>
        public bool StartNewGame()
        {
            if (IsStarting) return false;
            var load = SceneLoaderForTests != null ? SceneLoaderForTests(newGameScenePath) : StageSceneLoader.LoadSingle(newGameScenePath);
            if (load == null) return false;
            IsStarting = true;
            GameSessionState.StartNewGame();
            StartCoroutine(FadeAndEnter(load));
            return true;
        }

        IEnumerator FadeAndEnter(AsyncOperation load)
        {
            load.allowSceneActivation = false;
            List.enabled = false;
            group.blocksRaycasts = false;
            for (float t = 0f; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - t / fadeSeconds;
                yield return null;
            }
            group.alpha = 0f;
            load.allowSceneActivation = true;
        }

        static void Quit()
        {
            if (Application.isEditor) Debug.Log("[OfficialTitleScreen] quit selected (ignored in the Editor)");
            else Application.Quit();
        }
    }
}
