using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Editor;
using AlicesLastHope.Enemies;
using AlicesLastHope.Forest;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>Step 14 오뚝이 상태 기계·브레스 원뿔·연출 계산·프리팹 구성과 혼합 조우의 처치 집계.</summary>
    public sealed class TumblerLogicTests
    {
        sealed class FakeAttack : ITumblerAttack
        {
            public readonly Queue<DamageResult> Results = new();
            public DamageResult Default = DamageResult.Invalid;
            public readonly List<(float length, int id)> Calls = new();
            public System.Action OnCall;
            public DamageResult TryBreathHit(float length, int attackId)
            {
                Calls.Add((length, attackId));
                OnCall?.Invoke();
                return Results.Count > 0 ? Results.Dequeue() : Default;
            }
        }

        sealed class StubEnemy : EncounterEnemy
        {
            public override EnemyHealth Health => GetComponent<EnemyHealth>();
            public override void SetTarget(PlayerHealth player) { }
            public void Defeat() => RaiseDefeated();
        }

        const float Dt = 1f / 60f;
        TumblerTuning tuning;
        TumblerBrain brain;
        FakeAttack attack;
        readonly List<Object> garbage = new();

        [SetUp]
        public void SetUp()
        {
            tuning = ScriptableObject.CreateInstance<TumblerTuning>();
            garbage.Add(tuning);
            brain = new TumblerBrain(tuning);
            attack = new FakeAttack();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in garbage) if (o != null) Object.DestroyImmediate(o);
            garbage.Clear();
        }

        static TumblerSense At(float distance, float angle = 0f, float height = 0f, bool los = true, bool active = true) =>
            new() { active = active, centerDistance = distance, angle = angle, height = height, lineOfSight = los, grounded = true };

        void Run(float seconds, TumblerSense s)
        {
            for (int i = 0, n = Mathf.RoundToInt(seconds / Dt); i < n; i++) brain.Tick(Dt, s, attack);
        }

        void ToState(TumblerState state, TumblerSense s)
        {
            for (int i = 0; i < 600 && brain.State != state; i++) brain.Tick(Dt, s, attack);
            Assert.That(brain.State, Is.EqualTo(state));
        }

        // ---------------------------------------------------------------- 상태

        [Test]
        public void Idle_DetectBoundary_10m_AndHeight_HopWhenFar_TurnWhenAttackable()
        {
            brain.Tick(Dt, At(10.01f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Idle));
            brain.Tick(Dt, At(5f, height: 2.1f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Idle), "too high");
            brain.Tick(Dt, At(10f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Hop));
            brain = new TumblerBrain(tuning);
            brain.Tick(Dt, At(3f, 90f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Turn), "already in attack range");
        }

        [Test]
        public void Hop_KeepsTo14m_ThenIdle_TurnAt4m_NotWhenOccluded()
        {
            ToState(TumblerState.Hop, At(9f));
            Run(0.5f, At(14f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Hop));
            Run(0.5f, At(3f, los: false));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Hop), "wall between");
            brain.Tick(Dt, At(4f, 50f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Turn));
            brain = new TumblerBrain(tuning);
            ToState(TumblerState.Hop, At(9f));
            brain.Tick(Dt, At(14.1f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Idle));
            Assert.That(brain.LastReason, Is.EqualTo("lost"));
        }

        [Test]
        public void Turn_Aligned3Deg_OrOneSecondLimit_LeaveMargin_Occlusion_Lost()
        {
            ToState(TumblerState.Turn, At(3f, 90f));
            Run(0.5f, At(4.5f, 90f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Turn), "inside the 0.5 m margin");
            brain.Tick(Dt, At(4.5f, 3f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Windup));

            brain = new TumblerBrain(tuning);
            ToState(TumblerState.Turn, At(3f, 90f));
            Run(1.05f, At(3f, 90f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Windup), "a circling player cannot stall the attack");
            Assert.That(brain.LastReason, Is.EqualTo("turn time limit"));

            foreach (var (sense, expected) in new[]
                     { (At(4.51f, 90f), TumblerState.Hop), (At(3f, 90f, los: false), TumblerState.Hop), (At(3f, 0f, 1.6f), TumblerState.Hop), (At(14.1f, 0f), TumblerState.Idle), (At(3f, 0f, 3.1f), TumblerState.Idle) })
            {
                brain = new TumblerBrain(tuning);
                ToState(TumblerState.Turn, At(3f, 90f));
                brain.Tick(Dt, sense, attack);
                Assert.That(brain.State, Is.EqualTo(expected), $"{sense.centerDistance} h {sense.height} los {sense.lineOfSight}");
            }
        }

        [Test]
        public void Windup06_Blow10_Rest15_ThenReevaluates_NoTrackingCancel()
        {
            ToState(TumblerState.Windup, At(3f));
            // 예고에 들어온 뒤에는 멀어지거나 가려져도 취소하지 않는다(방향 고정, 피해는 원뿔 판정이 거른다).
            Run(0.55f, At(9f, 170f, los: false));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Windup));
            Assert.That(attack.Calls, Is.Empty, "no damage in windup");
            Run(0.1f, At(3f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Blow));
            Run(0.9f, At(3f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Blow));
            Run(0.1f, At(3f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Rest));
            Run(1.4f, At(3f));
            Assert.That(brain.State, Is.EqualTo(TumblerState.Rest));
            int calls = attack.Calls.Count;
            var next = brain;
            ToState(TumblerState.Turn, At(3f, 90f));
            Assert.That(attack.Calls.Count, Is.EqualTo(calls), "no damage outside the breath");
            foreach (var (d, expected) in new[] { (8f, TumblerState.Hop), (20f, TumblerState.Idle) })
            {
                brain = new TumblerBrain(tuning);
                ToState(TumblerState.Rest, At(3f));
                Run(1.55f, At(d));
                Assert.That(brain.State, Is.EqualTo(expected), "after rest at " + d);
            }
        }

        // ---------------------------------------------------------------- 브레스 피해

        [Test]
        public void Breath_Length_10mPerSecond_Holds5m()
        {
            foreach (var (t, length) in new[] { (0f, 0f), (0.1f, 1f), (0.25f, 2.5f), (0.5f, 5f), (1f, 5f), (-1f, 0f), (float.NaN, 0f) })
                Assert.That(tuning.BreathLength(t), Is.EqualTo(length).Within(1e-4f), "t " + t);
        }

        [Test]
        public void Breath_RetriesInvulnerableAndMiss_AppliesOnce_SameId_NewIdNextBreath()
        {
            foreach (var r in new[] { DamageResult.Invalid, DamageResult.IgnoredInvulnerable, DamageResult.IgnoredDisabled, DamageResult.Applied }) attack.Results.Enqueue(r);
            ToState(TumblerState.Rest, At(3f));
            Assert.That(attack.Calls.Count, Is.EqualTo(4), "stops after the applied hit");
            Assert.That(attack.Calls.Select(c => c.id).Distinct().Count(), Is.EqualTo(1));
            Assert.That(brain.HitsLanded, Is.EqualTo(1));
            int first = attack.Calls[0].id;
            attack.Calls.Clear();
            attack.Default = DamageResult.IgnoredDuplicate;
            ToState(TumblerState.Blow, At(3f));
            ToState(TumblerState.Rest, At(3f));
            Assert.That(attack.Calls.Count, Is.EqualTo(1), "duplicate ends the round");
            Assert.That(attack.Calls[0].id, Is.Not.EqualTo(first));
        }

        [Test]
        public void LargeDt_CarriesWindup_JudgesOncePerFrame_AtMaxLength_BadDtIsSafe()
        {
            ToState(TumblerState.Windup, At(3f));
            brain.Tick(0.85f, At(3f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Blow));
            Assert.That(attack.Calls.Count, Is.EqualTo(1));
            Assert.That(attack.Calls[0].length, Is.EqualTo(2.5f).Within(0.01f), "0.25 s of leftover windup time");

            brain = new TumblerBrain(tuning);
            attack.Calls.Clear();
            ToState(TumblerState.Windup, At(3f));
            brain.Tick(5f, At(3f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Rest));
            Assert.That(attack.Calls.Count, Is.EqualTo(1), "no retroactive rounds");
            Assert.That(attack.Calls[0].length, Is.EqualTo(5f).Within(1e-4f));

            brain = new TumblerBrain(tuning);
            attack.Calls.Clear();
            ToState(TumblerState.Blow, At(3f));
            float before = brain.StateTime;
            foreach (float bad in new[] { -1f, 0f, float.NaN, float.PositiveInfinity }) brain.Tick(bad, At(3f), attack);
            Assert.That(brain.StateTime, Is.EqualTo(before));
            brain.Tick(Dt, At(float.NaN), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Blow));
        }

        [Test]
        public void Hit_CancelsWindupAndBreath_RestartsStun_DeathWins_NoDamageAfterwards()
        {
            foreach (var state in new[] { TumblerState.Idle, TumblerState.Hop, TumblerState.Turn, TumblerState.Windup, TumblerState.Blow, TumblerState.Rest })
            {
                brain = new TumblerBrain(tuning);
                if (state != TumblerState.Idle) ToState(state, state == TumblerState.Hop ? At(9f) : At(3f, state == TumblerState.Turn ? 90f : 0f));
                attack.Calls.Clear();
                brain.OnDamaged(DamageResult.IgnoredInvulnerable);
                Assert.That(brain.State, Is.EqualTo(state), "ignored damage changes nothing");
                brain.OnDamaged(DamageResult.Applied);
                Assert.That(brain.State, Is.EqualTo(TumblerState.Hit), "from " + state);
                Run(0.3f, At(3f));
                brain.OnDamaged(DamageResult.Applied);
                Run(0.35f, At(3f));
                Assert.That(brain.State, Is.EqualTo(TumblerState.Hit), "second hit restarts the 0.4 s stun");
                Assert.That(attack.Calls, Is.Empty);
                Run(0.1f, At(3f, 90f));
                Assert.That(brain.State, Is.EqualTo(TumblerState.Turn));
            }
            ToState(TumblerState.Blow, At(3f));
            brain.OnDamaged(DamageResult.Killed);
            attack.Calls.Clear();
            Run(2f, At(3f));
            brain.OnDamaged(DamageResult.Applied);
            brain.Cancel("disabled");
            Assert.That(brain.State, Is.EqualTo(TumblerState.Dead));
            Assert.That(attack.Calls, Is.Empty);
        }

        [Test]
        public void Inactive_CancelsAttack_ToIdle_DoesNotResume_ReentrantCancelDuringHitIsSafe()
        {
            foreach (var state in new[] { TumblerState.Windup, TumblerState.Blow })
            {
                brain = new TumblerBrain(tuning);
                ToState(state, At(3f));
                attack.Calls.Clear();
                Run(1f, At(3f, active: false));
                Assert.That(brain.State, Is.EqualTo(TumblerState.Idle));
                Assert.That(attack.Calls, Is.Empty);
                brain.Tick(Dt, At(3f, 90f), attack);
                Assert.That(brain.State, Is.EqualTo(TumblerState.Turn), "starts over");
            }
            brain = new TumblerBrain(tuning);
            ToState(TumblerState.Windup, At(3f));
            attack.OnCall = () => brain.OnDamaged(DamageResult.Applied);
            brain.Tick(5f, At(3f), attack);
            Assert.That(brain.State, Is.EqualTo(TumblerState.Hit), "a cancel inside the damage call is not overwritten by the breath end");
        }

        [Test]
        public void Cone3D_Bounds_PointBlank_HighBehind_InvalidInput()
        {
            Vector3 o = new(1f, 0.85f, 2f);
            Vector3 P(float angle, float dist, float roll = 0f) => o + Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(0f, angle, 0f) * Vector3.forward * dist;
            bool In(Vector3 p, float len = 5f) => CombatMath.InCone3D(o, Vector3.forward, p, len, 20f);
            Assert.That(In(P(0f, 5f)));
            Assert.That(In(P(0f, 5.01f)), Is.False);
            foreach (float roll in new[] { 0f, 90f, 180f, 270f })
            {
                Assert.That(In(P(19.9f, 4f, roll)), "inside at roll " + roll);
                Assert.That(In(P(20.2f, 4f, roll)), Is.False, "outside at roll " + roll);
            }
            Assert.That(In(o), "touching the origin");
            Assert.That(In(o + new Vector3(0.03f, 0f, 0.2f)), "point blank in front of the mouth");
            Assert.That(In(o + Vector3.back), Is.False);
            Assert.That(In(o + new Vector3(0f, 1.2f, 2f)), Is.False, "jumping or standing high");
            Assert.That(In(o, 0f), Is.False);
            Assert.That(In(P(0f, 1f), float.NaN), Is.False);
            Assert.That(In(new Vector3(float.NaN, 0f, 0f)), Is.False);
            Assert.That(CombatMath.InCone3D(o, Vector3.zero, P(0f, 1f), 5f, 20f), Is.False);
        }

        // ---------------------------------------------------------------- 이동·연출·프리팹

        [Test]
        public void HopTravel_08mPerHop_OnlyInAir_FrameRateIndependent()
        {
            Assert.That(tuning.HopTravel(0.08f), Is.EqualTo(0f).Within(1e-5f), "crouch");
            Assert.That(tuning.HopTravel(0.25f), Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(tuning.HopTravel(0.42f), Is.EqualTo(0.8f).Within(1e-4f));
            Assert.That(tuning.HopTravel(0.49f), Is.EqualTo(0.8f).Within(1e-4f), "land");
            Assert.That(tuning.HopTravel(5f), Is.EqualTo(8f).Within(1e-3f), "1.6 m/s average");
        }

        [Test]
        public void Visual_PosesMatchSpec_NoGroundPenetration()
        {
            TumblerVisual.Pose At(TumblerState s, float t, Vector2 push = default) => TumblerVisual.Evaluate(s, t, tuning, push);
            Assert.That(At(TumblerState.Idle, 0.4f).tilt.x, Is.EqualTo(10f).Within(0.01f));
            Assert.That(At(TumblerState.Hop, 0.08f).tall, Is.EqualTo(0.9f).Within(0.01f));
            Assert.That(At(TumblerState.Hop, 0.25f).hop, Is.EqualTo(0.3f).Within(0.01f));
            Assert.That(At(TumblerState.Hop, 0.42f).hop, Is.EqualTo(0f).Within(0.01f));
            Assert.That(At(TumblerState.Windup, 0.6f).tall, Is.EqualTo(1.1f).Within(1e-3f));
            Assert.That(At(TumblerState.Windup, 0.6f).tilt.y, Is.EqualTo(-5f).Within(1e-3f));
            Assert.That(At(TumblerState.Blow, 1f).tall, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(At(TumblerState.Blow, 0.5f).tilt.y, Is.EqualTo(10f));
            Assert.That(At(TumblerState.Rest, 0.15f).tall, Is.EqualTo(0.92f).Within(1e-3f));
            Assert.That(At(TumblerState.Rest, 1.5f).tall, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(At(TumblerState.Hit, 0.1f, Vector2.right).tilt.x, Is.EqualTo(30f).Within(0.01f));
            Assert.That(At(TumblerState.Hit, 0.4f, Vector2.right).tilt.magnitude, Is.EqualTo(0f).Within(0.01f));
            Assert.That(At(TumblerState.Dead, 1f, Vector2.left).tilt.x, Is.EqualTo(-90f).Within(0.01f));
            Assert.That(TumblerVisual.GroundLift(0f), Is.EqualTo(0f));
            Assert.That(TumblerVisual.GroundLift(90f), Is.EqualTo(0.333f).Within(0.01f), "lies on its side on the ground");
        }

        [Test]
        public void Prefab_Structure_TuningValues_ParticlesMatchJudgement()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TumblerBuilder.PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.layer, Is.EqualTo(LayerMask.NameToLayer("Enemy")));
            var colliders = prefab.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders.Length, Is.EqualTo(1));
            Assert.That(colliders[0], Is.InstanceOf<CharacterController>());
            Assert.That(prefab.GetComponent<EnemyDeathFade>(), Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<LockOn.LockOnTarget>(true), Is.Null);
            Assert.That(prefab.GetComponentInChildren<Animator>(true), Is.Null);
            Assert.That(prefab.transform.Find("Visual/Model/MouthMarker").localPosition, Is.EqualTo(TumblerBuilder.MouthPosition));
            Assert.That(prefab.transform.Find("BreathEmitter"), Is.Not.Null, "emitter is not under the tilting visual");
            var bounds = prefab.GetComponentInChildren<MeshRenderer>(true).bounds;
            Assert.That(bounds.size.y, Is.EqualTo(1f).Within(0.02f), "source size kept");
            Assert.That(bounds.min.y, Is.EqualTo(0f).Within(0.01f));

            var t = prefab.GetComponent<TumblerController>().Tuning;
            Assert.That((t.maxHealth, t.damage), Is.EqualTo((40, 10)));
            Assert.That(new[] { t.detectRange, t.loseRange, t.attackStartRange, t.turnSpeed, t.windup, t.breathDuration, t.breathReach, t.breathSpeed, t.breathHalfAngle, t.rest, t.hitStun, t.deathDuration, t.fadeDuration },
                Is.EqualTo(new[] { 10f, 14f, 4f, 180f, 0.6f, 1f, 5f, 10f, 20f, 1.5f, 0.4f, 1f, 0.8f }));
            var ps = prefab.GetComponentInChildren<TumblerBreathVfx>(true).Bubbles;
            var main = ps.main;
            Assert.That(main.loop || main.playOnAwake || ps.collision.enabled, Is.False);
            Assert.That(main.duration, Is.EqualTo(t.breathDuration));
            Assert.That(main.startSpeed.constant * main.startLifetime.constant, Is.EqualTo(t.breathReach).Within(1e-3f));
            Assert.That(ps.shape.angle, Is.EqualTo(t.breathHalfAngle));
            Assert.That(main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(ps.subEmitters.subEmittersCount, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- 혼합 조우

        ForestEncounter Encounter(int count, out List<StubEnemy> enemies, out System.Func<int> cleared)
        {
            var root = new GameObject("enc");
            garbage.Add(root);
            enemies = new List<StubEnemy>();
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("e" + i);
                go.transform.SetParent(root.transform);
                enemies.Add(go.AddComponent<StubEnemy>());
            }
            var enc = root.AddComponent<ForestEncounter>();
            enc.Configure("test", null, null, enemies.Cast<EncounterEnemy>().ToList());
            int n = 0;
            enc.Cleared += _ => n++;
            cleared = () => n;
            return enc;
        }

        [Test]
        public void Encounter_ClearsOnce_WhenAllDefeated_CountsEachOnce_EvenAfterDestroy()
        {
            var enc = Encounter(3, out var e, out var cleared);
            Assert.That(enc.Activate(null));
            Assert.That(enc.Activate(null), Is.False);
            e[0].Defeat();
            e[0].Defeat();
            Assert.That(enc.DefeatedCount, Is.EqualTo(1));
            Object.DestroyImmediate(e[0].gameObject); // 페이드 뒤 제거: 기록은 남는다
            e[1].Defeat();
            Assert.That(cleared(), Is.EqualTo(0));
            e[2].Defeat();
            Assert.That((cleared(), enc.IsCleared, enc.DefeatedCount), Is.EqualTo((1, true, 3)));
        }

        [Test]
        public void Encounter_DisableOrAbnormalRemoval_IsNotADefeat_NoClear()
        {
            var enc = Encounter(2, out var e, out var cleared);
            enc.Activate(null);
            e[0].gameObject.SetActive(false);
            Assert.That(enc.DefeatedCount, Is.EqualTo(0));
            Object.DestroyImmediate(e[0].gameObject);
            e[1].Defeat();
            Assert.That((cleared(), enc.IsCleared, enc.DefeatedCount), Is.EqualTo((0, false, 1)), "a vanished enemy gives no clear or reward");
        }
    }
}
