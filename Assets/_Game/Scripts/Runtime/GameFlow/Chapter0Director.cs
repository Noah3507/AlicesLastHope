using System;
using System.Collections;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 챕터 0 초원 씬의 진행 관리자(TD-03). 초원 진행 상태(<see cref="Chapter0MeadowProgress"/>)를 들고 세션 상태를 참조하며 스테이지 재시작을 처리한다.
    /// 씬에 하나만 둔다. 상태 범위는 초원 씬이며 씬을 다시 불러오면 새 진행 상태로 시작한다.
    /// 이후 단계 연결 지점: 오프닝(3단계)은 <see cref="GameSessionState.OpeningSeen"/>을 보고 Start에서 시작 흐름을 고르고,
    /// 페이드(2단계)는 <see cref="RestartRoutine"/>의 "페이드 아웃" 자리에 들어간다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0Director : MonoBehaviour
    {
        [Tooltip("게임플레이 입력 제한. 재시작 동안 입력을 막는다.")]
        [SerializeField] GameplayInputGate inputGate;

        /// <summary>현재 초원 진행 상태. 씬마다 새로 만든다.</summary>
        public Chapter0MeadowProgress Progress { get; private set; } = new();
        public GameplayInputGate InputGate => inputGate;
        public bool IsRestarting { get; private set; }
        /// <summary>씬 로드를 이미 요청했는지. 요청한 로드는 취소할 수 없으므로 이후 재시작 요청은 모두 무시한다.</summary>
        public bool IsLoadRequested => pendingLoad != null;
        /// <summary>마지막 재시작 실패 이유(진단용). 성공하면 씬이 바뀌므로 이 인스턴스에서는 비어 있다.</summary>
        public string LastRestartError { get; private set; }
        /// <summary>테스트용: 지정하면 이 경로를 다시 불러온다(실패 경로 검증). 기본은 이 씬의 경로.</summary>
        public string ScenePathOverride { get; set; }

        /// <summary>재시작을 시작한 순간(입력 제한 직후, 씬 로드 전) 발생한다. 페이드 등은 여기서가 아니라 RestartRoutine 안에 연결한다.</summary>
        public event Action RestartStarted;
        /// <summary>재시작이 실패해 입력 제한을 되돌렸을 때 발생한다.</summary>
        public event Action<string> RestartFailed;

        public string ScenePath => string.IsNullOrEmpty(ScenePathOverride) ? gameObject.scene.path : ScenePathOverride;

        Coroutine restartRoutine;
        AsyncOperation pendingLoad;

        public void SetInputGate(GameplayInputGate gate) => inputGate = gate;

        /// <summary>
        /// 스테이지를 처음부터 다시 시작한다: 입력 제한 → (이후 페이드) → 같은 씬을 경로로 다시 로드.
        /// 오프닝 시청 여부(세션)는 유지되고, 진행 상태·안전 위치·낙하 복구 상태는 새 씬과 함께 새로 만들어진다.
        /// 이미 재시작 중이거나(로드 요청 뒤 포함) 디렉터가 비활성이면 false.
        /// </summary>
        public bool RequestRestart()
        {
            if (IsRestarting) return false;
            if (!isActiveAndEnabled)
            {
                LastRestartError = "Director is inactive";
                Debug.LogWarning("[Chapter0Director] Restart ignored: director is inactive.", this);
                return false;
            }
            IsRestarting = true;
            LastRestartError = null;
            if (inputGate != null) inputGate.Block(this);
            RestartStarted?.Invoke();
            if (!IsRestarting) return false; // RestartStarted 구독자가 디렉터를 꺼서 취소됨
            restartRoutine = StartCoroutine(RestartRoutine());
            return true;
        }

        IEnumerator RestartRoutine()
        {
            // [2단계 연결 지점] 여기서 화면 페이드 아웃을 기다린다. 지금은 없음.
            yield return null; // 제한이 걸린 프레임을 한 번 넘겨 같은 프레임 입력이 섞이지 않게 한다.

            AsyncOperation op = null;
            string error = null;
            try { op = StageSceneLoader.LoadSingle(ScenePath); }
            catch (Exception e) { error = e.Message; }
            if (op == null)
            {
                Fail(error ?? $"Could not load '{ScenePath}'");
                yield break;
            }
            pendingLoad = op;
            // 성공하면 이 씬과 함께 이 컴포넌트·입력 제한 게이트가 사라지므로 따로 풀 필요가 없다.
            while (!op.isDone) yield return null;
        }

        void Fail(string error)
        {
            LastRestartError = error;
            IsRestarting = false;
            restartRoutine = null;
            if (inputGate != null) inputGate.Unblock(this);
            Debug.LogError("[Chapter0Director] Restart failed: " + error, this);
            RestartFailed?.Invoke(error);
        }

        void OnDisable()
        {
            if (!IsRestarting) return;
            if (pendingLoad == null)
            {
                // 로드 요청 전: 대기 중인 재시작을 취소하고 이 재시작의 입력 제한만 푼다(enabled = false만으로는 코루틴이 멈추지 않는다).
                if (restartRoutine != null) StopCoroutine(restartRoutine);
                restartRoutine = null;
                IsRestarting = false;
                LastRestartError = "Restart cancelled before loading (director disabled)";
                if (inputGate != null) inputGate.Unblock(this);
                return;
            }
            // 로드 요청 뒤: LoadSceneAsync는 취소할 수 없다. 재시작 상태와 입력 제한을 그대로 두어 다시 켜져도 중복 로드를 요청하지 않는다.
            // 씬이 바뀌면 이 컴포넌트와 게이트가 함께 사라진다.
        }
    }
}
