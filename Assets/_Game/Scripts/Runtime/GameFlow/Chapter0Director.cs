using System;
using System.Collections;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>씬 시작 경로(3단계).</summary>
    public enum Chapter0StartMode
    {
        /// <summary>오프닝을 이미 본 세션: 오프닝 없이 곧바로 게임플레이를 시작한다.</summary>
        Direct = 0,
        /// <summary>오프닝을 보지 않은 세션: 오프닝(<see cref="Chapter0Opening"/>)을 재생한 뒤 게임플레이를 시작한다.</summary>
        Opening = 1,
    }

    /// <summary>
    /// 스테이지 도입 연출(<see cref="Chapter0Opening"/>)을 재생할지 정하는 세션 기록(7단계).
    /// 초원은 오프닝 시청 기록, 거인의 방은 도착 연출 시청 기록을 본다. 정상 완료(Completed)만 기록한다.
    /// </summary>
    public enum Chapter0IntroPolicy
    {
        /// <summary>초원: <see cref="GameSessionState.OpeningSeen"/>(기존 동작).</summary>
        OpeningOncePerSession = 0,
        /// <summary>거인의 방: <see cref="GameSessionState.GiantRoomArrivalSeen"/>. 같은 스테이지 재시작에서는 생략한다.</summary>
        ArrivalOncePerSession = 1,
        /// <summary>마력숲(Step 11): 디렉터 도입 연출 없음. 도착 연출은 스테이지 흐름(ForestFlow)이 세션 기록으로 직접 맡는다.</summary>
        StageFlow = 2,
    }

    /// <summary>재시작과 함께 적용할 세션 변경(개발 도구·이후 타이틀 메뉴용). 실제 씬 로드 요청이 시작될 때만 적용한다.</summary>
    public enum Chapter0RestartSession
    {
        /// <summary>세션 유지(일반 재시작).</summary>
        Keep = 0,
        /// <summary>새 게임: <see cref="GameSessionState.StartNewGame"/>(오프닝 다시 재생).</summary>
        NewGame = 1,
        /// <summary>오프닝 시청 처리(오프닝 생략).</summary>
        MarkOpeningSeen = 2,
    }

    /// <summary>
    /// 챕터 0 초원 씬의 진행 관리자(TD-03). 초원 진행 상태(<see cref="Chapter0MeadowProgress"/>)를 들고 세션 상태를 참조하며
    /// 시작 경로 선택·게임플레이 시작 이벤트·스테이지 재시작을 처리한다. 씬에 하나만 둔다. 씬을 다시 불러오면 새 진행 상태로 시작한다.
    ///
    /// 시작 경로(3단계): Awake에서 <see cref="GameSessionState.OpeningSeen"/>을 보고 고른다.
    /// - Opening: Awake에서 오프닝을 준비(첫 렌더링 전 암전·입력 제한)하고 Start에서 시작한다. 정상 완료 또는 안전한 Abnormal 종료 뒤 게임플레이 시작.
    /// - Direct: 암전·오프닝 입력 제한 없이, 씬의 일반 Start 초기화가 모두 끝나도록 한 프레임 뒤 게임플레이 시작.
    ///
    /// <see cref="GameplayStarted"/> 계약: 디렉터 인스턴스당 최대 한 번. 정상 오프닝·Direct·안전한 Abnormal 뒤에 발생하고, 중단(Aborted)·
    /// 재시작 진행 중(로드 요청 포함)·디렉터 비활성 중에는 발생하지 않는다. 막혀 있던 시작은 재시작 실패·취소 뒤나 디렉터가 다시 켜질 때 처리한다.
    /// <see cref="HasGameplayStarted"/>를 먼저 켠 뒤 구독자를 하나씩 호출하고, 구독자 예외는 기록 후 다음 구독자로 넘어간다.
    /// 구독자가 재시작을 요청하거나 디렉터를 꺼도 이미 시작된 사실은 바뀌지 않으며 남은 구독자도 이벤트를 받는다.
    /// 후속 구독자(목표 UI·흰 토끼 등)는 OnEnable에서 구독·OnDisable에서 해제하고, 늦게 켜지면 HasGameplayStarted를 확인한다.
    ///
    /// 시청 기록: 오프닝 정상 완료만 기록하며, GameplayStarted와 같은 유효성 검사(디렉터 활성, 재시작·로드 요청 아님, 아직 시작 전)를 통과할 때
    /// 함께 처리한다. 재시작 중 끝난 오프닝은 기록하지 않고 보류했다가, 재시작이 실패·취소되면 그때 처리한다.
    /// 디렉터는 이 씬의 다른 컴포넌트보다 늦게 Awake한다(DefaultExecutionOrder 100): 오프닝 준비가 켜진 ScreenFader에 암전을 요청하도록.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class Chapter0Director : MonoBehaviour
    {
        [Tooltip("게임플레이 입력 제한. 재시작 동안 입력을 막는다.")]
        [SerializeField] GameplayInputGate inputGate;
        [Tooltip("오프닝(오프닝을 보지 않은 세션에서 재생). 비우면 항상 Direct로 시작한다.")]
        [SerializeField] Chapter0Opening opening;
        [Tooltip("토끼굴 진입 연출(6단계). 진단·개발 도구가 상태를 읽는다.")]
        [SerializeField] Chapter0RabbitHoleEntry rabbitHoleEntry;
        [Tooltip("도입 연출 재생 기준(7단계). 초원 OpeningOncePerSession, 거인의 방 ArrivalOncePerSession.")]
        [SerializeField] Chapter0IntroPolicy introPolicy = Chapter0IntroPolicy.OpeningOncePerSession;
        [Tooltip("켜면 이동·F 최초 튜토리얼을 이미 끝낸 상태로 시작한다(거인의 방). 초원은 끔.")]
        [SerializeField] bool startWithTutorialsDone;
        [Tooltip("토끼굴 진입 뒤 불러올 다음 스테이지 씬 경로(Build Settings 등록 필수). 비었거나 미등록이면 전환 요청을 거절한다.")]
        [SerializeField] string nextStageScenePath;

        /// <summary>현재 초원 진행 상태. 씬마다 새로 만든다.</summary>
        public Chapter0MeadowProgress Progress { get; private set; } = new();
        public GameplayInputGate InputGate => inputGate;
        public Chapter0Opening Opening => opening;
        public Chapter0RabbitHoleEntry RabbitHoleEntry => rabbitHoleEntry;
        public Chapter0StartMode StartMode { get; private set; }
        /// <summary>이 디렉터에서 게임플레이 시작 이벤트가 이미 발생했는지(이벤트보다 먼저 켜진다).</summary>
        public bool HasGameplayStarted { get; private set; }
        /// <summary>게임플레이 시작 조건은 갖췄지만 재시작·비활성 때문에 보류 중인지(진단용).</summary>
        public bool IsGameplayStartPending => startReady && !HasGameplayStarted;
        public bool IsRestarting { get; private set; }
        /// <summary>씬 로드를 이미 요청했는지. 요청한 로드는 취소할 수 없으므로 이후 재시작 요청은 모두 무시한다.</summary>
        public bool IsLoadRequested => pendingLoad != null;
        /// <summary>마지막 재시작 실패 이유(진단용). 성공하면 씬이 바뀌므로 이 인스턴스에서는 비어 있다.</summary>
        public string LastRestartError { get; private set; }
        /// <summary>테스트용: 지정하면 이 경로를 다시 불러온다(실패 경로 검증). 기본은 이 씬의 경로.</summary>
        public string ScenePathOverride { get; set; }

        /// <summary>재시작을 시작한 순간(입력 제한 직후, 씬 로드 전) 발생한다.</summary>
        public event Action RestartStarted;
        /// <summary>재시작이 실패해 입력 제한을 되돌렸을 때 발생한다.</summary>
        public event Action<string> RestartFailed;
        /// <summary>게임플레이 시작(오프닝 뒤 또는 Direct). 디렉터 인스턴스당 최대 한 번.</summary>
        public event Action GameplayStarted;

        public string ScenePath => string.IsNullOrEmpty(ScenePathOverride) ? gameObject.scene.path : ScenePathOverride;
        public Chapter0IntroPolicy IntroPolicy => introPolicy;
        public bool StartWithTutorialsDone => startWithTutorialsDone;
        public string NextStageScenePath => nextStageScenePath;
        /// <summary>현재(또는 마지막) 떠나기 요청이 불러오는 씬 경로(진단용). 같은 스테이지 재시작이면 <see cref="ScenePath"/>.</summary>
        public string LeaveTargetPath { get; private set; }
        /// <summary>이번 세션에서 이 스테이지의 도입 연출을 이미 봤는지(<see cref="IntroPolicy"/> 기준).</summary>
        public bool IntroSeen => introPolicy switch
        {
            Chapter0IntroPolicy.ArrivalOncePerSession => GameSessionState.GiantRoomArrivalSeen,
            Chapter0IntroPolicy.StageFlow => true,
            _ => GameSessionState.OpeningSeen,
        };

        /// <summary>테스트 전용: 씬 로드 시작을 대신한다(로드 실패 경로 재현). null이면 <see cref="StageSceneLoader.LoadSingle"/>.</summary>
        internal Func<string, AsyncOperation> SceneLoaderForTests { get; set; }

        Coroutine restartRoutine;
        Coroutine directRoutine;
        AsyncOperation pendingLoad;
        Chapter0RestartSession restartSession;
        bool started;          // Start가 실행됐는지
        bool startReady;       // 게임플레이를 시작할 조건을 갖췄는지(Direct 한 프레임 경과, 또는 오프닝 종료)
        bool markSeenOnStart;  // 시작 처리 때 시청 기록을 남길지(오프닝 정상 완료)

        public void SetInputGate(GameplayInputGate gate) => inputGate = gate;
        public void SetRabbitHoleEntry(Chapter0RabbitHoleEntry entry) => rabbitHoleEntry = entry;
        public void SetNextStageScenePath(string scenePath) => nextStageScenePath = scenePath;

        /// <summary>테스트·수동 구성용(빌더는 직렬화 값으로 연결): 도입 정책·튜토리얼 완료 시작·도입 연출. Awake 전에(비활성 오브젝트에서) 불러야 한다.</summary>
        internal void ConfigureStage(Chapter0IntroPolicy policy, bool tutorialsDone, Chapter0Opening intro)
        {
            introPolicy = policy;
            startWithTutorialsDone = tutorialsDone;
            opening = intro;
        }

        /// <summary>
        /// 토끼굴 진입 연출이 암전 유지까지 마친 뒤 다음 장소(거인의 방, 7단계)로의 전환을 요청한다(<see cref="Chapter0RabbitHoleEntry"/>).
        /// 이미 재시작 중이거나 로드를 요청했으면 true("이미 스테이지를 떠나는 중", 중복 로드 없음). 그 밖에는 <see cref="RequestLoad"/>의 결과
        /// (true = 떠나는 중, false = 거절). 세션 기록은 바꾸지 않는다(세션 유지).
        /// </summary>
        public bool RequestRabbitHoleTransition()
        {
            if (IsRestarting || IsLoadRequested) return true;
            return RequestLoad(nextStageScenePath);
        }

        void Awake()
        {
            if (startWithTutorialsDone)
            {
                // 이전 스테이지에서 이동·F 튜토리얼을 이미 마쳤다(거인의 방). 구독자가 생기기 전이라 화면에는 아무것도 나오지 않는다.
                Progress.MarkMoveTutorialDone();
                Progress.MarkInteractTutorialDone();
            }
            if (!IntroSeen && opening != null)
            {
                // 이 Prepare 도중 처리기가 오프닝을 끈 경우(Idle → Aborted)도 오프닝 경로로 둔다: Start에서 Begin이 실패하고
                // Aborted 계약대로 게임플레이를 시작하지 않는다. 그 밖의 거부(비활성 등)는 기존처럼 Direct.
                bool wasIdle = opening.State == Chapter0OpeningState.Idle;
                if (opening.Prepare() || (wasIdle && opening.State == Chapter0OpeningState.Aborted))
                {
                    StartMode = Chapter0StartMode.Opening;
                    return;
                }
            }
            if (!IntroSeen)
                Debug.LogWarning("[Chapter0Director] Intro (" + introPolicy + ") not seen but no usable Chapter0Opening; starting directly.", this);
            StartMode = Chapter0StartMode.Direct;
        }

        void Start()
        {
            started = true;
            if (StartMode == Chapter0StartMode.Opening)
            {
                if (opening != null && opening.Begin(OnOpeningFinished)) return;
                // 시작하지 못했다(오프닝이 이미 중단됨 등). 오프닝이 스스로 소유권을 정리했으므로 게임플레이 시작만 진행한다.
                Debug.LogWarning("[Chapter0Director] Opening could not begin (state " + (opening != null ? opening.State.ToString() : "missing") + "); starting gameplay without it.", this);
                if (opening == null || opening.State != Chapter0OpeningState.Aborted) MarkReady(false);
                return;
            }
            directRoutine = StartCoroutine(DirectStart());
        }

        IEnumerator DirectStart()
        {
            yield return null; // 씬의 일반 Start 초기화가 모두 끝난 뒤(Start에서 구독하는 컴포넌트도 놓치지 않게)
            directRoutine = null;
            MarkReady(false);
        }

        void OnOpeningFinished(Chapter0OpeningResult result)
        {
            if (result == Chapter0OpeningResult.Aborted || result == Chapter0OpeningResult.None) return;
            MarkReady(result == Chapter0OpeningResult.Completed);
        }

        void MarkReady(bool openingCompleted)
        {
            if (startReady) return;
            startReady = true;
            markSeenOnStart = openingCompleted;
            TryBeginGameplay();
        }

        /// <summary>시청 기록과 GameplayStarted를 같은 유효성 검사 뒤에 처리한다. 막히면 보류하고 나중에 다시 시도한다.</summary>
        void TryBeginGameplay()
        {
            if (!startReady || HasGameplayStarted) return;
            if (!isActiveAndEnabled || IsRestarting || IsLoadRequested) return; // 보류(재시작 실패·취소, 다시 켜짐에서 재시도)
            if (markSeenOnStart)
            {
                if (introPolicy == Chapter0IntroPolicy.ArrivalOncePerSession) GameSessionState.MarkGiantRoomArrivalSeen();
                else GameSessionState.MarkOpeningSeen();
            }
            HasGameplayStarted = true;
            var handlers = GameplayStarted;
            if (handlers == null) return;
            foreach (var d in handlers.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e, this); }
            }
        }

        /// <summary>
        /// 스테이지를 처음부터 다시 시작한다: 입력 제한 → 같은 씬을 경로로 다시 로드(<see cref="RequestLoad"/>와 같은 경로).
        /// 오프닝 시청 여부(세션)는 유지되고, 진행 상태·안전 위치·낙하 복구 상태는 새 씬과 함께 새로 만들어진다.
        /// 이미 재시작 중이거나(로드 요청 뒤 포함) 디렉터가 비활성이면 false.
        /// </summary>
        public bool RequestRestart() => RequestRestart(Chapter0RestartSession.Keep);

        /// <summary>
        /// 세션 변경과 함께 재시작한다. 세션 변경은 씬 로드 요청이 실제로 시작될 때만 적용하므로 거부·중복 요청·로드 실패·로드 요청 전 취소에서는
        /// 세션 상태가 바뀌지 않는다.
        /// </summary>
        public bool RequestRestart(Chapter0RestartSession session) => BeginLeave(ScenePath, session);

        /// <summary>
        /// 다른 스테이지 씬을 불러온다(7단계: 초원 → 거인의 방). 재시작과 같은 입력 제한·코루틴·실패(Fail)·비활성화 취소 경로를 쓰고 대상 경로만 다르다.
        /// 세션 기록은 바꾸지 않는다. 경로가 비었거나 Build Settings에 없으면 아무것도 바꾸지 않고 false(거절). 이미 떠나는 중이거나 비활성이면 false.
        /// </summary>
        public bool RequestLoad(string scenePath)
        {
            if (IsRestarting) return false;
            if (string.IsNullOrEmpty(scenePath) || !StageSceneLoader.IsRegistered(scenePath))
            {
                LastRestartError = string.IsNullOrEmpty(scenePath) ? "No next stage scene path" : $"Scene is not in Build Settings: '{scenePath}'";
                Debug.LogError("[Chapter0Director] Stage load refused: " + LastRestartError, this);
                return false;
            }
            return BeginLeave(scenePath, Chapter0RestartSession.Keep);
        }

        /// <summary>
        /// 다른 스테이지 씬을 새 게임 세션으로 불러온다(7-2 임시 완료 화면 → 초원 새 게임, U-9). 세션 초기화는 로드가 실제로 시작될 때만 적용한다.
        /// 경로가 비었거나 Build Settings에 없거나 이미 떠나는 중이면 false.
        /// </summary>
        public bool RequestNewGame(string scenePath)
        {
            if (IsRestarting) return false;
            if (string.IsNullOrEmpty(scenePath) || !StageSceneLoader.IsRegistered(scenePath))
            {
                LastRestartError = string.IsNullOrEmpty(scenePath) ? "No new game scene path" : $"Scene is not in Build Settings: '{scenePath}'";
                Debug.LogError("[Chapter0Director] New game load refused: " + LastRestartError, this);
                return false;
            }
            return BeginLeave(scenePath, Chapter0RestartSession.NewGame);
        }

        bool BeginLeave(string targetPath, Chapter0RestartSession session)
        {
            if (IsRestarting) return false;
            if (!isActiveAndEnabled)
            {
                LastRestartError = "Director is inactive";
                Debug.LogWarning("[Chapter0Director] Restart ignored: director is inactive.", this);
                return false;
            }
            IsRestarting = true;
            LeaveTargetPath = targetPath;
            restartSession = session;
            LastRestartError = null;
            if (inputGate != null) inputGate.Block(this);
            RestartStarted?.Invoke();
            if (!IsRestarting) return false; // RestartStarted 구독자가 디렉터를 꺼서 취소됨
            restartRoutine = StartCoroutine(RestartRoutine());
            return true;
        }

        IEnumerator RestartRoutine()
        {
            yield return null; // 제한이 걸린 프레임을 한 번 넘겨 같은 프레임 입력이 섞이지 않게 한다.

            AsyncOperation op = null;
            string error = null;
            string target = LeaveTargetPath;
            try { op = SceneLoaderForTests != null ? SceneLoaderForTests(target) : StageSceneLoader.LoadSingle(target); }
            catch (Exception e) { error = e.Message; }
            if (op == null)
            {
                Fail(error ?? $"Could not load '{target}'");
                yield break;
            }
            pendingLoad = op;
            ApplyRestartSession();
            // 성공하면 이 씬과 함께 이 컴포넌트·입력 제한 게이트가 사라지므로 따로 풀 필요가 없다.
            while (!op.isDone) yield return null;
        }

        void ApplyRestartSession()
        {
            switch (restartSession)
            {
                case Chapter0RestartSession.NewGame: GameSessionState.StartNewGame(); break;
                case Chapter0RestartSession.MarkOpeningSeen: GameSessionState.MarkOpeningSeen(); break;
            }
            restartSession = Chapter0RestartSession.Keep;
        }

        void Fail(string error)
        {
            LastRestartError = error;
            IsRestarting = false;
            restartRoutine = null;
            restartSession = Chapter0RestartSession.Keep;
            if (inputGate != null) inputGate.Unblock(this);
            Debug.LogError("[Chapter0Director] Restart failed: " + error, this);
            RestartFailed?.Invoke(error);
            TryBeginGameplay(); // 재시작 중 보류된 게임플레이 시작(오프닝 종료 포함)을 처리한다
        }

        void OnEnable()
        {
            if (!started) return; // Start 전 최초 활성화는 Start가 처리한다
            // 비활성화로 멈춘 Direct 대기를 다시 시작하거나, 비활성 중 보류된 시작을 처리한다.
            if (StartMode == Chapter0StartMode.Direct && !startReady) { if (directRoutine == null) directRoutine = StartCoroutine(DirectStart()); }
            else TryBeginGameplay();
        }

        void OnDisable()
        {
            // enabled = false는 이 컴포넌트의 코루틴을 멈추지 않는다(게임 오브젝트 비활성화만 멈춘다). 남은 Direct 대기를 직접 멈추고,
            // 다시 켜지면 OnEnable이 새로 시작한다(같은 프레임에 끄고 켜도 대기는 하나뿐).
            if (directRoutine != null) StopCoroutine(directRoutine);
            directRoutine = null;
            if (!IsRestarting) return;
            if (pendingLoad == null)
            {
                // 로드 요청 전: 대기 중인 재시작을 취소하고 이 재시작의 입력 제한만 푼다(enabled = false만으로는 코루틴이 멈추지 않는다).
                if (restartRoutine != null) StopCoroutine(restartRoutine);
                restartRoutine = null;
                IsRestarting = false;
                restartSession = Chapter0RestartSession.Keep;
                LastRestartError = "Restart cancelled before loading (director disabled)";
                if (inputGate != null) inputGate.Unblock(this);
                return;
            }
            // 로드 요청 뒤: LoadSceneAsync는 취소할 수 없다. 재시작 상태와 입력 제한을 그대로 두어 다시 켜져도 중복 로드를 요청하지 않는다.
            // 씬이 바뀌면 이 컴포넌트와 게이트가 함께 사라진다.
        }
    }
}
