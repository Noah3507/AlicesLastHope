using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 스테이지 씬을 경로로 불러온다(DD-042). Build Settings에 등록된 씬만 불러오므로 Editor·PlayMode 테스트·Windows 빌드가 같은 경로를 쓴다.
    /// 이름이 같은 씬이 여러 개여도 경로로 찾으므로 잘못 불러오지 않는다. 범용 씬 관리 프레임워크가 아니다.
    /// </summary>
    public static class StageSceneLoader
    {
        /// <summary>경로가 Build Settings에 등록돼 있는지.</summary>
        public static bool IsRegistered(string scenePath) =>
            !string.IsNullOrEmpty(scenePath) && SceneUtility.GetBuildIndexByScenePath(scenePath) >= 0;

        /// <summary>
        /// 씬을 Single 모드로 비동기 로드한다. 등록되지 않았거나 로드를 시작하지 못하면 오류를 남기고 null을 돌려준다
        /// (호출한 쪽이 입력 제한 등을 되돌려야 한다).
        /// </summary>
        public static AsyncOperation LoadSingle(string scenePath)
        {
            if (!IsRegistered(scenePath))
            {
                Debug.LogError($"[StageSceneLoader] Scene is not in Build Settings: '{scenePath}'");
                return null;
            }
            AsyncOperation op = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
            if (op == null) Debug.LogError($"[StageSceneLoader] Failed to start loading '{scenePath}'");
            return op;
        }
    }
}
