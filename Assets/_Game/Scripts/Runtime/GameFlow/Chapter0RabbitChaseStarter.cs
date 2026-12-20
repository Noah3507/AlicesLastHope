using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 초원 흰토끼 추격 시작(Step 13-1, DD-124). 아트 패키지의 <see cref="RabbitChasePath"/>(playOnStart 끔)를
    /// 게임플레이 시작(<see cref="Chapter0Director.GameplayStarted"/>, 오프닝 대사·페이드인 뒤) 이후 정확히 한 번 출발시킨다.
    /// 진행 상태(토끼굴 진입 등)는 바꾸지 않는다. 컷씬이 직접 시작하려면 autoStart를 끄고 <see cref="Begin"/>을 부른다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Chapter0RabbitChaseStarter : MonoBehaviour
    {
        [SerializeField] Chapter0Director director;
        [SerializeField] RabbitChasePath chase;
        [Tooltip("켜면 게임플레이 시작 뒤 자동 출발. 컷씬에서 시작할 땐 끄고 Begin() 호출")]
        [SerializeField] bool autoStart = true;

        bool gameplayStarted;
        bool requested;

        public RabbitChasePath Chase => chase;
        public bool AutoStart => autoStart;
        /// <summary>Begin을 경로에 전달했는지(한 번만).</summary>
        public bool Started { get; private set; }
        public int BeginCalls { get; private set; }

        public void Configure(Chapter0Director director, RabbitChasePath chase, bool autoStart = true)
        {
            Unsubscribe();
            this.director = director;
            this.chase = chase;
            this.autoStart = autoStart;
            if (isActiveAndEnabled) Subscribe();
        }

        /// <summary>외부(컷씬) 시작 요청. 경로가 준비되면 다음 Update에서 한 번만 출발한다.</summary>
        public void Begin() => requested = true;

        void OnEnable() => Subscribe();
        void OnDisable() => Unsubscribe();

        void Subscribe()
        {
            if (director == null) return;
            director.GameplayStarted -= OnGameplayStarted;
            director.GameplayStarted += OnGameplayStarted;
        }

        void Unsubscribe()
        {
            if (director != null) director.GameplayStarted -= OnGameplayStarted;
        }

        void OnGameplayStarted() => gameplayStarted = true;

        void Update()
        {
            if (Started || chase == null) return;
            bool want = requested || (autoStart && (gameplayStarted || (director != null && director.HasGameplayStarted)));
            if (!want) return;
            // 경로의 Start(첫 위치·대기 자세)가 끝난 뒤에만 출발시킨다. 그 전에 Begin하면 Start가 대기로 되돌려 출발이 사라진다.
            if (!chase.isActiveAndEnabled || !chase.IsWaiting || chase.IsDone || chase.CurrentLeg != 0) return;
            chase.Begin();
            BeginCalls++;
            Started = true;
        }
    }
}
