using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    public enum BabyDollState { Idle, Chase, Windup, Swing, Recover, Hit, Dead }

    /// <summary>한 프레임의 감지 결과(<see cref="BabyDollController"/>가 물리·거리 계산으로 채운다).</summary>
    public struct BabyDollSense
    {
        /// <summary>D6 활동 조건: 전투 허용 + 유효한 살아 있는 대상 + 적 활동 중지 없음.</summary>
        public bool active;
        public bool targetValid;
        /// <summary>수평 중심 거리 m(D1).</summary>
        public float centerDistance;
        /// <summary>앨리스 발 − 아기 발 높이 m.</summary>
        public float height;
        public bool lineOfSight;
        public bool grounded;
        /// <summary>타격과 같은 기준(표면 거리·각도·높이, 가림 제외)으로 지금 도달 범위 안인지. 휘두르기 끝 이탈 판정에 쓴다.</summary>
        public bool inReach;
    }

    /// <summary>휘두르기 타격 실행(실제 피해 계약 호출). 테스트는 가짜 구현을 쓴다.</summary>
    public interface IBabyDollAttack
    {
        /// <summary>지금 swingIndex 회차로 대상에게 피해를 시도한다. 범위·가림 밖이면 <see cref="DamageResult.Invalid"/>(같은 창에서 다시 시도).</summary>
        DamageResult TrySwingHit(int swingIndex, int attackId);
    }

    /// <summary>
    /// 아기 인형 상태 기계(Step 10, 순수 C#). 타이머가 예고·휘두르기·멈칫·경직·사망을 소유한다(DD-093: Animator·이벤트가 피해를 실행하지 않음).
    /// <list type="bullet">
    /// <item>큰 dt에서도 타격 창과 휘두르기 경계를 시간 순서대로 소비한다. 한 회차는 최대 1회 적용되고, 취소된 회차는 소급 실행하지 않는다.</item>
    /// <item>피격(Applied)은 어느 살아 있는 상태든 즉시 Hit(진행 중 공격 취소, 재피격 시 타이머 초기화). 처치(Killed)는 Dead가 우선한다.</item>
    /// <item>활동 조건이 꺼지면(D6) 진행 중인 공격을 취소하고 Idle로 멈춘다.</item>
    /// </list>
    /// </summary>
    public sealed class BabyDollBrain
    {
        BabyDollTuning tuning;
        bool swingResolved;
        float guardBreak; // 패링으로 끊긴 경직 길이 s. 0이면 평소 경직(tuning.hitStun)

        public BabyDollBrain(BabyDollTuning tuning) => this.tuning = tuning;

        public BabyDollTuning Tuning { get => tuning; set => tuning = value; }
        public BabyDollState State { get; private set; } = BabyDollState.Idle;
        /// <summary>현재 상태에 들어온 뒤 논리 시간 s(Swing에서는 현재 회차 시작부터).</summary>
        public float StateTime { get; private set; }
        /// <summary>현재 휘두르기 회차(0부터). Swing이 아니면 마지막 값.</summary>
        public int SwingIndex { get; private set; }
        public int CurrentAttackId { get; private set; }
        /// <summary>상태에 새로 들어올 때마다 증가(같은 상태 재진입 포함, Swing 회차 변경은 제외). 애니메이션 재생 기준.</summary>
        public int Epoch { get; private set; }
        public BabyDollState PreviousState { get; private set; }
        public string LastReason { get; private set; } = "-";
        public int SwingsStarted { get; private set; }
        public int HitsLanded { get; private set; }
        public DamageResult LastHitResult { get; private set; } = DamageResult.Invalid;
        public int StaggerCount { get; private set; }

        public bool IsDead => State == BabyDollState.Dead;
        /// <summary>패링으로 무방비인 중인지.</summary>
        public bool IsGuardBroken => State == BabyDollState.Hit && guardBreak > 0f;
        /// <summary>지금 Hit 상태의 길이 s.</summary>
        public float HitDuration => guardBreak > 0f ? guardBreak : tuning.hitStun;
        public bool IsAttacking => State == BabyDollState.Windup || State == BabyDollState.Swing;
        /// <summary>대상 쪽으로 돌아야 하는 상태(추적·예고). 휘두르기부터는 방향 고정(D3).</summary>
        public bool TurnsToTarget => State == BabyDollState.Chase || State == BabyDollState.Windup;
        public bool Moves => State == BabyDollState.Chase;
        /// <summary>지금 타격 창 안인지(진단용).</summary>
        public bool InHitWindow
        {
            get
            {
                if (State != BabyDollState.Swing) return false;
                var w = tuning.HitWindow(SwingIndex);
                return CombatMath.InWindow(StateTime, w.x, w.y);
            }
        }

        public void Tick(float dt, in BabyDollSense s, IBabyDollAttack attack)
        {
            if (tuning == null) return;
            if (!(dt > 0f) || float.IsInfinity(dt)) dt = 0f; // 음수·NaN·무한대는 시간을 진행하지 않는다
            if (State == BabyDollState.Dead) { StateTime += dt; return; }
            if (!s.active)
            {
                if (State != BabyDollState.Idle) Enter(BabyDollState.Idle, "inactive");
                StateTime += dt;
                return;
            }

            switch (State)
            {
                case BabyDollState.Idle:
                    StateTime += dt;
                    if (s.targetValid && s.centerDistance <= tuning.detectRange && Mathf.Abs(s.height) <= tuning.detectHeight)
                        Enter(BabyDollState.Chase, "detected");
                    break;
                case BabyDollState.Chase:
                    StateTime += dt;
                    if (!s.targetValid || s.centerDistance > tuning.loseRange || Mathf.Abs(s.height) > tuning.loseHeight)
                        Enter(BabyDollState.Idle, "lost");
                    else if (CanStartAttack(s))
                        Enter(BabyDollState.Windup, "in attack range");
                    break;
                case BabyDollState.Windup:
                    StateTime += dt;
                    if (StateTime >= tuning.windup)
                    {
                        float overflow = StateTime - tuning.windup;
                        StartSwing(0);
                        ProcessSwing(overflow, s, attack);
                    }
                    break;
                case BabyDollState.Swing:
                    ProcessSwing(dt, s, attack);
                    break;
                case BabyDollState.Recover:
                    StateTime += dt;
                    if (StateTime >= tuning.recover) Reevaluate(s, "recover end");
                    break;
                case BabyDollState.Hit:
                    StateTime += dt;
                    if (StateTime >= HitDuration) Reevaluate(s, "stun end");
                    break;
            }
        }

        public bool CanStartAttack(in BabyDollSense s) =>
            s.targetValid && s.grounded && s.lineOfSight
            && s.centerDistance <= tuning.attackStartDistance
            && s.height >= tuning.attackHeightMin - 1e-4f && s.height <= tuning.attackHeightMax + 1e-4f;

        /// <summary>
        /// 휘두르기 진행: 현재 회차의 남은 시간 안에서 타격 창을 먼저 처리하고, 회차 끝 경계에서 이탈·마지막 회차를 판정한다.
        /// 남은 dt는 다음 회차나 멈칫으로 넘긴다(큰 dt에서도 순서대로 소비, 건너뛴 창도 한 번은 판정).
        /// </summary>
        void ProcessSwing(float dt, in BabyDollSense s, IBabyDollAttack attack)
        {
            for (int guard = 0; guard < 8 && State == BabyDollState.Swing; guard++)
            {
                float prev = StateTime;
                float step = Mathf.Min(prev + dt, tuning.swingDuration);
                var w = tuning.HitWindow(SwingIndex);
                int epoch = Epoch;
                if (!swingResolved && CombatMath.WindowCrossed(prev, step, w.x, w.y) && attack != null)
                {
                    var r = attack.TrySwingHit(SwingIndex, CurrentAttackId);
                    LastHitResult = r;
                    // 무적·꺼짐·범위 밖(Invalid)은 같은 창의 다음 프레임에 다시 시도한다. 나머지는 이 회차에서 끝.
                    if (r != DamageResult.IgnoredInvulnerable && r != DamageResult.IgnoredDisabled && r != DamageResult.Invalid) swingResolved = true;
                    if (r == DamageResult.Applied || r == DamageResult.Killed) HitsLanded++;
                    if (Epoch != epoch || State != BabyDollState.Swing) return; // 타격 처리 중 상태가 바뀌었다(재진입 방지)
                }
                dt -= step - prev;
                StateTime = step;
                if (StateTime < tuning.swingDuration - 1e-6f) return;
                if (SwingIndex + 1 >= tuning.swingCount) { Enter(BabyDollState.Recover, "swings done"); StateTime = Mathf.Max(0f, dt); return; }
                if (!(s.inReach && s.targetValid)) { Enter(BabyDollState.Recover, "target left"); StateTime = Mathf.Max(0f, dt); return; }
                NextSwing();
                if (dt <= 0f) return;
            }
        }

        void StartSwing(int index)
        {
            Enter(BabyDollState.Swing, "windup end");
            SwingIndex = index;
            BeginSwingRound();
        }

        void NextSwing()
        {
            SwingIndex++;
            StateTime = 0f;
            BeginSwingRound();
        }

        void BeginSwingRound()
        {
            CurrentAttackId = AttackIds.Next();
            swingResolved = false;
            SwingsStarted++;
        }

        void Reevaluate(in BabyDollSense s, string reason)
        {
            bool keepChasing = s.targetValid && s.centerDistance <= tuning.loseRange && Mathf.Abs(s.height) <= tuning.loseHeight;
            Enter(keepChasing ? BabyDollState.Chase : BabyDollState.Idle, reason);
        }

        /// <summary>EnemyHealth 결과 통지. Applied → 경직(D2), Killed → 사망. 그 밖의 결과는 무시한다.</summary>
        public void OnDamaged(DamageResult result)
        {
            if (State == BabyDollState.Dead) return;
            if (result == DamageResult.Killed) { Enter(BabyDollState.Dead, "killed"); return; }
            if (result != DamageResult.Applied) return;
            if (tuning != null && tuning.swingSuperArmor && State == BabyDollState.Swing) return;
            StaggerCount++;
            // 무방비 중에 맞아도 남은 무방비 시간은 그대로다(평소 경직보다 짧아지지는 않음).
            float rest = IsGuardBroken ? Mathf.Max(guardBreak - StateTime, tuning.hitStun) : 0f;
            Enter(BabyDollState.Hit, "hit");
            guardBreak = rest;
        }

        /// <summary>패링당함: 진행 중인 공격과 남은 회차를 끊고 duration초 동안 무방비로 만든다. 피해는 없다.</summary>
        public void BreakGuard(float duration)
        {
            if (State == BabyDollState.Dead) return;
            Enter(BabyDollState.Hit, "parried");
            guardBreak = Mathf.Max(0f, duration);
        }

        /// <summary>처음 상태(개발 재생성·테스트). 공격 회차 기록도 지운다.</summary>
        public void Reset()
        {
            State = BabyDollState.Idle;
            PreviousState = BabyDollState.Idle;
            StateTime = 0f;
            SwingIndex = 0;
            CurrentAttackId = 0;
            swingResolved = false;
            guardBreak = 0f;
            LastReason = "reset";
            Epoch++;
        }

        void Enter(BabyDollState next, string reason)
        {
            PreviousState = State;
            State = next;
            StateTime = 0f;
            guardBreak = 0f;
            LastReason = reason;
            if (next != BabyDollState.Swing) { CurrentAttackId = 0; swingResolved = true; }
            Epoch++;
        }
    }
}
