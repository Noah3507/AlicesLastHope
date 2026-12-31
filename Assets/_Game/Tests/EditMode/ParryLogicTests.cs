using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>패링 시험 기능: 입력 시각 판정, 공격 끊기와 무방비, 섬광 시점(순수 논리).</summary>
    public sealed class ParryLogicTests
    {
        const float Frame = 1f / 60f;

        sealed class Attack : IBabyDollAttack
        {
            public readonly List<int> swings = new();
            public System.Func<int, DamageResult> onSwing = _ => DamageResult.Applied;
            public DamageResult TrySwingHit(int swingIndex, int attackId)
            {
                swings.Add(swingIndex);
                return onSwing(swingIndex);
            }
        }

        static BabyDollTuning NewTuning() => ScriptableObject.CreateInstance<BabyDollTuning>();

        static BabyDollSense Near() => new BabyDollSense
        {
            active = true, targetValid = true, centerDistance = 1.2f, lineOfSight = true, grounded = true, inReach = true,
        };

        static BabyDollBrain InWindup(BabyDollTuning t, Attack a)
        {
            var b = new BabyDollBrain(t);
            b.Tick(Frame, Near(), a);
            b.Tick(Frame, Near(), a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Windup));
            return b;
        }

        static float TimeIn(BabyDollBrain b, BabyDollState state, Attack a)
        {
            float t = 0f;
            while (b.State == state && t < 5f) { b.Tick(Frame, Near(), a); t += Frame; }
            return t;
        }

        [Test]
        public void Timing_OpensForWindow_AndIgnoresMashing()
        {
            var p = new ParryTiming();
            Assert.That(p.IsOpen(0f, 0.2f), Is.False, "never pressed");
            Assert.That(p.TryPress(10f, 0.5f), Is.True);
            Assert.That(p.IsOpen(10f, 0.2f), Is.True);
            Assert.That(p.IsOpen(10.19f, 0.2f), Is.True);
            Assert.That(p.IsOpen(10.21f, 0.2f), Is.False);
            Assert.That(p.TryPress(10.3f, 0.5f), Is.False, "waiting");
            Assert.That(p.IsOpen(10.3f, 0.2f), Is.False, "ignored press does not open the window");
            Assert.That(p.TryPress(10.51f, 0.5f), Is.True, "ignored press does not extend the wait");
        }

        [Test]
        public void Timing_Consume_ClosesWindowAndAllowsNextPress()
        {
            var p = new ParryTiming();
            p.TryPress(1f, 0.5f);
            p.Consume();
            Assert.That(p.IsOpen(1f, 0.2f), Is.False);
            Assert.That(p.TryPress(1.01f, 0.5f), Is.True);
        }

        [TestCase(0f, ParryTier.Perfect)]
        [TestCase(0.19f, ParryTier.Perfect)]
        [TestCase(0.21f, ParryTier.Normal)]
        [TestCase(0.34f, ParryTier.Normal)]
        [TestCase(0.36f, ParryTier.None)]
        public void Timing_JudgesTierByElapsedTime(float after, ParryTier expected)
        {
            var p = new ParryTiming();
            Assert.That(p.Judge(10f, 0.2f, 0.35f), Is.EqualTo(ParryTier.None), "never pressed");
            p.TryPress(10f, 0.5f);
            Assert.That(p.Judge(10f + after, 0.2f, 0.35f), Is.EqualTo(expected));
            p.Consume();
            Assert.That(p.Judge(10f + after, 0.2f, 0.35f), Is.EqualTo(ParryTier.None), "used once");
        }

        [TestCase(15, 0.3f, 11)]
        [TestCase(15, 0.5f, 8)]
        [TestCase(15, 0.7f, 5)]
        [TestCase(15, 0f, 15)]
        [TestCase(15, 1f, 1)]
        [TestCase(1, 0.5f, 1)]
        [TestCase(0, 0.5f, 0)]
        public void NormalParry_ReducesDamage_ButNeverToZero(int damage, float reduction, int expected) =>
            Assert.That(ParryTiming.Reduce(damage, reduction), Is.EqualTo(expected));

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void BreakGuard_InsideHit_StopsRemainingSwings(int parriedSwing)
        {
            var a = new Attack();
            var b = InWindup(NewTuning(), a);
            a.onSwing = i =>
            {
                if (i != parriedSwing) return DamageResult.Applied;
                b.BreakGuard(1.5f);
                return DamageResult.IgnoredInvulnerable;
            };
            for (int i = 0; i < 300 && b.State != BabyDollState.Hit; i++) b.Tick(Frame, Near(), a);
            Assert.That(b.IsGuardBroken, Is.True);
            Assert.That(a.swings.Count, Is.EqualTo(parriedSwing + 1));
            Assert.That(TimeIn(b, BabyDollState.Hit, a), Is.EqualTo(1.5f).Within(Frame + 1e-3f));
            Assert.That(a.swings.Count, Is.EqualTo(parriedSwing + 1), "no swing during the break");
            Assert.That(b.IsGuardBroken, Is.False);
        }

        [Test]
        public void HitDuringBreak_DoesNotShortenOrExtendIt()
        {
            var a = new Attack();
            var b = InWindup(NewTuning(), a);
            b.BreakGuard(1.5f);
            for (int i = 0; i < 30; i++) b.Tick(Frame, Near(), a);
            int epoch = b.Epoch;
            b.OnDamaged(DamageResult.Applied);
            Assert.That(b.Epoch, Is.GreaterThan(epoch), "hit animation plays again");
            Assert.That(TimeIn(b, BabyDollState.Hit, a), Is.EqualTo(1f).Within(2f * Frame));
        }

        [Test]
        public void HitAtEndOfBreak_StillGivesNormalStun()
        {
            var t = NewTuning();
            var a = new Attack();
            var b = InWindup(t, a);
            b.BreakGuard(1.5f);
            for (int i = 0; i < 84; i++) b.Tick(Frame, Near(), a);
            b.OnDamaged(DamageResult.Applied);
            Assert.That(TimeIn(b, BabyDollState.Hit, a), Is.EqualTo(t.hitStun).Within(Frame + 1e-3f));
        }

        [Test]
        public void KilledDuringBreak_IsDead()
        {
            var b = InWindup(NewTuning(), new Attack());
            b.BreakGuard(1.5f);
            b.OnDamaged(DamageResult.Killed);
            Assert.That(b.IsDead, Is.True);
            b.BreakGuard(1.5f);
            Assert.That(b.IsDead, Is.True);
        }

        [Test]
        public void Flash_ComesBeforeEachHit()
        {
            var a = new Attack { onSwing = _ => DamageResult.Invalid }; // 모두 빗나가 3타까지 이어진다
            var b = InWindup(NewTuning(), a);
            var flash = new Dictionary<int, float>();
            var hit = new Dictionary<int, float>();
            float now = 0f;
            for (int i = 0; i < 200 && b.IsAttacking; i++)
            {
                if (BabyDollParryFlash.TryGetFlash(b, 0.4f, 0.2f, out int swing) && !flash.ContainsKey(swing)) flash[swing] = now;
                a.swings.Clear();
                b.Tick(Frame, Near(), a);
                now += Frame;
                foreach (int s in a.swings) if (!hit.ContainsKey(s)) hit[s] = now;
            }
            Assert.That(flash.Count, Is.EqualTo(3));
            Assert.That(hit[0] - flash[0], Is.EqualTo(0.4f).Within(2f * Frame));
            Assert.That(hit[1] - flash[1], Is.EqualTo(0.2f).Within(2f * Frame));
            Assert.That(hit[2] - flash[2], Is.EqualTo(0.2f).Within(2f * Frame));
        }

        [Test]
        public void Flash_IsOffOutsideAttack()
        {
            var b = InWindup(NewTuning(), new Attack());
            b.BreakGuard(1.5f);
            Assert.That(BabyDollParryFlash.TryGetFlash(b, 0.4f, 0.2f, out _), Is.False);
        }
    }
}
