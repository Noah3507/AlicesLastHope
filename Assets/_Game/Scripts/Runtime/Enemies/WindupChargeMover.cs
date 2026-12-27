using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 태엽 인형의 돌진 이동(시험 기능). 아기 인형 프리팹 복사본에 붙이면 추적할 때 걷는 대신 "감기 → 돌진 → 멈춤"으로 움직인다.
    /// <list type="bullet">
    /// <item>공격, 피해, 피격, 사망은 <see cref="BabyDollController"/>와 <see cref="BabyDollBrain"/>이 그대로 맡는다.</item>
    /// <item>돌진하다 앨리스에게 닿으면 한 돌진에 한 번만 피해를 준다. 닿기 직전에 패링을 먼저 확인한다(WindupChargeMover.Parry.cs).</item>
    /// <item>조정 데이터 에셋은 바꾸지 않는다. 실행 중 복사본의 회전 속도, 멈춤 간격, 공격 시작 거리만 단계에 맞춰 바꾼다.</item>
    /// <item>실행 순서 +5: 인형 판단(+10)보다 먼저 움직인다. 맞거나 공격을 시작하면 돌진은 바로 취소된다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(5)]
    [RequireComponent(typeof(BabyDollController), typeof(CharacterController))]
    public sealed partial class WindupChargeMover : MonoBehaviour
    {
        public const string WindState = "ChargeWind", RushState = "ChargeRush", HopState = "ChargeHop", WobbleState = "ChargeWobble",
            BrakeState = "ChargeBrake", DizzyState = "ChargeDizzy";
        /// <summary>돌려서 보여 줄 태엽 오브젝트 이름. 로컬 +Z가 회전축이다. 없으면 돌리지 않는다.</summary>
        public const string KeyName = "WindupKey";
        /// <summary>돌진이 끝난 뒤 태엽이 처음 각도로 돌아가는 속도(도/초) [초안].</summary>
        const float KeyReturnSpeed = 360f;

        [SerializeField] WindupChargeTuning tuning;
        [Tooltip("지지면 탐색 레이어.")]
        [SerializeField] LayerMask groundMask = 1;

        readonly WindupChargeMotion motion = new();
        BabyDollController controller;
        BabyDollAnimatorDriver driver;
        CharacterController body;
        EnemyGroundMotor ground;
        BabyDollTuning source, live;
        Transform key;
        Quaternion keyRest;
        float keyAngle;
        PlayerHealth target;
        CharacterController targetBody;
        int presetIndex = -1, damageIndex = -1, shownEpoch, attackId;
        bool blocked;

        public WindupChargeMotion Motion => motion;
        public WindupChargeTuning Tuning => tuning;
        public int PresetIndex
        {
            get => Wrap(presetIndex < 0 ? tuning.defaultPreset : presetIndex);
            set { presetIndex = Wrap(value); motion.Cancel("preset changed"); }
        }
        public WindupChargePreset Preset => tuning.presets[PresetIndex];

        /// <summary>지금 고른 부딪힘 피해 후보. 실행 중에 바꿔도 에셋은 바뀌지 않는다.</summary>
        public int DamageIndex
        {
            get => WrapDamage(damageIndex < 0 ? tuning.defaultImpactDamage : damageIndex);
            set => damageIndex = WrapDamage(value);
        }
        public int ImpactDamage => tuning.impactDamages.Length > 0 ? tuning.impactDamages[DamageIndex] : 0;
        /// <summary>부딪혀서 피해를 준 횟수와 패링당한 횟수(개발 표시용).</summary>
        public int ImpactCount { get; private set; }
        public int ParriedCount { get; private set; }

        public void Configure(WindupChargeTuning value) => tuning = value;

        int Wrap(int i) => ((i % tuning.presets.Length) + tuning.presets.Length) % tuning.presets.Length;

        int WrapDamage(int i) { int n = Mathf.Max(1, tuning.impactDamages.Length); return ((i % n) + n) % n; }

        void Awake()
        {
            controller = GetComponent<BabyDollController>();
            driver = GetComponent<BabyDollAnimatorDriver>();
            body = GetComponent<CharacterController>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == KeyName) { key = t; keyRest = t.localRotation; break; }
        }

        void OnDisable()
        {
            motion.Cancel("disabled");
            ParrySignalStop();
            ReleaseVisual();
            if (controller != null && source != null && controller.Tuning == live) controller.SetTuning(source);
            source = null;
        }

        void OnDestroy()
        {
            if (live != null) Destroy(live);
            ParrySignalDispose();
        }

        void Update()
        {
            if (tuning == null || tuning.presets.Length == 0 || controller.Tuning == null) return;
            UseLiveTuning();
            UseTarget();
            float dt = Time.deltaTime;
            var preset = Preset;
            var sense = Sense();
            var before = motion.Phase;
            motion.Tick(dt, tuning, preset, sense, source.attackStartDistance);
            if (motion.Phase != before && motion.Phase == WindupChargePhase.Dash) attackId = AttackIds.Next();

            live.turnSpeed = motion.TurnSpeed(tuning, preset, source.turnSpeed);
            live.attackStartDistance = motion.AllowsAttack ? source.attackStartDistance : 0f;
            // 돌진 단계에서는 원래의 걷기를 멈춘다(표면 간격이 이보다 멀 때만 걷는다). 이동 속도는 머리 위의 앨리스를 피할 때도 쓰므로 그대로 둔다.
            live.minSurfaceGap = motion.Phase == WindupChargePhase.None ? source.minSurfaceGap : float.MaxValue;

            blocked = false;
            if (motion.Speed > 0f && dt > 0f) Move(motion.Speed, dt);
            if (motion.Phase == WindupChargePhase.Dash) TryImpact();
            ParrySignalTick(before);
            ShowPhase(preset);
        }

        /// <summary>조정 데이터가 바뀌면(시작, 비교 도구) 그 값으로 실행 중 복사본을 새로 만든다.</summary>
        void UseLiveTuning()
        {
            if (live != null && controller.Tuning == live) return;
            if (live != null) Destroy(live);
            source = controller.Tuning;
            live = Instantiate(source);
            live.name = source.name + " (Charge)";
            controller.SetTuning(live);
            ground = new EnemyGroundMotor(body, new EnemyGroundSettings
            {
                gravity = source.gravity, maxFallSpeed = source.maxFallSpeed, groundProbeAhead = source.groundProbeAhead,
                maxStepDown = source.maxStepDown, fallRecoverDepth = source.fallRecoverDepth,
            }, groundMask);
        }

        void UseTarget()
        {
            if (controller.Target == target) return;
            target = controller.Target;
            targetBody = target != null ? target.GetComponent<CharacterController>() : null;
            ParryTargetChanged();
        }

        float ContactDistance
        {
            get
            {
                float radius = targetBody != null ? targetBody.radius * Mathf.Abs(targetBody.transform.lossyScale.x) : 0.25f;
                return controller.BodyRadius + radius + tuning.impactGap;
            }
        }

        WindupChargeSense Sense()
        {
            var last = controller.LastSense;
            bool chasing = controller.Brain.State == BabyDollState.Chase && target != null && last.active && last.targetValid && !EnemyActivity.IsSuspended;
            if (!chasing) return default;
            Vector3 to = target.transform.position - transform.position;
            to.y = 0f;
            return new WindupChargeSense
            {
                chasing = true,
                grounded = last.grounded,
                lineOfSight = last.lineOfSight,
                supportAhead = ground.HasSupportAhead(transform.forward),
                blocked = blocked,
                centerDistance = to.magnitude,
                forwardDistance = Vector3.Dot(to, transform.forward),
                ramsTarget = ImpactDamage > 0,
                contactDistance = ContactDistance,
            };
        }

        /// <summary>
        /// 돌진 중 앨리스에게 닿았으면 패링을 먼저 확인하고, 아니면 피해를 준다. 적용되면 돌진이 끝나므로 한 돌진에 한 번만 맞는다.
        /// 회피나 무적으로 무시되면 닿아 있는 동안 다시 시도한다(기존 휘두르기와 같은 규칙).
        /// </summary>
        void TryImpact()
        {
            var s = Sense();
            if (!s.chasing || !s.ramsTarget || !s.lineOfSight || s.forwardDistance <= 0f || s.centerDistance > s.contactDistance) return;
            float height = target.transform.position.y - transform.position.y;
            if (height < source.attackHeightMin || height > source.attackHeightMax) return;
            bool handled = false;
            ParryImpact(ref handled);
            if (handled) return;
            var result = target.TryApplyDamage(new DamageInfo(ImpactDamage, gameObject, transform.position, attackId));
            if (result != DamageResult.Applied && result != DamageResult.Killed) return;
            ImpactCount++;
            motion.Impact();
        }

        // 패링 연결(WindupChargeMover.Parry.cs). 그 파일이 없으면 호출이 사라지고, 돌진은 패링할 수 없는 공격이 된다.
        partial void ParryTargetChanged();
        /// <summary>부딪힌 순간 패링을 확인한다. 패링으로 처리했으면 handled를 true로 바꾼다.</summary>
        partial void ParryImpact(ref bool handled);
        partial void ParrySignalTick(WindupChargePhase before);
        partial void ParrySignalFollow();
        partial void ParrySignalStop();
        partial void ParrySignalDispose();

        void Move(float speed, float dt)
        {
            Vector3 dir = Quaternion.Euler(0f, motion.WobbleAngle, 0f) * transform.forward;
            float step = speed * dt;
            Vector3 before = transform.position;
            body.Move(dir * step + Vector3.down * (2f * dt)); // 땅에 붙어 있게 작은 하강을 더한다
            Vector3 moved = transform.position - before;
            moved.y = 0f;
            blocked = moved.magnitude < step * tuning.blockedRatio;
        }

        // ------------------------------------------------------------------ 표시

        /// <summary>돌진 단계 동안만 원래 자세 표시를 쉬게 하고 돌진 자세를 재생한다.</summary>
        void ShowPhase(in WindupChargePreset preset)
        {
            if (driver == null || driver.Animator == null || motion.Epoch == shownEpoch) return;
            shownEpoch = motion.Epoch;
            switch (motion.Phase)
            {
                case WindupChargePhase.Wind: Play(WindState, tuning.windClipLength / preset.windTime, 0.08f); break;
                case WindupChargePhase.Aim: Play(WindState, tuning.windClipLength / Mathf.Max(preset.burstPause, 0.05f), 0.05f); break;
                case WindupChargePhase.Dash: Play(preset.dashState, 1f, 0.05f); break;
                case WindupChargePhase.Brake: Play(BrakeState, tuning.brakeClipLength / Mathf.Max(motion.BrakeDuration, 0.05f), 0.05f); break;
                case WindupChargePhase.Impact: Play(BrakeState, 1f, 0.05f); break;
                case WindupChargePhase.Dizzy: Play(DizzyState, 1f, 0.12f); break;
                default: ReleaseVisual(); break;
            }
        }

        void Play(string state, float speed, float blend)
        {
            driver.enabled = false;
            driver.Animator.SetFloat(BabyDollAnimatorDriver.SpeedId, speed);
            driver.Animator.CrossFadeInFixedTime(state, blend, 0, 0f);
        }

        /// <summary>원래 자세 표시를 다시 켠다. 표시 쪽이 기억하는 마지막 상태로 돌려놓아 다음 전환이 어긋나지 않게 한다.</summary>
        void ReleaseVisual()
        {
            if (driver == null || driver.enabled) return;
            driver.enabled = true;
            var animator = driver.Animator;
            if (animator == null || !animator.isActiveAndEnabled || string.IsNullOrEmpty(driver.ShownState)) return;
            animator.SetFloat(BabyDollAnimatorDriver.SpeedId, driver.ShownSpeed);
            animator.CrossFadeInFixedTime(driver.ShownState, 0.12f, 0, 0f);
        }

        void LateUpdate()
        {
            ParrySignalFollow();
            if (key == null) return;
            float speed;
            switch (motion.Phase)
            {
                // 감을 때는 뚝뚝 끊기게(클립의 네 번 움찔에 맞춤), 돌진할 때는 반대로 풀린다.
                case WindupChargePhase.Wind: speed = Mathf.Repeat(motion.PhaseTime / Mathf.Max(Preset.windTime, 0.05f) * 4f, 1f) < 0.45f ? 900f : 0f; break;
                case WindupChargePhase.Aim: speed = 700f; break;
                case WindupChargePhase.Dash: speed = -1100f; break;
                case WindupChargePhase.Brake: speed = -350f; break;
                case WindupChargePhase.Impact:
                case WindupChargePhase.Dizzy: speed = -60f; break;
                default: speed = 0f; break;
            }
            // 돌진이 끝나면 처음 각도로 되돌린다. 아무 각도에서나 멈추면 태엽 손잡이가 옆날로 서서 정면에서 얇게 보인다.
            keyAngle = motion.Phase == WindupChargePhase.None
                ? Mathf.MoveTowardsAngle(keyAngle, 0f, KeyReturnSpeed * Time.deltaTime)
                : Mathf.Repeat(keyAngle + speed * Time.deltaTime, 360f);
            key.localRotation = keyRest * Quaternion.Euler(0f, 0f, keyAngle);
        }
    }
}
