using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 스테이지 씬 로드(7단계). Build Settings에 등록된 경로만 Single로 비동기 로드한다.
    /// 7-2: 로드 중에는 백그라운드 로딩 우선순위를 높이고(완료 시 원래 값으로 복원) 오래 걸리면 작은 "불러오는 중…" 안내를 띄운다
    /// (<see cref="StageLoadingIndicator"/>). 화면은 호출 측 암전이 맡는다.
    /// </summary>
    public static class StageSceneLoader
    {
        /// <summary>로드 중 백그라운드 로딩 우선순위 [임시 7-2]. 측정: 거인의 방 로드 BelowNormal 7.6~10.6초 → High 6.5~6.7초(에디터).</summary>
        public static ThreadPriority LoadPriority { get; set; } = ThreadPriority.High;
        /// <summary>로드가 이 시간(실시간 초) 이상 걸리면 "불러오는 중…"을 띄운다 [임시 7-2]. 음수면 띄우지 않는다.</summary>
        public static float LoadingNoticeDelay { get; set; } = 1f;

        public static bool IsRegistered(string scenePath) =>
            !string.IsNullOrEmpty(scenePath) && SceneUtility.GetBuildIndexByScenePath(scenePath) >= 0;

        public static AsyncOperation LoadSingle(string scenePath)
        {
            if (!IsRegistered(scenePath))
            {
                Debug.LogError($"[StageSceneLoader] Scene is not in Build Settings: '{scenePath}'");
                return null;
            }
            var previous = Application.backgroundLoadingPriority;
            Application.backgroundLoadingPriority = LoadPriority;
            AsyncOperation op = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
            if (op == null)
            {
                Application.backgroundLoadingPriority = previous;
                Debug.LogError($"[StageSceneLoader] Failed to start loading '{scenePath}'");
                return null;
            }
            op.completed += _ => Application.backgroundLoadingPriority = previous;
            if (LoadingNoticeDelay >= 0f) StageLoadingIndicator.Track(op, LoadingNoticeDelay);
            return op;
        }
    }
}
