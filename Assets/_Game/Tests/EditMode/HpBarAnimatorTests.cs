using AlicesLastHope.UI;
using NUnit.Framework;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>Step 12 체력바 표시 상태(DD-120): 잔상 0.5초 유지 + 0.3초 감소, 회복 0.5초, 30% 위험, 연속 피해·회복.</summary>
    public sealed class HpBarAnimatorTests
    {
        const float Eps = 0.0005f;

        [Test]
        public void Damage_DropsImmediately_TrailHolds05_ThenShrinks03()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(1f);
            a.SetTarget(0.85f, 10f);
            Assert.That(a.Displayed(10f), Is.EqualTo(0.85f).Within(Eps), "health drops at once");
            Assert.That(a.Trail(10f), Is.EqualTo(1f).Within(Eps), "trail starts at the old value");
            Assert.That(a.Trail(10.49f), Is.EqualTo(1f).Within(Eps), "trail holds 0.5 s");
            Assert.That(a.Trail(10.65f), Is.EqualTo(0.925f).Within(Eps), "halfway through the 0.3 s shrink");
            Assert.That(a.Trail(10.8f), Is.EqualTo(0.85f).Within(Eps), "trail gone after 0.8 s");
            Assert.That(a.HasTrail(10.81f), Is.False);
        }

        [Test]
        public void ConsecutiveDamage_KeepsHighestTrail_NeverRunsBackwards()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(1f);
            a.SetTarget(0.85f, 0f);
            float before = a.Trail(0.6f); // shrinking
            a.SetTarget(0.70f, 0.6f);
            Assert.That(a.Trail(0.6f), Is.EqualTo(before).Within(Eps), "trail restarts from what was on screen, not the old target");
            Assert.That(a.Displayed(0.6f), Is.EqualTo(0.70f).Within(Eps));
            float prev = a.Trail(0.6f);
            for (float t = 0.6f; t <= 1.6f; t += 0.02f)
            {
                float now = a.Trail(t);
                Assert.That(now, Is.LessThanOrEqualTo(prev + Eps), "trail only shrinks");
                Assert.That(now, Is.GreaterThanOrEqualTo(a.Displayed(t) - Eps), "trail never below health");
                prev = now;
            }
            Assert.That(a.Trail(1.41f), Is.EqualTo(0.70f).Within(Eps));
        }

        [Test]
        public void Heal_FillsOver05_DamageDuringHeal_DropsFromShownValue()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(0.5f);
            a.SetTarget(0.9f, 0f);
            Assert.That(a.Displayed(0f), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(a.Displayed(0.25f), Is.EqualTo(0.7f).Within(Eps));
            Assert.That(a.Displayed(0.5f), Is.EqualTo(0.9f).Within(Eps));
            Assert.That(a.HasTrail(0.25f), Is.False, "no gold trail while healing");

            a.SetImmediate(0.5f);
            a.SetTarget(0.9f, 0f);
            a.SetTarget(0.6f, 0.25f); // shown 0.7 → hit to 0.6
            Assert.That(a.Displayed(0.25f), Is.EqualTo(0.6f).Within(Eps), "damage wins at once");
            Assert.That(a.Trail(0.25f), Is.EqualTo(0.7f).Within(Eps), "trail from the shown value");

            a.SetImmediate(0.5f);
            a.SetTarget(0.9f, 0f);
            a.SetTarget(0.95f, 0.25f); // heal again mid-heal
            Assert.That(a.Displayed(0.25f), Is.EqualTo(0.7f).Within(Eps), "no jump");
            Assert.That(a.Displayed(0.75f), Is.EqualTo(0.95f).Within(Eps));
        }

        [Test]
        public void HealAfterDamage_TrailAboveNewValue_KeepsShrinking()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(1f);
            a.SetTarget(0.4f, 0f);
            a.SetTarget(0.6f, 0.1f);
            Assert.That(a.Trail(0.1f), Is.EqualTo(1f).Within(Eps));
            Assert.That(a.Trail(0.8f), Is.EqualTo(0.6f).Within(Eps));
            Assert.That(a.Displayed(0.6f), Is.EqualTo(0.6f).Within(Eps));
        }

        [Test]
        public void Danger_AtOrBelow30Percent_Blinks1sPeriod_ImmediateClears()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(0.31f);
            Assert.That(a.IsDanger(0f), Is.False);
            Assert.That(a.FrameAlpha(0.25f), Is.EqualTo(1f));
            a.SetTarget(0.30f, 0f);
            Assert.That(a.IsDanger(0f), Is.True, "30% is danger");
            Assert.That(a.FrameAlpha(0f), Is.EqualTo(1f).Within(Eps), "blink peak");
            Assert.That(a.FrameAlpha(0.5f), Is.EqualTo(HpBarAnimator.BlinkMinAlpha).Within(Eps), "half period");
            Assert.That(a.FrameAlpha(1f), Is.EqualTo(1f).Within(Eps), "1 s period");
            a.SetTarget(0f, 1f);
            Assert.That(a.IsDanger(1f) && a.Displayed(1f) == 0f, Is.True, "dead: empty bar, danger art");
            a.SetImmediate(1f);
            Assert.That(a.IsDanger(1f) || a.HasTrail(1f), Is.False, "restart clears trail and danger");
            Assert.That(a.Displayed(1f), Is.EqualTo(1f));
        }

        [Test]
        public void Clamps_OutOfRange()
        {
            var a = new HpBarAnimator();
            a.SetImmediate(2f);
            Assert.That(a.Target, Is.EqualTo(1f));
            a.SetTarget(-1f, 0f);
            Assert.That(a.Displayed(0f), Is.EqualTo(0f));
        }
    }
}
