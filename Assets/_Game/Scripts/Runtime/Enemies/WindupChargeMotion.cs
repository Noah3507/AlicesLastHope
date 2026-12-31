using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>None: 돌진 안 함(원래 추적). Wind: 태엽 감기. Dash: 돌진. Brake: 미끄러지며 멈춤. Aim: 이어지는 돌진 사이. Impact: 앨리스와 부딪힌 뒤 멈칫. Dizzy: 빗나간 뒤 빈틈.</summary>
    public enum WindupChargePhase { None, Wind, Dash, Brake, Aim, Impact, Dizzy }

    /// <summary>한 프레임에 필요한 위치 정보(수평면).</summary>
    public struct WindupChargeSense
    {
        /// <summary>인형이 추적 상태이고 대상이 살아 있다.</summary>
        public bool chasing;
        public bool grounded;
        /// <summary>대상까지 가려진 것이 없다.</summary>
        public bool lineOfSight;
        /// <summary>돌진 방향 앞에 디딜 땅이 있다.</summary>
        public bool supportAhead;
        /// <summary>지난 프레임에 벽 등에 막혀 거의 못 움직였다.</summary>
        public bool blocked;
        public float centerDistance;
        /// <summary>몸 정면 기준 대상까지의 앞쪽 거리 m(뒤에 있으면 음수).</summary>
        public float forwardDistance;
        /// <summary>돌진이 앨리스에게 피해를 준다. 켜면 앞에서 멈추지 않고 부딪힐 때까지 달린다.</summary>
        public bool ramsTarget;
        /// <summary>부딪힌 것으로 보는 중심 거리 m.</summary>
        public float contactDistance;
    }

    /// <summary>
    /// 태엽 돌진의 순서와 속도(순수 C#). 부딪히면 잠깐 멈칫한 뒤 원래 공격을 한다. 부딪히지 않고 멈춘 자리가 공격 거리 안이면 인형의 원래 공격이 이어지고, 아니면 어지러워한다.
    /// 물리 이동과 자세 표시는 <see cref="WindupChargeMover"/>가 맡는다.
    /// </summary>
    public sealed class WindupChargeMotion
    {
        float travelled, passedAt, blockedFor, brakeFrom, brakeLength;
        bool missed, passed;

        public WindupChargePhase Phase { get; private set; }
        public float PhaseTime { get; private set; }
        public int BurstIndex { get; private set; }
        /// <summary>이번 프레임 앞으로 나갈 속도 m/s.</summary>
        public float Speed { get; private set; }
        /// <summary>정면에서 옆으로 벗어난 진행 각도 °(비틀거림).</summary>
        public float WobbleAngle { get; private set; }
        /// <summary>단계가 바뀔 때마다 증가. 자세를 새로 재생하는 기준.</summary>
        public int Epoch { get; private set; }
        public string LastReason { get; private set; } = "-";

        /// <summary>이 단계에서 원래 공격을 시작해도 되는지. 돌진과 어지러움 중에는 시작하지 않는다.</summary>
        public bool AllowsAttack => Phase == WindupChargePhase.None || Phase == WindupChargePhase.Wind || Phase == WindupChargePhase.Aim;
        /// <summary>브레이크 길이 s. 자세 재생 속도에 쓴다.</summary>
        public float BrakeDuration => brakeFrom > 0.01f ? 2f * brakeLength / brakeFrom : 0.05f;

        public float TurnSpeed(WindupChargeTuning t, in WindupChargePreset p, float normal)
        {
            switch (Phase)
            {
                case WindupChargePhase.None: return normal;
                case WindupChargePhase.Wind: return PhaseTime < p.windTime - t.aimLockTime ? t.aimTurnSpeed : 0f;
                case WindupChargePhase.Aim: return PhaseTime < p.burstPause - Mathf.Min(t.aimLockTime, p.burstPause * 0.4f) ? t.aimTurnSpeed : 0f;
                case WindupChargePhase.Dash: return passed ? 0f : p.steer; // 지나친 뒤에는 되돌아 틀지 않는다
                default: return 0f;
            }
        }

        /// <summary>앨리스와 부딪혔다. 이번 돌진은 여기서 끝난다(한 돌진에 한 번만 맞는 근거).</summary>
        public void Impact()
        {
            if (Phase != WindupChargePhase.Dash) return;
            Speed = 0f;
            WobbleAngle = 0f;
            Enter(WindupChargePhase.Impact, "hit the target");
        }

        /// <summary>지금 자세와 방향 그대로일 때 부딪히기까지 남은 시간 s. 부딪히지 않을 돌진이면 무한대. 패링 신호 시점에 쓴다.</summary>
        public float TimeToImpact(in WindupChargePreset p, in WindupChargeSense s)
        {
            float wait, ramp, reach = p.dashDistance - p.brakeDistance;
            switch (Phase)
            {
                case WindupChargePhase.Wind: wait = p.windTime - PhaseTime; ramp = 0f; break;
                case WindupChargePhase.Aim: wait = p.burstPause - PhaseTime; ramp = 0f; break;
                case WindupChargePhase.Dash: wait = 0f; ramp = Mathf.Min(PhaseTime, p.accelTime); reach -= travelled; break;
                default: return float.PositiveInfinity;
            }
            if (!s.ramsTarget || passed && Phase == WindupChargePhase.Dash || s.forwardDistance <= 0f || !(p.dashSpeed > 0f)) return float.PositiveInfinity;
            float side = s.centerDistance * s.centerDistance - s.forwardDistance * s.forwardDistance;
            float open = s.contactDistance * s.contactDistance - side;
            if (open < 0f) return float.PositiveInfinity; // 옆으로 비켜 있어 스치지 않는다
            float distance = Mathf.Max(0f, s.forwardDistance - Mathf.Sqrt(open));
            if (distance > reach) return float.PositiveInfinity;
            wait = Mathf.Max(0f, wait);
            if (!(p.accelTime > 0f)) return wait + distance / p.dashSpeed;
            float rampDistance = p.dashSpeed * (p.accelTime * p.accelTime - ramp * ramp) / (2f * p.accelTime);
            return distance <= rampDistance
                ? wait + Mathf.Sqrt(ramp * ramp + 2f * p.accelTime * distance / p.dashSpeed) - ramp
                : wait + p.accelTime - ramp + (distance - rampDistance) / p.dashSpeed;
        }

        public void Cancel(string reason)
        {
            if (Phase != WindupChargePhase.None) Enter(WindupChargePhase.None, reason);
            Speed = 0f;
            WobbleAngle = 0f;
        }

        public void Tick(float dt, WindupChargeTuning t, in WindupChargePreset p, in WindupChargeSense s, float attackDistance)
        {
            Speed = 0f;
            WobbleAngle = 0f;
            if (!s.chasing) { Cancel("not chasing"); return; }
            if (!(dt > 0f)) return;
            PhaseTime += dt;
            switch (Phase)
            {
                case WindupChargePhase.None:
                    if (s.centerDistance >= t.minChargeDistance && s.lineOfSight && s.grounded) { BurstIndex = 0; Enter(WindupChargePhase.Wind, "far enough"); }
                    break;
                case WindupChargePhase.Wind:
                    if (PhaseTime >= p.windTime) StartDash();
                    break;
                case WindupChargePhase.Aim:
                    if (PhaseTime >= p.burstPause) StartDash();
                    break;
                case WindupChargePhase.Dash: Dash(dt, t, p, s, attackDistance); break;
                case WindupChargePhase.Brake: Brake(dt, t, p, s, attackDistance); break;
                case WindupChargePhase.Impact:
                    if (PhaseTime >= t.impactPause) Enter(WindupChargePhase.None, "impact over");
                    break;
                case WindupChargePhase.Dizzy:
                    if (PhaseTime >= p.dizzyTime) Enter(WindupChargePhase.None, "recovered");
                    break;
            }
        }

        void StartDash()
        {
            travelled = 0f;
            blockedFor = 0f;
            missed = false;
            passed = false;
            Enter(WindupChargePhase.Dash, "wound up");
        }

        void Dash(float dt, WindupChargeTuning t, in WindupChargePreset p, in WindupChargeSense s, float attackDistance)
        {
            blockedFor = s.blocked ? blockedFor + dt : 0f;
            if (blockedFor > t.blockedTime) { Enter(WindupChargePhase.Dizzy, "hit a wall"); return; }
            if (!s.grounded || !s.supportAhead) { Enter(WindupChargePhase.Dizzy, "edge"); return; }
            float speed = p.accelTime > 0f ? p.dashSpeed * Mathf.Clamp01(PhaseTime / p.accelTime) : p.dashSpeed;
            // 지나쳤으면 빗나간 것이다. 앞에 있으면 멈출 거리가 남았을 때 미리 브레이크를 건다.
            if (!passed && s.forwardDistance <= 0f) { passed = true; passedAt = travelled; }
            if (passed && travelled - passedAt >= p.overshoot) { StartBrake(speed, p.brakeDistance, true, "passed"); return; }
            float room = s.forwardDistance - t.stopDistance;
            // 옆으로 벗어난 거리가 커서 멈춰도 공격이 닿지 않으면 브레이크를 걸지 않고 그대로 지나친다.
            float side = s.centerDistance * s.centerDistance - s.forwardDistance * s.forwardDistance;
            bool inFront = side <= attackDistance * attackDistance - t.stopDistance * t.stopDistance;
            if (!s.ramsTarget && !passed && room <= p.brakeDistance && inFront)
            {
                StartBrake(speed, Mathf.Clamp(room, 0.05f, p.brakeDistance), false, "in front of target");
                return;
            }
            if (travelled >= p.dashDistance - p.brakeDistance) { StartBrake(speed, p.brakeDistance, passed, "spring ran out"); return; }
            Speed = speed;
            WobbleAngle = p.wobbleAngle > 0f ? p.wobbleAngle * Mathf.Cos(PhaseTime / p.wobblePeriod * 2f * Mathf.PI) : 0f;
            travelled += speed * dt;
        }

        void StartBrake(float speed, float distance, bool pastTarget, string reason)
        {
            brakeFrom = Mathf.Max(speed, 0.5f);
            brakeLength = distance;
            missed = pastTarget;
            Enter(WindupChargePhase.Brake, reason);
            Speed = brakeFrom;
        }

        void Brake(float dt, WindupChargeTuning t, in WindupChargePreset p, in WindupChargeSense s, float attackDistance)
        {
            float duration = BrakeDuration;
            if (PhaseTime < duration)
            {
                Speed = s.grounded && s.supportAhead ? brakeFrom * (1f - PhaseTime / duration) : 0f;
                return;
            }
            if (!missed && s.centerDistance <= attackDistance) { Enter(WindupChargePhase.None, "in attack range"); return; }
            // 이어서 돌진하는 후보는 지나쳤어도 남은 횟수만큼 다시 겨눈다.
            if (BurstIndex + 1 < p.bursts) { BurstIndex++; Enter(WindupChargePhase.Aim, "next burst"); return; }
            Enter(WindupChargePhase.Dizzy, "missed");
        }

        void Enter(WindupChargePhase next, string reason)
        {
            Phase = next;
            PhaseTime = 0f;
            LastReason = reason;
            Epoch++;
        }
    }
}
