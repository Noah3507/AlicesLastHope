using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>잡몹 체력바의 표시 규칙. 화면 없이 시간과 비율만 확인한다.</summary>
    public sealed class EnemyHpBarTimelineTests
    {
        EnemyHpBarStyle style;
        EnemyHpBarTimeline bar;

        [SetUp]
        public void SetUp()
        {
            style = ScriptableObject.CreateInstance<EnemyHpBarStyle>();
            style.trailHold = 0.7f;
            style.trailSpeed = 0.5f;
            style.visibleTime = 5f;
            style.deadVisibleTime = 1.5f;
            style.numberTime = 2f;
            bar = new EnemyHpBarTimeline();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(style);

        [Test]
        public void HiddenUntilFirstHit()
        {
            Assert.IsFalse(bar.Visible(0f, style));
            bar.Hit(0.75f, 10, false, 10f, style);
            Assert.IsTrue(bar.Visible(10f, style));
        }

        [Test]
        public void HealthDropsAtOnceAndTrailWaits()
        {
            bar.Hit(0.75f, 10, false, 10f, style);
            Assert.AreEqual(0.75f, bar.Health, 1e-4f);
            Assert.AreEqual(1f, bar.Trail(10.69f, style), 1e-3f);
            Assert.AreEqual(0.9f, bar.Trail(10.9f, style), 1e-3f);
            Assert.AreEqual(0.75f, bar.Trail(20f, style), 1e-4f);
        }

        [Test]
        public void SecondHitDoesNotRestartTheWait()
        {
            bar.Hit(0.75f, 10, false, 10f, style);
            bar.Hit(0.5f, 10, false, 10.5f, style);
            Assert.AreEqual(1f, bar.Trail(10.7f, style), 1e-3f);
            Assert.AreEqual(0.9f, bar.Trail(10.9f, style), 1e-3f);
        }

        [Test]
        public void HitWhileDrainingKeepsDraining()
        {
            bar.Hit(0.75f, 10, false, 10f, style);
            bar.Hit(0.25f, 20, false, 10.9f, style);
            Assert.AreEqual(0.9f, bar.Trail(10.9f, style), 1e-3f);
            Assert.AreEqual(0.8f, bar.Trail(11.1f, style), 1e-3f);
        }

        [Test]
        public void HitAfterTrailCaughtUpWaitsAgainFromLastHealth()
        {
            bar.Hit(0.75f, 10, false, 10f, style);
            bar.Hit(0.5f, 10, false, 13f, style);
            Assert.AreEqual(0.75f, bar.Trail(13.69f, style), 1e-3f);
            Assert.AreEqual(0.65f, bar.Trail(13.9f, style), 1e-3f);
        }

        [Test]
        public void DamageAddsUpUntilTheNumberDisappears()
        {
            bar.Hit(0.75f, 10, false, 10f, style);
            bar.Hit(0.5f, 10, false, 11.5f, style);
            Assert.AreEqual(20, bar.Damage);
            Assert.IsFalse(bar.NumberVisible(13.6f, style));
            bar.Hit(0.25f, 10, false, 13.6f, style);
            Assert.AreEqual(10, bar.Damage);
        }

        [Test]
        public void DeadBarEmptiesAndLeavesSooner()
        {
            bar.Hit(0f, 40, true, 10f, style);
            Assert.AreEqual(0f, bar.Health);
            Assert.IsTrue(bar.Visible(11.4f, style));
            Assert.IsTrue(bar.NumberVisible(11.4f, style));
            Assert.IsFalse(bar.Visible(11.6f, style));
        }

        [Test]
        public void ResetHidesAndRefills()
        {
            bar.Hit(0f, 40, true, 10f, style);
            bar.Reset();
            Assert.IsFalse(bar.Visible(10f, style));
            bar.Hit(0.75f, 10, false, 10.1f, style);
            Assert.AreEqual(1f, bar.Trail(10.2f, style), 1e-3f);
            Assert.AreEqual(10, bar.Damage);
        }
    }
}
