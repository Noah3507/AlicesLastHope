using AlicesLastHope.Enemies;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>태엽 인형 돌진 순서와 거리(순수 논리). 평면 위의 인형과 앨리스를 60프레임으로 계산한다.</summary>
    public sealed class WindupChargeLogicTests
    {
        const float AttackDistance = 1.5f;

        sealed class Run
        {
            public readonly WindupChargeMotion motion = new();
            public WindupChargeTuning tuning;
            public WindupChargePreset preset;
            public Vector2 doll, alice;
            public float yaw, time, closest = float.MaxValue;
            public bool wall, edge, chasing = true, rams;
            public int impacts;
            public const float Contact = 0.6f; // 반지름 0.2 + 0.25 + 틈 0.15
            public WindupChargeSense sense;
            public bool dashed, dizzy;

            public float Distance => Vector2.Distance(doll, alice);

            public void Step(float dt)
            {
                Vector2 to = alice - doll;
                var fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
                bool moving = motion.Phase == WindupChargePhase.Dash;
                motion.Tick(dt, tuning, preset, sense = new WindupChargeSense
                {
                    chasing = chasing, grounded = true, lineOfSight = true, supportAhead = !edge, blocked = wall && moving,
                    centerDistance = to.magnitude, forwardDistance = Vector2.Dot(to, fwd), ramsTarget = rams, contactDistance = Contact,
                }, AttackDistance);
                float want = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, want, motion.TurnSpeed(tuning, preset, 360f) * dt);
                float a = (yaw + motion.WobbleAngle) * Mathf.Deg2Rad;
                if (!wall) doll += new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (motion.Speed * dt);
                if (rams && motion.Phase == WindupChargePhase.Dash && Distance <= Contact) { impacts++; motion.Impact(); }
                closest = Mathf.Min(closest, Distance);
                dashed |= motion.Phase == WindupChargePhase.Dash;
                dizzy |= motion.Phase == WindupChargePhase.Dizzy;
                time += dt;
            }

            /// <summary>공격을 시작할 수 있는 자리에 왔으면 true.</summary>
            public bool UntilAttack(float seconds, float dt = 1f / 60f)
            {
                while (time < seconds)
                {
                    Step(dt);
                    if (dashed && motion.AllowsAttack && Distance <= AttackDistance) return true;
                }
                return false;
            }
        }

        static Run New(int preset, float distance = 5.5f)
        {
            var t = ScriptableObject.CreateInstance<WindupChargeTuning>();
            return new Run { tuning = t, preset = t.presets[preset], alice = new Vector2(0f, distance) };
        }

        [Test]
        public void StandingTarget_EndsInAttackRange_WithoutTouching([Values(0, 1, 2)] int preset, [Values(2.6f, 3.5f, 5.5f, 6f)] float distance, [Values(30f, 60f, 144f)] float fps)
        {
            var r = New(preset, distance);
            Assert.That(r.UntilAttack(8f, 1f / fps), Is.True, r.motion.LastReason);
            Assert.That(r.dizzy, Is.False);
            Assert.That(r.closest, Is.GreaterThan(0.6f)); // 두 몸의 반지름 합보다 멀리 멈춘다
        }

        [Test]
        public void SideStepAfterAimLock_MakesItMiss_AndLeavesAnOpening()
        {
            var r = New(0);
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            r.alice += new Vector2(3f, 0f);
            Assert.That(r.UntilAttack(2.5f), Is.False);
            Assert.That(r.dizzy, Is.True);
        }

        [Test]
        public void ChosenPreset_ReachesATargetTenMetresAway([Values(30f, 60f, 144f)] float fps)
        {
            var r = New(0, 10f);
            Assert.That(r.UntilAttack(5f, 1f / fps), Is.True, r.motion.LastReason);
            Assert.That(r.dizzy, Is.False);
        }

        [Test]
        public void Miss_RunsPastTheTarget_InAStraightLine()
        {
            var r = New(0, 8f);
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            r.alice += new Vector2(3f, 0f);
            float aliceY = r.alice.y;
            while (r.motion.Phase == WindupChargePhase.Dash || r.motion.Phase == WindupChargePhase.Brake) r.Step(1f / 60f);
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.Dizzy));
            Assert.That(r.doll.y, Is.GreaterThan(aliceY + 2f));
        }

        [Test]
        public void Ram_HitsAStandingTargetOnce_ThenPauses([Values(0, 2)] int preset, [Values(2.6f, 5.5f, 10f)] float distance, [Values(30f, 60f, 144f)] float fps)
        {
            if (preset == 2 && distance > 6f) return; // 비틀비틀 후보는 최대 8m라 10m에는 닿지 않는다
            var r = New(preset, distance);
            r.rams = true;
            while (r.impacts == 0 && r.time < 6f) r.Step(1f / fps);
            Assert.That(r.impacts, Is.EqualTo(1), r.motion.LastReason);
            float hitAt = r.time;
            Assert.That(r.motion.AllowsAttack, Is.False);
            while (r.motion.Phase == WindupChargePhase.Impact) r.Step(1f / fps);
            Assert.That(r.time - hitAt, Is.EqualTo(r.tuning.impactPause).Within(0.05f));
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.None));
            Assert.That(r.impacts, Is.EqualTo(1));
        }

        /// <summary>부딪힌 뒤 1타 섬광(타격 0.4초 전)은 앨리스의 피격 무적 1초가 끝난 다음에 켜져야 한다.</summary>
        [Test]
        public void ImpactPause_LetsTheNextSwingSignalComeAfterInvulnerability()
        {
            var t = ScriptableObject.CreateInstance<WindupChargeTuning>();
            const float windup = 0.65f, firstHit = 0.229f, flashLead = 0.4f, invulnerable = 1f;
            Assert.That(t.impactPause + windup + firstHit - flashLead, Is.GreaterThan(invulnerable));
        }

        [Test]
        public void TimeToImpact_MatchesTheRealImpact([Values(2.6f, 5.5f, 10f)] float distance, [Values(60f, 144f)] float fps)
        {
            var r = New(0, distance);
            r.rams = true;
            float signalAt = -1f;
            while (r.impacts == 0 && r.time < 6f)
            {
                r.Step(1f / fps);
                if (signalAt < 0f && r.motion.TimeToImpact(r.preset, r.sense) <= 0.4f) signalAt = r.time;
            }
            Assert.That(signalAt, Is.GreaterThan(0f));
            Assert.That(r.time - signalAt, Is.EqualTo(0.4f).Within(0.06f));
        }

        [Test]
        public void SideStep_AvoidsTheRam_AndNoSignalIsPredicted()
        {
            var r = New(0);
            r.rams = true;
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            r.alice += new Vector2(3f, 0f);
            r.Step(1f / 60f);
            Assert.That(r.motion.TimeToImpact(r.preset, r.sense), Is.EqualTo(float.PositiveInfinity));
            while (!r.dizzy && r.time < 8f) r.Step(1f / 60f);
            Assert.That(r.dizzy, Is.True);
            Assert.That(r.impacts, Is.Zero);
        }

        [Test]
        public void AttackIsHeld_DuringDashBrakeAndDizzy()
        {
            var r = New(0);
            for (int i = 0; i < 300; i++)
            {
                r.Step(1f / 60f);
                var p = r.motion.Phase;
                bool held = p == WindupChargePhase.Dash || p == WindupChargePhase.Brake || p == WindupChargePhase.Dizzy;
                Assert.That(r.motion.AllowsAttack, Is.EqualTo(!held));
            }
        }

        [Test]
        public void CloseTarget_DoesNotCharge()
        {
            var r = New(0, 2f);
            for (int i = 0; i < 120; i++) r.Step(1f / 60f);
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.None));
        }

        [Test]
        public void Wall_EndsTheDashDizzy()
        {
            var r = New(0);
            r.wall = true;
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            for (int i = 0; i < 12; i++) r.Step(1f / 60f);
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.Dizzy));
        }

        [Test]
        public void Edge_StopsImmediately()
        {
            var r = New(0);
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            r.edge = true;
            r.Step(1f / 60f);
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.Dizzy));
            Assert.That(r.motion.Speed, Is.Zero);
        }

        [Test]
        public void HitOrDeath_CancelsTheCharge()
        {
            var r = New(0);
            while (r.motion.Phase != WindupChargePhase.Dash) r.Step(1f / 60f);
            r.chasing = false;
            r.Step(1f / 60f);
            Assert.That(r.motion.Phase, Is.EqualTo(WindupChargePhase.None));
            Assert.That(r.motion.Speed, Is.Zero);
        }

        [Test]
        public void HopPreset_DashesThreeTimesBeforeGivingUp()
        {
            var r = New(1);
            int dashes = 0;
            var last = WindupChargePhase.None;
            while (!r.dizzy && r.time < 10f)
            {
                r.alice = r.doll + new Vector2(0f, 6f); // 계속 멀어지는 대상
                r.Step(1f / 60f);
                if (r.motion.Phase == WindupChargePhase.Dash && last != WindupChargePhase.Dash) dashes++;
                last = r.motion.Phase;
            }
            Assert.That(dashes, Is.EqualTo(3));
        }
    }
}
