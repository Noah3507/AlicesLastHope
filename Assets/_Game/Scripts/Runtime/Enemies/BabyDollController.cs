using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 아기 인형 루트(Step 10). 감지·이동(CharacterController 직선 추적, D7)·타격 실행·피해 이벤트 연결을 맡고, 상태 판단은 <see cref="BabyDollBrain"/>에 맡긴다.
    /// <list type="bullet">
    /// <item>피해 계약 소유자는 같은 오브젝트의 <see cref="EnemyHealth"/>(HP 40). 피격 무적 없음(1208 공통 정책). 맞으면 경직 동안 짧게 밀린다(<see cref="EnemyKnockback"/>).</item>
    /// <item>실행 순서 +10: 플레이어 입력(−100)·전투(−80)·이동(−50) 다음에 평가한다. 같은 프레임 앨리스 공격으로 쓰러지면 이 프레임에 공격하지 않는다.</item>
    /// <item>활동 조건(D6): 씬 전투 허용(<see cref="CombatScenePolicy"/>) + 살아 있는 대상 + <see cref="EnemyActivity"/> 중지 없음. 인벤토리·입력 차단·플레이어 경직은 조건이 아니다.</item>
    /// <item>지지면(D10): 이동 방향 앞에 걸을 수 있는 지면이 없으면 그 방향으로 가지 않는다. 비정상 낙하는 마지막 지면 위치로 되돌리고 경고만 남긴다(처치·보상 없음).</item>
    /// <item>사망: 즉시 AI·이동·충돌·타격 대상에서 빠지고, 시각 모델만 Death 자세와 투명화(<see cref="EnemyDeathFade"/>) 뒤 제거된다.</item>
    /// </list>
    /// 경로 탐색 교체점: <see cref="ChaseDirection"/>(지금은 대상까지 직선). 마력숲 통합에서 NavMesh가 필요하면 이 함수만 바꾼다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(EnemyHealth), typeof(CharacterController))]
    public sealed class BabyDollController : EncounterEnemy, IBabyDollAttack
    {
        [SerializeField] BabyDollTuning tuning;
        [Tooltip("비우면 씬의 PlayerHealth를 찾는다.")]
        [SerializeField] PlayerHealth target;
        [Tooltip("벽 가림 레이어(플레이어 공격의 가림 정책과 같은 Default).")]
        [SerializeField] LayerMask occlusionMask = 1;
        [Tooltip("지지면 탐색 레이어.")]
        [SerializeField] LayerMask groundMask = 1;

        static readonly RaycastHit[] Hits = new RaycastHit[16];

        EnemyHealth health;
        CharacterController body;
        BabyDollBrain brain;
        PlayerCombat targetCombat;
        PlayerParry targetParry;
        CharacterController targetBody;
        float verticalSpeed;
        Vector3 lastSafePosition;
        bool hasSafePosition;
        bool subscribed;
        float nextSearchTime;
        EnemyKnockback knockback;

        /// <summary>넉백으로 밀리는 중(진단·테스트).</summary>
        public bool IsKnockedBack => knockback.Active;
        public BabyDollTuning Tuning => tuning;
        public BabyDollBrain Brain => brain ??= new BabyDollBrain(tuning);
        public override EnemyHealth Health => health != null ? health : (health = GetComponent<EnemyHealth>());
        public PlayerHealth Target => target;
        /// <summary>이번 프레임 머리 위의 앨리스를 내려보내려고 몸을 뺐는지.</summary>
        public bool ShedsTarget { get; private set; }
        public BabyDollSense LastSense { get; private set; }
        public float SurfaceDistance { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float HorizontalSpeed { get; private set; }
        public bool LedgeBlocked { get; private set; }
        public int FallRecoveries { get; private set; }
        public float BodyRadius => body != null ? body.radius * Mathf.Abs(transform.lossyScale.x) : 0.2f;

        public void Configure(BabyDollTuning value, PlayerHealth player = null)
        {
            tuning = value;
            if (brain != null) brain.Tuning = value;
            if (player != null) SetTarget(player);
            if (tuning != null && Health != null) Health.Configure(tuning.maxHealth);
        }

        /// <summary>조정 데이터만 바꾼다(개발 비교용). HP와 상태는 그대로다.</summary>
        public void SetTuning(BabyDollTuning value)
        {
            tuning = value;
            Brain.Tuning = value;
        }

        public override void SetTarget(PlayerHealth player)
        {
            target = player;
            targetCombat = player != null ? player.GetComponent<PlayerCombat>() : null;
            targetParry = player != null ? player.GetComponent<PlayerParry>() : null;
            targetBody = player != null ? player.GetComponent<CharacterController>() : null;
        }

        void Awake()
        {
            health = GetComponent<EnemyHealth>();
            body = GetComponent<CharacterController>();
            brain ??= new BabyDollBrain(tuning);
            if (tuning != null) health.Configure(tuning.maxHealth);
            if (target != null) SetTarget(target);
        }

        void OnEnable()
        {
            if (subscribed || health == null) return;
            health.Damaged += OnDamaged;
            subscribed = true;
        }

        void OnDisable()
        {
            knockback.Stop();
            if (!subscribed || health == null) return;
            health.Damaged -= OnDamaged;
            subscribed = false;
        }

        void OnDamaged(DamageInfo info, DamageResult result)
        {
            var b = Brain;
            bool wasDead = b.IsDead;
            b.OnDamaged(result);
            if (!wasDead && b.IsDead) Die();
            else if (b.State == BabyDollState.Hit) knockback.Begin(info, result, transform, tuning.knockbackScale, tuning.hitStun);
        }

        void Die()
        {
            knockback.Stop();
            // 충돌·타격 대상에서 즉시 빠진다. 시각 모델만 남아 쓰러짐·투명화를 보인다.
            if (body != null) body.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Velocity = Vector3.zero;
            HorizontalSpeed = 0f;
            var fade = GetComponent<EnemyDeathFade>();
            if (fade != null) fade.Begin(tuning != null ? tuning.deathDuration : 1f, tuning != null ? tuning.fadeDuration : 0.8f);
            RaiseDefeated();
        }

        void Update()
        {
            if (tuning == null || Brain.IsDead) return;
            float dt = Time.deltaTime;
            if (target == null && Time.unscaledTime >= nextSearchTime)
            {
                nextSearchTime = Time.unscaledTime + 0.5f; // 앨리스가 늦게 생기거나 다시 생겨도 찾도록 0.5초마다 재시도
                var p = FindAnyObjectByType<PlayerHealth>();
                if (p != null) SetTarget(p);
            }
            var s = Sense();
            LastSense = s;
            brain.Tick(dt, s, this);
            if (brain.IsDead) return;
            Move(dt, s);
        }

        // ------------------------------------------------------------------ 감지

        bool TargetAlive => target != null && target.isActiveAndEnabled && target.IsAlive && (targetCombat == null || !targetCombat.IsDead);

        float TargetRadius => targetBody != null ? targetBody.radius * Mathf.Abs(targetBody.transform.lossyScale.x) : 0.25f;

        BabyDollSense Sense()
        {
            var s = new BabyDollSense { grounded = body != null && body.isGrounded };
            bool alive = TargetAlive;
            s.active = alive && CombatScenePolicy.CombatAllowedNow && !EnemyActivity.IsSuspended;
            s.targetValid = alive;
            if (!alive) { SurfaceDistance = float.PositiveInfinity; s.centerDistance = float.PositiveInfinity; return s; }
            Vector3 feet = transform.position;
            Vector3 targetFeet = target.transform.position;
            s.centerDistance = CombatMath.HorizontalDistance(feet, targetFeet);
            s.height = targetFeet.y - feet.y;
            SurfaceDistance = CombatMath.SurfaceDistance(feet, BodyRadius, targetFeet, TargetRadius);
            s.inReach = InReach(tuning.exitMargin);
            s.lineOfSight = !Occluded();
            return s;
        }

        bool InReach(float margin) =>
            target != null && CombatMath.InMeleeReach(transform.position, transform.forward, BodyRadius, target.transform.position, TargetRadius,
                tuning.attackRange + margin, tuning.attackHalfAngle, tuning.attackHeightMin, tuning.attackHeightMax);

        /// <summary>아기 가슴 → 앨리스 몸 중심 사이에 지형(Default)이 있는지. 자신·대상·다른 피해 대상(다른 적)은 가림이 아니다.</summary>
        bool Occluded()
        {
            Vector3 from = transform.position + Vector3.up * tuning.occlusionOriginHeight;
            Vector3 to = target.transform.position + Vector3.up * tuning.targetAimHeight;
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 1e-3f) return false;
            int n = Physics.RaycastNonAlloc(from, d / dist, Hits, dist, occlusionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || c.transform.IsChildOf(target.transform)) continue;
                if (DamageTargets.Find(c) != null) continue;
                return true;
            }
            return false;
        }

        public DamageResult TrySwingHit(int swingIndex, int attackId)
        {
            if (!TargetAlive) return DamageResult.IgnoredDead;
            if (!InReach(0f) || Occluded()) return DamageResult.Invalid;
            // 패링은 피해를 주기 직전에 확인한다. PlayerParry가 없거나 꺼진 앨리스에게는 아무 영향이 없다.
            var tier = targetParry != null ? targetParry.Judge(gameObject) : ParryTier.None;
            if (tier == ParryTier.Perfect)
            {
                brain.BreakGuard(targetParry.GuardBreakDuration);
                return DamageResult.IgnoredInvulnerable;
            }
            if (tier == ParryTier.Normal)
                return target.TryApplyDamage(new DamageInfo(targetParry.Reduce(tuning.damage), gameObject, transform.position, attackId, 0f, guarded: true));
            return target.TryApplyDamage(new DamageInfo(tuning.damage, gameObject, transform.position, attackId));
        }

        // ------------------------------------------------------------------ 이동

        /// <summary>추적 방향(수평 단위 벡터). 지금은 대상까지 직선(D7). 경로 탐색이 필요하면 여기만 바꾼다.</summary>
        Vector3 ChaseDirection()
        {
            Vector3 d = target.transform.position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero;
        }

        void Move(float dt, in BabyDollSense s)
        {
            if (body == null || !body.enabled || dt <= 0f) return;
            Vector3 horizontal = Vector3.zero;
            LedgeBlocked = false;
            ShedsTarget = false;
            if (brain.State != BabyDollState.Hit) knockback.Stop(); // 활동 중지·상태 전환 뒤에는 남은 밀림을 버린다
            Vector3 push = knockback.Step(dt);
            if (TargetStandsOnTop(out Vector3 away))
            {
                // 앨리스가 머리 위에 서 있으면 몸을 빼 내려오게 한다(PlayerController 지면 판정은 바꾸지 않는다, Q-119). 활동 조건과 무관한 충돌 정리.
                ShedsTarget = true;
                if (!s.grounded || HasSupportAhead(away)) horizontal = away * tuning.moveSpeed;
                else LedgeBlocked = true;
            }
            else if (push != Vector3.zero)
            {
                if (s.grounded && !HasSupportAhead(knockback.Direction)) { LedgeBlocked = true; knockback.Stop(); }
                else horizontal = push / dt;
            }
            else if (brain.TurnsToTarget && s.targetValid)
            {
                Vector3 to = ChaseDirection();
                if (to.sqrMagnitude > 0f)
                {
                    var want = Quaternion.LookRotation(to, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, want, tuning.turnSpeed * dt);
                }
                if (brain.Moves && SurfaceDistance > tuning.minSurfaceGap && to.sqrMagnitude > 0f)
                {
                    float step = Mathf.Min(tuning.moveSpeed * dt, SurfaceDistance - tuning.minSurfaceGap);
                    if (s.grounded && !HasSupportAhead(to)) LedgeBlocked = true;
                    else horizontal = to * (step / dt);
                }
            }

            if (s.grounded && verticalSpeed < 0f) verticalSpeed = -2f; // 지면에 붙어 있게 작은 하강 속도
            else verticalSpeed = Mathf.Max(verticalSpeed - tuning.gravity * dt, -tuning.maxFallSpeed);
            Vector3 before = transform.position;
            body.Move((horizontal + Vector3.up * verticalSpeed) * dt);
            Vector3 moved = transform.position - before;
            Velocity = moved / dt;
            HorizontalSpeed = new Vector2(moved.x, moved.z).magnitude / dt;

            if (body.isGrounded) { lastSafePosition = transform.position; hasSafePosition = true; }
            else if (hasSafePosition && lastSafePosition.y - transform.position.y > tuning.fallRecoverDepth) RecoverFromFall();
        }

        /// <summary>대상(앨리스)의 발이 이 몸의 윗부분에 있고 수평으로 겹치는지. 맞으면 빠져나갈 수평 방향(정중앙이면 몸 뒤쪽)을 준다.</summary>
        bool TargetStandsOnTop(out Vector3 away)
        {
            away = Vector3.zero;
            if (target == null || body == null || brain.IsDead) return false;
            Vector3 feet = transform.position;
            Vector3 targetFeet = target.transform.position;
            float top = body.height * Mathf.Abs(transform.lossyScale.y);
            if (targetFeet.y - feet.y < top - TopContactTolerance) return false;
            Vector3 d = feet - targetFeet;
            d.y = 0f;
            if (d.magnitude >= BodyRadius + TargetRadius) return false;
            away = d.sqrMagnitude > 1e-6f ? d.normalized : -transform.forward;
            away.y = 0f;
            away.Normalize();
            return true;
        }

        /// <summary>머리 위 판정 높이 여유(m). 앨리스 캡슐 밑 반구가 아기 윗 반구 옆면에 걸려 서는 높이까지 포함한다(실측 0.3 m 어긋남에서 발 높이 0.94 / 몸 높이 1.05).</summary>
        const float TopContactTolerance = 0.25f;

        /// <summary>이동 방향 앞(몸 반지름 + 탐색 거리)에 maxStepDown 안쪽의 걸을 수 있는 지면이 있는지. 자신·다른 캐릭터(앨리스·다른 적)는 지면으로 보지 않는다.</summary>
        bool HasSupportAhead(Vector3 dir)
        {
            float radius = BodyRadius;
            // 시작 높이는 경사 한계로 오를 수 있는 높이 위: 계단 덩어리·급경사 안에서 시작해 면을 놓치지 않게 한다.
            float ahead = radius + tuning.groundProbeAhead;
            float rise = body.stepOffset + ahead * Mathf.Tan(Mathf.Clamp(body.slopeLimit, 0f, 80f) * Mathf.Deg2Rad);
            Vector3 feet = transform.position;
            Vector3 probe = feet + dir * ahead + Vector3.up * (rise + 0.05f);
            float reach = rise + 0.05f + tuning.maxStepDown;
            int n = Physics.RaycastNonAlloc(probe, Vector3.down, Hits, reach, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (c is CharacterController || DamageTargets.Find(c) != null) continue;
                if (Vector3.Angle(Hits[i].normal, Vector3.up) > body.slopeLimit + 1f) continue;
                float dy = Hits[i].point.y - feet.y;
                if (dy > rise || dy < -tuning.maxStepDown) continue;
                return true;
            }
            return false;
        }

        void RecoverFromFall()
        {
            FallRecoveries++;
            Debug.LogWarning($"[BabyDoll] '{name}' fell more than {tuning.fallRecoverDepth} m; returned to its last ground position (no defeat, no reward).", this);
            knockback.Stop();
            body.enabled = false;
            transform.position = lastSafePosition;
            body.enabled = true;
            verticalSpeed = 0f;
        }

        void OnDrawGizmosSelected()
        {
            if (tuning == null) return;
            Vector3 p = transform.position + Vector3.up * 0.05f;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(p, tuning.detectRange);
            Gizmos.color = Color.red;
            float r = tuning.attackRange + BodyRadius;
            Vector3 l = Quaternion.Euler(0f, -tuning.attackHalfAngle, 0f) * transform.forward * r;
            Vector3 rr = Quaternion.Euler(0f, tuning.attackHalfAngle, 0f) * transform.forward * r;
            Gizmos.DrawLine(p, p + l);
            Gizmos.DrawLine(p, p + rr);
            Gizmos.DrawLine(p + l, p + transform.forward * r);
            Gizmos.DrawLine(p + rr, p + transform.forward * r);
        }
    }
}
