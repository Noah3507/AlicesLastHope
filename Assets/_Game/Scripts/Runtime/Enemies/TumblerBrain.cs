using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    public enum TumblerState { Idle, Hop, Turn, Windup, Blow, Rest, Hit, Dead }

    /// <summary>한 프레임의 감지 결과(<see cref="TumblerController"/>가 채운다).</summary>
    public struct TumblerSense
    {
        /// <summary>활동 조건: 전투 허용 + 살아 있는 대상 + 적 활동 중지 없음.</summary>
        public bool active;
        /// <summary>수평 중심 거리 m.</summary>
        public float centerDistance;
        /// <summary>앨리스 발 − 오뚝이 발 높이 m.</summary>
        public float height;
        /// <summary>몸 정면과 대상 방향의 수평 각도(절댓값) °.</summary>
        public float angle;
        public bool lineOfSight;
        public bool grounded;
    }

    /// <summary>브레스 피해 실행. 테스트는 가짜 구현을 쓴다.</summary>
    public interface ITumblerAttack
    {
        /// <summary>현재 도달 길이로 피해를 한 번 시도한다. 원뿔 밖·가림이면 <see cref="DamageResult.Invalid"/>(다음 프레임에 다시 시도).</summary>
        DamageResult TryBreathHit(float length, int attackId);
    }

    /// <summary>
    /// 비눗방울 오뚝이 상태 기계(Step 14, 순수 C#). 이 타이머가 예고·브레스·숨 고르기·경직을 소유하고, 연출은 읽기만 한다(DD-093).
    /// <list type="bullet">
    /// <item>Windup에 들어온 순간의 방향으로만 공격한다(방향 고정은 컨트롤러가 <see cref="Epoch"/>로 안다).</item>
    /// <item>브레스 한 번은 최대 1회 적용된다. 무적·범위 밖·가림은 같은 브레스 안에서 다시 시도한다.</item>
    /// <item>큰 dt: 예고의 남은 시간을 브레스로 넘기고, 브레스 끝을 지나면 끝 시각의 길이로 한 번 판정한다. 한 프레임 판정은 1회다.</item>
    /// <item>유효 피격은 살아 있는 어느 상태든 즉시 Hit(공격 취소, 재피격 시 처음부터). 활동 조건이 꺼지면 공격을 취소하고 Idle.</item>
    /// </list>
    /// </summary>
    public sealed class TumblerBrain
    {
        bool breathResolved = true;

        public TumblerBrain(TumblerTuning tuning) => Tuning = tuning;

        public TumblerTuning Tuning { get; set; }
        public TumblerState State { get; private set; } = TumblerState.Idle;
        public float StateTime { get; private set; }
        /// <summary>상태에 새로 들어올 때마다 증가(같은 상태 재진입 포함).</summary>
        public int Epoch { get; private set; }
        public string LastReason { get; private set; } = "-";
        public int CurrentAttackId { get; private set; }
        public int BreathsStarted { get; private set; }
        public int HitsLanded { get; private set; }
        public int StaggerCount { get; private set; }
        public DamageResult LastHitResult { get; private set; } = DamageResult.Invalid;

        public bool IsDead => State == TumblerState.Dead;
        public bool TurnsToTarget => State == TumblerState.Hop || State == TumblerState.Turn;
        /// <summary>브레스가 지금 닿는 길이(브레스 중이 아니면 0).</summary>
        public float CurrentLength => State == TumblerState.Blow ? Tuning.BreathLength(StateTime) : 0f;

        public void Tick(float dt, in TumblerSense s, ITumblerAttack attack)
        {
            if (Tuning == null || State == TumblerState.Dead) return;
            if (!(dt > 0f) || float.IsInfinity(dt)) dt = 0f;
            if (!s.active)
            {
                if (State != TumblerState.Idle) Enter(TumblerState.Idle, "inactive");
                else StateTime += dt;
                return;
            }
            StateTime += dt;
            switch (State)
            {
                case TumblerState.Idle:
                    if (s.centerDistance <= Tuning.detectRange && Mathf.Abs(s.height) <= Tuning.detectHeight)
                        Enter(CanStartAttack(s) ? TumblerState.Turn : TumblerState.Hop, "detected");
                    break;
                case TumblerState.Hop:
                    if (!Keeps(s)) Enter(TumblerState.Idle, "lost");
                    else if (CanStartAttack(s)) Enter(TumblerState.Turn, "in attack range");
                    break;
                case TumblerState.Turn:
                    if (!Keeps(s)) Enter(TumblerState.Idle, "lost");
                    else if (!CanKeepAiming(s)) Enter(TumblerState.Hop, "left attack range");
                    else if (s.angle <= Tuning.turnDoneAngle) Enter(TumblerState.Windup, "aligned");
                    else if (StateTime >= Tuning.turnMaxTime) Enter(TumblerState.Windup, "turn time limit");
                    break;
                case TumblerState.Windup:
                    if (StateTime < Tuning.windup) break;
                    float overflow = StateTime - Tuning.windup;
                    Enter(TumblerState.Blow, "windup end");
                    CurrentAttackId = AttackIds.Next();
                    breathResolved = false;
                    BreathsStarted++;
                    StateTime = overflow;
                    Blow(attack);
                    break;
                case TumblerState.Blow:
                    Blow(attack);
                    break;
                case TumblerState.Rest:
                    if (StateTime >= Tuning.rest) Reevaluate(s, "rest end");
                    break;
                case TumblerState.Hit:
                    if (StateTime >= Tuning.hitStun) Reevaluate(s, "stun end");
                    break;
            }
        }

        /// <summary>놓치지 않은 거리·높이인지. 비교를 "안쪽"으로 써서 NaN 입력은 놓친 것으로 본다.</summary>
        bool Keeps(in TumblerSense s) => s.centerDistance <= Tuning.loseRange && Mathf.Abs(s.height) <= Tuning.loseHeight;

        public bool CanStartAttack(in TumblerSense s) => s.grounded && Aimable(s, 0f);

        /// <summary>방향 전환을 이어 갈 수 있는지. 경계에서 Hop·Turn을 오가지 않게 여유를 둔다(높이는 앨리스 점프도 견딘다).</summary>
        bool CanKeepAiming(in TumblerSense s) => Aimable(s, Tuning.attackLeaveMargin);

        bool Aimable(in TumblerSense s, float margin) =>
            s.lineOfSight && s.centerDistance <= Tuning.attackStartRange + margin
            && s.height >= Tuning.attackHeightMin - margin && s.height <= Tuning.attackHeightMax + margin;

        void Blow(ITumblerAttack attack)
        {
            float t = Mathf.Min(StateTime, Tuning.breathDuration);
            float length = Tuning.BreathLength(t);
            int epoch = Epoch;
            if (!breathResolved && length > 0f && attack != null)
            {
                var r = attack.TryBreathHit(length, CurrentAttackId);
                LastHitResult = r;
                if (r == DamageResult.Applied || r == DamageResult.Killed) HitsLanded++;
                if (Epoch != epoch) return; // 피해 처리 중 취소·사망(재진입 방지)
                if (r != DamageResult.IgnoredInvulnerable && r != DamageResult.IgnoredDisabled && r != DamageResult.Invalid) breathResolved = true;
            }
            if (StateTime < Tuning.breathDuration) return;
            float overflow = StateTime - Tuning.breathDuration;
            Enter(TumblerState.Rest, "breath end");
            StateTime = overflow;
        }

        void Reevaluate(in TumblerSense s, string reason) =>
            Enter(!Keeps(s) ? TumblerState.Idle : CanStartAttack(s) ? TumblerState.Turn : TumblerState.Hop, reason);

        /// <summary>EnemyHealth 결과 통지. Applied → 경직, Killed → 사망.</summary>
        public void OnDamaged(DamageResult result)
        {
            if (State == TumblerState.Dead) return;
            if (result == DamageResult.Killed) Enter(TumblerState.Dead, "killed");
            else if (result == DamageResult.Applied) { StaggerCount++; Enter(TumblerState.Hit, "hit"); }
        }

        /// <summary>진행 중인 행동을 버리고 Idle로(비활성화). 사망은 되돌리지 않는다.</summary>
        public void Cancel(string reason)
        {
            if (State != TumblerState.Dead) Enter(TumblerState.Idle, reason);
        }

        void Enter(TumblerState next, string reason)
        {
            State = next;
            StateTime = 0f;
            LastReason = reason;
            CurrentAttackId = 0;
            breathResolved = true;
            Epoch++;
        }
    }
}
