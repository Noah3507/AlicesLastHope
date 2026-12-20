using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 아기 인형 상태 → Animator 표시(Step 10). 논리를 바꾸지 않고 보여 주기만 한다(모델·애니메이션을 바꿔도 로직 불변).
    /// <list type="bullet">
    /// <item>상태마다 시작 0인 구간을 쓰고, 배속은 조정 데이터의 구간 길이 / 논리 시간. 0이 아닌 시작은 Step 9의 fixedTimeOffset = clipTime / 배속을 쓴다(DD-100).</item>
    /// <item>Swing은 예고 끝에서 한 번 재생을 시작해 3회차가 이어진다(회차마다 다시 시작하지 않음). Recover는 1배속으로 팔을 내린 뒤 Animator 전환으로 Idle에 이어진다.</item>
    /// <item>Chase 중 실제로 거의 움직이지 않으면(벽·앨리스 앞) Idle 자세를 보인다.</item>
    /// <item>applyRootMotion은 끈다(이동은 CharacterController가 소유).</item>
    /// </list>
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class BabyDollAnimatorDriver : MonoBehaviour
    {
        public const string IdleState = "Idle", ChaseState = "Chase", WindupState = "Windup", SwingState = "Swing",
            RecoverState = "Recover", HitState = "Hit", DeathState = "Death";
        public const string SpeedParam = "Speed";
        public static readonly int SpeedId = Animator.StringToHash(SpeedParam);

        [SerializeField] BabyDollController controller;
        [SerializeField] Animator animator;

        int shownEpoch = -1;
        string shownState;

        public Animator Animator => animator;
        /// <summary>마지막으로 요청한 Animator 상태 이름(진단·테스트).</summary>
        public string ShownState => shownState;
        public float ShownSpeed { get; private set; } = 1f;
        public float ShownOffset { get; private set; }

        public void Configure(BabyDollController c, Animator a)
        {
            controller = c;
            animator = a;
        }

        void Awake()
        {
            if (controller == null) controller = GetComponent<BabyDollController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
        }

        void Update()
        {
            if (controller == null || animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            var t = controller.Tuning;
            if (t == null) return;
            var brain = controller.Brain;
            string want; BabyClipSegment seg; float speed;
            switch (brain.State)
            {
                case BabyDollState.Chase:
                    // 걷기 표시 전환에 여유(들어갈 때 최소 속도, 나올 때 그 절반)를 두어 경계에서 걷기 클립이 매 프레임 처음부터 다시 시작하지 않게 한다.
                    bool wasWalking = shownState == ChaseState;
                    bool moving = controller.HorizontalSpeed >= (wasWalking ? t.chaseVisualMinSpeed * 0.5f : t.chaseVisualMinSpeed);
                    if (moving) { want = ChaseState; seg = t.chase; speed = t.ChaseSpeed; }
                    else { want = IdleState; seg = t.idle; speed = 1f; }
                    break;
                case BabyDollState.Windup: want = WindupState; seg = t.windupClip; speed = seg.SpeedFor(t.windup); break;
                case BabyDollState.Swing: want = SwingState; seg = t.swingClip; speed = t.SwingSpeed; break;
                case BabyDollState.Recover: want = RecoverState; seg = t.recoverClip; speed = 1f; break;
                case BabyDollState.Hit: want = HitState; seg = t.hitClip; speed = seg.SpeedFor(t.hitStun); break;
                case BabyDollState.Dead: want = DeathState; seg = t.deathClip; speed = seg.SpeedFor(t.deathDuration); break;
                default: want = IdleState; seg = t.idle; speed = 1f; break;
            }
            // 같은 Animator 상태라도 새 진입(Epoch)이면 처음부터 다시(재피격 등). 단 Swing 회차·Chase/Idle 표시 전환은 Epoch가 아니다.
            bool restart = brain.Epoch != shownEpoch && !(want == shownState && (want == IdleState || want == ChaseState));
            if (!restart && want == shownState) return;
            Play(want, seg, speed);
            shownEpoch = brain.Epoch;
        }

        void Play(string state, BabyClipSegment seg, float speed)
        {
            speed = speed > 1e-4f && !float.IsNaN(speed) && !float.IsInfinity(speed) ? speed : 1f;
            animator.SetFloat(SpeedId, speed);
            // 상태 시간 = 클립 시간 / 배속(Step 9 DD-100 계약).
            float offset = seg.clipStart / speed;
            animator.CrossFadeInFixedTime(state, seg.blendIn, 0, offset);
            shownState = state;
            ShownSpeed = speed;
            ShownOffset = offset;
        }
    }
}
