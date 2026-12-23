using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 비눗방울 오뚝이 루트(Step 14). 감지·이동·브레스 피해·피해 이벤트를 맡고, 상태 판단은 <see cref="TumblerBrain"/>, 지형 이동은 <see cref="EnemyGroundMotor"/>에 맡긴다.
    /// <list type="bullet">
    /// <item>실행 순서 +10: 플레이어 전투(−80) 뒤에 평가한다. 같은 프레임 앨리스 공격이 브레스를 먼저 취소한다.</item>
    /// <item>브레스 판정은 논리 원점(루트 축 앞 입 거리, 높이 0.85m)의 수평 원뿔이다. 뛰기·기울기·크기 연출은 판정에 영향이 없다.</item>
    /// <item>벽 가림은 Default 레이어 기준이고 다른 적은 가림이 아니다. 브레스는 앨리스에게만 피해를 준다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(EnemyHealth), typeof(CharacterController))]
    public sealed class TumblerController : EncounterEnemy, ITumblerAttack
    {
        [SerializeField] TumblerTuning tuning;
        [SerializeField] TumblerBreathVfx breathVfx;
        [Tooltip("비우면 씬의 PlayerHealth를 찾는다.")]
        [SerializeField] PlayerHealth target;
        [SerializeField] LayerMask occlusionMask = 1;
        [SerializeField] LayerMask groundMask = 1;

        static readonly RaycastHit[] Hits = new RaycastHit[16];

        EnemyHealth health;
        CharacterController body;
        TumblerBrain brain;
        EnemyGroundMotor motor;
        PlayerCombat targetCombat;
        CharacterController targetBody;
        int seenEpoch;
        float hopTime;
        float nextSearchTime;
        EnemyKnockback knockback;

        /// <summary>넉백으로 밀리는 중(진단·테스트).</summary>
        public bool IsKnockedBack => knockback.Active;
        public TumblerTuning Tuning => tuning;
        public TumblerBrain Brain => brain ??= new TumblerBrain(tuning);
        public override EnemyHealth Health => health != null ? health : (health = GetComponent<EnemyHealth>());
        public EnemyGroundMotor Motor => motor ??= new EnemyGroundMotor(GetComponent<CharacterController>(), tuning.Ground, groundMask);
        public TumblerBreathVfx BreathVfx => breathVfx;
        public TumblerSense LastSense { get; private set; }
        public bool LedgeBlocked { get; private set; }
        /// <summary>Windup에 들어온 순간 고정한 수평 공격 방향.</summary>
        public Vector3 AttackDirection { get; private set; } = Vector3.forward;
        /// <summary>마지막 유효 피격이 몸을 미는 수평 방향(월드, 연출용).</summary>
        public Vector3 LastHitPush { get; private set; }
        /// <summary>브레스 논리 원점(월드).</summary>
        public Vector3 BreathOrigin => AxisPoint + AttackDirection * tuning.mouthForward;

        Vector3 AxisPoint => transform.position + Vector3.up * tuning.breathOriginHeight;
        Vector3 TargetCenter => targetBody != null ? targetBody.transform.TransformPoint(targetBody.center) : target.transform.position + Vector3.up * 0.85f;
        float TargetRadius => targetBody != null ? targetBody.radius * Mathf.Abs(targetBody.transform.lossyScale.x) : 0.25f;
        bool TargetAlive => target != null && target.isActiveAndEnabled && target.IsAlive && (targetCombat == null || !targetCombat.IsDead);

        public void Configure(TumblerTuning value, TumblerBreathVfx vfx)
        {
            tuning = value;
            breathVfx = vfx;
        }

        public override void SetTarget(PlayerHealth player)
        {
            target = player;
            targetCombat = player != null ? player.GetComponent<PlayerCombat>() : null;
            targetBody = player != null ? player.GetComponent<CharacterController>() : null;
        }

        void Awake()
        {
            body = GetComponent<CharacterController>();
            if (tuning != null) Health.Configure(tuning.maxHealth);
            if (target != null) SetTarget(target);
        }

        void OnEnable() => Health.Damaged += OnDamaged;

        void OnDisable()
        {
            if (health != null) health.Damaged -= OnDamaged;
            knockback.Stop();
            Brain.Cancel("disabled"); // 다시 켜져도 이전 공격을 이어 가지 않는다
            if (breathVfx != null) breathVfx.StopAndClear();
        }

        void OnDamaged(DamageInfo info, DamageResult result)
        {
            if (Brain.IsDead || (result != DamageResult.Applied && result != DamageResult.Killed)) return;
            Vector3 push = transform.position - (info.source != null ? info.source.transform.position : info.origin);
            push.y = 0f;
            LastHitPush = push.sqrMagnitude > 1e-6f ? push.normalized : -transform.forward;
            Brain.OnDamaged(result);
            SyncState(); // 방출을 이 프레임에 바로 끊는다
            if (Brain.IsDead) Die();
            else if (Brain.State == TumblerState.Hit) knockback.Begin(info, result, transform, tuning.knockbackScale, tuning.hitStun);
        }

        void Die()
        {
            knockback.Stop();
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false; // CharacterController 포함
            var fade = GetComponent<EnemyDeathFade>();
            if (fade != null) fade.Begin(tuning.deathDuration, tuning.fadeDuration);
            RaiseDefeated();
        }

        void Update()
        {
            if (tuning == null || Brain.IsDead) return;
            if (target == null && Time.unscaledTime >= nextSearchTime)
            {
                nextSearchTime = Time.unscaledTime + 0.5f;
                var p = FindAnyObjectByType<PlayerHealth>();
                if (p != null) SetTarget(p);
            }
            float dt = Time.deltaTime;
            LastSense = Sense();
            Brain.Tick(dt, LastSense, this);
            SyncState();
            if (!Brain.IsDead) Move(dt);
        }

        /// <summary>상태가 바뀐 순간 한 번: 예고 진입이면 공격 방향 고정, 브레스 진입이면 방출 시작, 그 밖에는 방출 중지.</summary>
        void SyncState()
        {
            if (seenEpoch == Brain.Epoch) return;
            seenEpoch = Brain.Epoch;
            hopTime = 0f;
            if (Brain.State == TumblerState.Windup)
            {
                Vector3 f = transform.forward;
                f.y = 0f;
                AttackDirection = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
            }
            if (breathVfx == null) return;
            if (Brain.State == TumblerState.Blow) breathVfx.Begin(AttackDirection, tuning);
            else breathVfx.End();
        }

        TumblerSense Sense()
        {
            var s = new TumblerSense { grounded = Motor.Grounded, centerDistance = float.PositiveInfinity };
            if (!TargetAlive) return s;
            s.active = CombatScenePolicy.CombatAllowedNow && !EnemyActivity.IsSuspended;
            Vector3 to = target.transform.position - transform.position;
            s.centerDistance = CombatMath.HorizontalDistance(transform.position, target.transform.position);
            s.height = to.y;
            to.y = 0f;
            s.angle = to.sqrMagnitude > 1e-6f ? Vector3.Angle(transform.forward, to) : 0f;
            s.lineOfSight = !Blocked(AxisPoint, TargetCenter);
            return s;
        }

        /// <summary>두 점 사이에 지형(Default)이 있는지. 자신·대상·다른 피해 대상(다른 적)은 가림이 아니다.</summary>
        bool Blocked(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 1e-3f) return false;
            int n = Physics.RaycastNonAlloc(from, d / dist, Hits, dist, occlusionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || c.transform.IsChildOf(target.transform)) continue;
                if (DamageTargets.Find(c) == null) return true;
            }
            return false;
        }

        public DamageResult TryBreathHit(float length, int attackId)
        {
            if (!TargetAlive) return DamageResult.IgnoredDead;
            Vector3 origin = BreathOrigin, point = TargetCenter;
            if (!CombatMath.InCone3D(origin, AttackDirection, point, length, tuning.breathHalfAngle)) return DamageResult.Invalid;
            // 입은 충돌체보다 앞에 있어 얇은 벽 속에 들어갈 수 있다. 몸 축 → 입 구간도 확인한다.
            if (Blocked(AxisPoint, origin) || Blocked(origin, point)) return DamageResult.Invalid;
            return target.TryApplyDamage(new DamageInfo(tuning.damage, gameObject, transform.position, attackId));
        }

        void Move(float dt)
        {
            LedgeBlocked = false;
            Vector3 step = Vector3.zero;
            if (Brain.State != TumblerState.Hit) knockback.Stop();
            Vector3 push = knockback.Step(dt);
            if (target != null && Motor.IsStoodOnBy(target.transform.position, TargetRadius, out Vector3 away))
            {
                // 앨리스가 머리 위에 서 있으면 몸을 빼 내려오게 한다(활동 조건과 무관한 충돌 정리).
                if (!Motor.Grounded || Motor.HasSupportAhead(away)) step = away * (tuning.shedSpeed * dt);
                else LedgeBlocked = true;
                hopTime = Brain.StateTime; // 비켜난 시간의 뛰기 거리를 나중에 몰아서 쓰지 않는다
            }
            else if (push != Vector3.zero)
            {
                LedgeBlocked = Motor.Grounded && !Motor.HasSupportAhead(knockback.Direction);
                if (LedgeBlocked) knockback.Stop();
                else step = push;
            }
            else if (Brain.TurnsToTarget && target != null)
            {
                Vector3 to = target.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-6f)
                {
                    to.Normalize();
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), tuning.turnSpeed * dt);
                    if (Brain.State == TumblerState.Hop)
                    {
                        step = to * HopStep();
                        LedgeBlocked = Motor.Grounded && !Motor.HasSupportAhead(to);
                        if (LedgeBlocked) step = Vector3.zero;
                    }
                }
            }
            Motor.Move(step, dt);
        }

        /// <summary>이번 프레임의 수평 이동량: 공중 구간에서만 나아가고 대상과 겹치지 않게 줄인다.</summary>
        float HopStep()
        {
            float now = Brain.StateTime;
            float travel = tuning.HopTravel(now) - tuning.HopTravel(hopTime);
            hopTime = now;
            float gap = CombatMath.SurfaceDistance(transform.position, Motor.Radius, target.transform.position, TargetRadius) - tuning.minSurfaceGap;
            return Mathf.Clamp(travel, 0f, Mathf.Max(0f, gap));
        }

        void OnDrawGizmosSelected()
        {
            if (tuning == null) return;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, tuning.detectRange);
        }
    }
}
