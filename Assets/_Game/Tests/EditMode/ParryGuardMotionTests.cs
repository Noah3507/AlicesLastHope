using AlicesLastHope.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Tests
{
    public sealed class ParryGuardMotionTests
    {
        const string DataPath = "Assets/_Game/Data/Combat/ParryGuardMotion.asset";
        const string ModelPath = "Assets/_Game/Art/Characters/Alice/Model/Alice_Character.fbx";

        [Test]
        public void Data_MatchesAliceModel()
        {
            var data = AssetDatabase.LoadAssetAtPath<ParryGuardMotionData>(DataPath);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.poses, Is.Not.Empty);
            Assert.That(model.transform.Find(data.hipsPath), Is.Not.Null);
            foreach (var path in data.upperPaths) Assert.That(model.transform.Find(path), Is.Not.Null, path);
            foreach (var path in data.lowerPaths) Assert.That(model.transform.Find(path), Is.Not.Null, path);
            StringAssert.EndsWith("/weapon", data.upperPaths[data.upperPaths.Length - 1]);
            foreach (var pose in data.poses)
            {
                Check(pose.holdUpper, data.upperPaths.Length);
                Check(pose.impactUpper, data.upperPaths.Length);
                Check(pose.holdLower, data.lowerPaths.Length);
                Check(pose.impactLower, data.lowerPaths.Length);
            }
        }

        static void Check(Quaternion[] rotations, int count)
        {
            Assert.That(rotations.Length, Is.EqualTo(count));
            foreach (var q in rotations) Assert.That(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w, Is.EqualTo(1f).Within(1e-3f));
        }

        [Test]
        public void Timeline_RaisesHoldsAndLowers()
        {
            var d = ScriptableObject.CreateInstance<ParryGuardMotionData>();
            try
            {
                var t = new ParryGuardTimeline();
                t.Press(d);
                t.Tick(d, d.raise * 0.5f);
                Assert.That(t.Weight, Is.InRange(0.5f, 0.99f));
                t.Tick(d, d.raise);
                Assert.That(t.Weight, Is.EqualTo(1f));
                t.Tick(d, d.hold - d.raise * 1.5f - 0.01f);
                Assert.That(t.Weight, Is.EqualTo(1f), "유지 시간 끝까지 막고 있어야 한다");
                t.Tick(d, 0.01f + d.lower * 0.5f);
                Assert.That(t.Weight, Is.InRange(0.2f, 0.8f));
                t.Tick(d, d.lower);
                Assert.That(t.IsActive, Is.False);
                Assert.That(t.Weight, Is.EqualTo(0f));
            }
            finally { Object.DestroyImmediate(d); }
        }

        [Test]
        public void Timeline_GuardedRecoilsLessThanPerfect()
        {
            var d = ScriptableObject.CreateInstance<ParryGuardMotionData>();
            try
            {
                var t = new ParryGuardTimeline();
                t.Hit(d, d.guardedImpact);
                t.Tick(d, d.impactIn);
                Assert.That(t.Weight, Is.EqualTo(1f));
                Assert.That(t.Impact, Is.EqualTo(d.guardedImpact).Within(1e-3f));
            }
            finally { Object.DestroyImmediate(d); }
        }

        [Test]
        public void Timeline_SuccessGuardsAtOnceAndRecoils()
        {
            var d = ScriptableObject.CreateInstance<ParryGuardMotionData>();
            try
            {
                var t = new ParryGuardTimeline();
                t.Press(d);
                t.Hit(d);
                Assert.That(t.Weight, Is.EqualTo(1f));
                t.Tick(d, d.impactIn);
                Assert.That(t.Impact, Is.EqualTo(1f).Within(1e-3f));
                t.Tick(d, d.impactOut + 0.001f);
                Assert.That(t.Impact, Is.EqualTo(0f));
                Assert.That(t.Weight, Is.EqualTo(1f));
                t.Cancel(d);
                t.Tick(d, d.cancel);
                Assert.That(t.IsActive, Is.False);
            }
            finally { Object.DestroyImmediate(d); }
        }
    }
}
