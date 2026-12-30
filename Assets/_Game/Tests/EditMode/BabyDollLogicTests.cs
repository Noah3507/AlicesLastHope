using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Editor;
using AlicesLastHope.Enemies;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>Step 10 아기 인형: 순수 상태 기계·거리 규칙·데이터·에셋 구성(요청서 12.A).</summary>
    public sealed class BabyDollLogicTests
    {
        const float Frame = 1f / 60f;
        static BabyDollTuning Asset => AssetDatabase.LoadAssetAtPath<BabyDollTuning>(BabyDollBuilder.TuningPath);

        sealed class FakeAttack : IBabyDollAttack
        {
            public readonly List<(int swing, int id, float time)> calls = new();
            public System.Func<int, DamageResult> result = _ => DamageResult.Applied;
            public BabyDollBrain brain;
            public DamageResult TrySwingHit(int swingIndex, int attackId)
            {
                calls.Add((swingIndex, attackId, brain != null ? brain.StateTime : 0f));
                return result(calls.Count - 1);
            }
        }

        static BabyDollTuning NewTuning() => ScriptableObject.CreateInstance<BabyDollTuning>();

        static BabyDollSense Near(float center = 1.2f, bool reach = true) => new BabyDollSense
        {
            active = true, targetValid = true, centerDistance = center, height = 0f, lineOfSight = true, grounded = true, inReach = reach,
        };

        static void Run(BabyDollBrain b, float seconds, BabyDollSense s, IBabyDollAttack a, float dt = Frame)
        {
            for (float t = 0f; t < seconds - 1e-6f; t += dt) b.Tick(dt, s, a);
        }

        /// <summary>state가 될 때까지 프레임을 돌리고 걸린 시간을 돌려준다.</summary>
        static float Until(BabyDollBrain b, BabyDollState state, BabyDollSense s, IBabyDollAttack a, float max = 3f)
        {
            float t = 0f;
            while (b.State != state)
            {
                b.Tick(Frame, s, a);
                t += Frame;
                if (t > max) Assert.Fail($"timeout waiting for {state} (now {b.State})");
            }
            return t;
        }

        static BabyDollBrain InWindup(BabyDollTuning t, FakeAttack a)
        {
            var b = new BabyDollBrain(t);
            a.brain = b;
            b.Tick(Frame, Near(), a); // Idle → Chase
            b.Tick(Frame, Near(), a); // Chase → Windup
            Assert.That(b.State, Is.EqualTo(BabyDollState.Windup));
            return b;
        }

        // ---------------------------------------------------------------- data

        [Test]
        public void TuningAsset_MatchesSpec1208()
        {
            var t = Asset;
            Assert.That(t, Is.Not.Null, "tuning asset exists");
            Assert.That(t.maxHealth, Is.EqualTo(40));
            Assert.That((t.detectRange, t.loseRange, t.moveSpeed, t.attackStartDistance), Is.EqualTo((6f, 10f, 2.2f, 1.5f)), "Step 16 candidate E1: chase 3 -> 2.2");
            Assert.That(t.turnSpeed, Is.EqualTo(360f));
            Assert.That(t.knockbackScale, Is.EqualTo(1f));
            Assert.That((t.windup, t.swingCount, t.swingDuration, t.recover, t.hitStun), Is.EqualTo((0.65f, 3, 0.35f, 1f, 0.35f)));
            Assert.That((t.attackRange, t.attackHalfAngle * 2f, t.damage), Is.EqualTo((1.2f, 120f, 15)));
            Assert.That(t.swingSuperArmor, Is.False, "D2 default: swing is interrupted by hits");
            Assert.That(t.AttackDuration, Is.EqualTo(1.05f).Within(1e-4f));
        }

        /// <summary>Step 20 거대 아기 인형 후보 수치(요청서 3장). 사용자 확인 없이 바뀌면 실패한다.</summary>
        [Test]
        public void GiantTuningAsset_MatchesTheStep20Candidate()
        {
            var g = AssetDatabase.LoadAssetAtPath<BabyDollTuning>(BabyDollBuilder.GiantTuningPath);
            Assert.That(g, Is.Not.Null);
            Assert.That((g.kind, Asset.kind), Is.EqualTo((BabyDollKind.Giant, BabyDollKind.Normal)));
            Assert.That((g.maxHealth, g.damage), Is.EqualTo((120, 20)));
            Assert.That((g.moveSpeed, g.turnSpeed, g.chaseCycle), Is.EqualTo((1.8f, 240f, 1.75f)));
            Assert.That((g.detectRange, g.loseRange, g.attackStartDistance, g.attackRange), Is.EqualTo((6f, 10f, 1.7f, 1.3f)));
            Assert.That((g.windup, g.swingDuration, g.swingCount, g.recover, g.hitStun), Is.EqualTo((0.8f, 0.35f, 3, 1.2f, 0.35f)));
            Assert.That((g.knockbackScale, g.occlusionOriginHeight, g.swingSuperArmor), Is.EqualTo((0.3f, 0.87f, true)));
        }

        /// <summary>보이는 키는 루트가 아니라 Visual만 조정하고, 충돌체와 조준 높이는 크기에 맞춘 값이다.</summary>
        [TestCase(BabyDollBuilder.PrefabPath, 0.825f, 0.15f, 0.79f, 0.45f)]
        [TestCase(BabyDollBuilder.GiantPrefabPath, 1.60f, 0.29f, 1.52f, 0.85f)]
        public void PrefabSize_VisibleHeightBodyAndAim(string path, float visible, float radius, float height, float aim)
        {
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            try
            {
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.one), "root scale stays 1");
                var visual = go.transform.Find("Visual");
                var (feet, top) = BabyDollBuilder.MeasureIdle(visual.gameObject);
                float ground = visual.localPosition.y + feet;
                TestContext.WriteLine($"{go.name}: visual scale {visual.localScale.y:F3}, height {top - feet:F3} m, feet {ground * 100f:F2} cm from the root");
                Assert.That(top - feet, Is.EqualTo(visible).Within(0.03f));
                Assert.That(ground, Is.EqualTo(-BabyDollBuilder.SkinWidth).Within(0.005f), "feet on the floor while the body rests one skin width above it");
                var cc = go.GetComponent<CharacterController>();
                Assert.That((cc.radius, cc.height, cc.center.y, cc.stepOffset), Is.EqualTo((radius, height, height * 0.5f, 0.25f)));
                Assert.That(go.GetComponent<EnemyHealth>().AimPoint.y - go.transform.position.y, Is.EqualTo(aim).Within(1e-4f));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void GiantZoneKey_IsFreeInTheEditor()
        {
            var shortcuts = UnityEditor.ShortcutManagement.ShortcutManager.instance;
            var code = (KeyCode)System.Enum.Parse(typeof(KeyCode), AlicesLastHope.Dev.DevBabyDollTools.GiantZoneKey.ToString());
            Assert.That(shortcuts.GetAvailableShortcutIds().Where(id => shortcuts.GetShortcutBinding(id).keyCombinationSequence
                .Any(k => k.action && k.shift && !k.alt && k.keyCode == code)), Is.Empty);
        }

        [Test]
        public void ClipSegments_MatchImportedClips_StartAtZero_AndHitWindowsMapToContactFrames()
        {
            var t = Asset;
            // 원본 클립 길이와 구간 끝이 맞는다(실측 Swing 1.067s, Windup·Recover 0.4s, Idle 9.933s, Chase 4.033s).
            Assert.That(BabyDollImport.LoadClip("Swing").length, Is.EqualTo(t.swingClip.clipEnd).Within(0.01f));
            Assert.That(BabyDollImport.LoadClip("Windup").length, Is.EqualTo(t.windupClip.clipEnd).Within(0.01f));
            Assert.That(BabyDollImport.LoadClip("Recover").length, Is.EqualTo(t.recoverClip.clipEnd).Within(0.01f));
            Assert.That(BabyDollImport.LoadClip("Chase").length, Is.EqualTo(t.chase.clipEnd).Within(0.01f));
            Assert.That(BabyDollImport.LoadClip("Hit").length, Is.GreaterThanOrEqualTo(t.hitClip.clipEnd));
            Assert.That(BabyDollImport.LoadClip("Death").length, Is.GreaterThanOrEqualTo(t.deathClip.clipEnd));
            // Step 9 오프셋 오류 재발 방지: 공격·예고·멈칫·피격 구간은 0에서 시작(사망만 쓰러지기 시작 0.55s부터, offset = clipTime / 배속).
            foreach (var seg in new[] { t.windupClip, t.swingClip, t.recoverClip, t.hitClip, t.idle, t.chase }) Assert.That(seg.clipStart, Is.EqualTo(0f));
            Assert.That(t.WindupSpeed, Is.EqualTo(1f).Within(0.01f), "the 0.4 s raise plays at its own pace, then the raised pose holds until the swing");
            Assert.That(t.windupClip.clipEnd / t.WindupSpeed, Is.LessThan(t.windup), "the raise is complete before the swing");
            Assert.That(t.SwingSpeed, Is.EqualTo(1.067f / 1.05f).Within(0.01f));
            for (int i = 0; i < 3; i++)
            {
                var w = t.HitWindow(i);
                Assert.That(w.x, Is.GreaterThan(0f).And.LessThan(w.y), $"swing {i + 1} window ordered");
                Assert.That(w.y, Is.LessThanOrEqualTo(t.swingDuration), $"swing {i + 1} window inside its 0.35s");
                // 논리 타격 시각 → 클립 시각: (local + i × 0.35) × 배속 + 구간 시작 = 실측 접촉 프레임
                float clipStart = (w.x + i * t.swingDuration) * t.SwingSpeed + t.swingClip.clipStart;
                float clipEnd = (w.y + i * t.swingDuration) * t.SwingSpeed + t.swingClip.clipStart;
                Assert.That(clipStart, Is.EqualTo(t.swingClipContacts[i].x).Within(1f / 60f), $"swing {i + 1} contact start");
                Assert.That(clipEnd, Is.EqualTo(t.swingClipContacts[i].y).Within(1f / 60f), $"swing {i + 1} contact end");
            }
            Assert.That(new BabyClipSegment(0f, 1f, 0f).SpeedFor(0f), Is.EqualTo(1f), "zero duration never yields speed 0/inf");
            Assert.That(new BabyClipSegment(1f, 1f, 0f).SpeedFor(0.5f), Is.EqualTo(1f), "empty segment never yields speed 0");
        }

        [Test]
        public void Assets_PrefabControllerAndAvatar_AreWired()
        {
            int enemy = LayerMask.NameToLayer("Enemy");
            Assert.That(enemy, Is.EqualTo(8), "D5: Enemy user layer in slot 8");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BabyDollBuilder.PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == enemy), "all prefab objects on Enemy layer");
            Assert.That(prefab.GetComponent<EnemyHealth>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BabyDollController>().Tuning, Is.EqualTo(Asset));
            Assert.That(prefab.GetComponentInChildren<AlicesLastHope.LockOn.LockOnTarget>(true), Is.Null, "no LockOnTarget on the baby");
            var cc = prefab.GetComponent<CharacterController>();
            Assert.That((cc.radius, cc.height, cc.center.y), Is.EqualTo((BabyDollBuilder.BodyRadius, BabyDollBuilder.BodyHeight, BabyDollBuilder.BodyHeight * 0.5f)));
            Assert.That(prefab.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(1), "only the root CharacterController collides");
            var animator = prefab.GetComponentInChildren<Animator>();
            Assert.That(animator.applyRootMotion, Is.False);
            Assert.That(animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman, "model humanoid avatar");
            var ctrl = (AnimatorController)animator.runtimeAnimatorController;
            Assert.That(ctrl.parameters.Any(p => p.name == BabyDollAnimatorDriver.SpeedParam && p.type == AnimatorControllerParameterType.Float));
            var states = ctrl.layers[0].stateMachine.states.Select(s => s.state).ToDictionary(s => s.name);
            foreach (var n in new[] { "Idle", "Chase", "Windup", "Swing", "Recover", "Hit", "Death" })
            {
                Assert.That(states.ContainsKey(n), n);
                Assert.That(states[n].motion, Is.EqualTo(BabyDollImport.LoadClip(n)), n + " motion");
                Assert.That(states[n].speedParameterActive && states[n].speedParameter == BabyDollAnimatorDriver.SpeedParam, n + " speed param");
            }
            Assert.That(states["Recover"].transitions.Single().destinationState, Is.EqualTo(states["Idle"]));
            foreach (var n in BabyDollImport.ClipNames)
            {
                var clip = BabyDollImport.LoadClip(n);
                Assert.That(clip != null && clip.humanMotion, n + " imported as humanoid clip");
            }
            Assert.That(BabyDollImport.LoadClip("Idle").isLooping && BabyDollImport.LoadClip("Chase").isLooping);
            Assert.That(BabyDollImport.LoadClip("Swing").isLooping, Is.False);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BabyDollImport.MaterialPath);
            Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            Assert.That(mat.GetTexture("_BaseMap"), Is.Not.Null);
            Assert.That(mat.GetTexture("_BumpMap"), Is.Not.Null);
            Assert.That(mat.GetTexture("_MetallicGlossMap"), Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial, Is.EqualTo(mat));
        }

        [Test]
        public void CameraDeoccluder_DoesNotCollideWithEnemyLayer_AndPlayerAttackMaskIncludesIt()
        {
            int bit = 1 << LayerMask.NameToLayer("Enemy");
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.CameraRigPrefabPath);
            bool found = false;
            foreach (var c in rig.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var p = new SerializedObject(c).FindProperty("CollideAgainst");
                if (p == null) continue;
                found = true;
                Assert.That(p.intValue & bit, Is.EqualTo(0), "camera pull-in ignores the Enemy layer");
            }
            Assert.That(found, "camera rig has a deoccluder");
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath);
            var mask = new SerializedObject(player.GetComponent<PlayerCombat>()).FindProperty("targetMask").intValue;
            Assert.That(mask & bit, Is.Not.EqualTo(0), "player attack can hit the Enemy layer");
        }

        // ---------------------------------------------------------------- distance math (D1)

        [Test]
        public void Distances_CenterStartAndSurfaceReach_Boundaries()
        {
            Vector3 a = Vector3.zero;
            Assert.That(CombatMath.HorizontalDistance(a, new Vector3(3f, 5f, 4f)), Is.EqualTo(5f).Within(1e-5f), "height ignored");
            Assert.That(CombatMath.SurfaceDistance(a, 0.2f, new Vector3(1.5f, 0f, 0f), 0.25f), Is.EqualTo(1.05f).Within(1e-5f));
            Assert.That(CombatMath.SurfaceDistance(a, 0.2f, new Vector3(0.3f, 0f, 0f), 0.25f), Is.EqualTo(0f), "overlap clamps to 0");
            bool Reach(Vector3 p) => CombatMath.InMeleeReach(a, Vector3.forward, 0.2f, p, 0.25f, 1.2f, 60f, -0.5f, 1f);
            Assert.That(Reach(new Vector3(0f, 0f, 1.5f)), "1.5m attack start is inside the 1.2m surface reach");
            Assert.That(Reach(new Vector3(0f, 0f, 1.65f)), "exact boundary surface 1.2m");
            Assert.That(Reach(new Vector3(0f, 0f, 1.67f)), Is.False, "just outside");
            Assert.That(Reach(Quaternion.Euler(0f, 59.5f, 0f) * Vector3.forward), "inside ±60°");
            Assert.That(Reach(Quaternion.Euler(0f, -61f, 0f) * Vector3.forward), Is.False, "outside ±60°");
            Assert.That(Reach(new Vector3(0f, 1f, 1f)), "height +1.0 included");
            Assert.That(Reach(new Vector3(0f, 1.05f, 1f)), Is.False, "height above band");
            Assert.That(Reach(new Vector3(0f, -0.5f, 1f)), "height -0.5 included");
            Assert.That(Reach(new Vector3(0f, -0.55f, 1f)), Is.False, "height below band");
            Assert.That(Reach(new Vector3(0f, 0f, 0f)), "overlapping centers count regardless of angle");
        }

        // ---------------------------------------------------------------- FSM

        [Test]
        public void Detect_Lose_Hysteresis_HeightAndInvalidTarget()
        {
            var t = NewTuning();
            var b = new BabyDollBrain(t);
            var s = Near(6.05f);
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle), "6.05m not detected");
            s.centerDistance = 6f; s.height = 2.1f;
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle), "height difference beyond 2m not detected");
            s.height = 0f;
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Chase), "6m detected");
            s.centerDistance = 9.9f;
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Chase), "keeps chasing inside 10m (hysteresis)");
            s.centerDistance = 10.1f;
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle), "lost beyond 10m");
            s.centerDistance = 3f;
            b.Tick(Frame, s, null);
            s.targetValid = false;
            b.Tick(Frame, s, null);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle), "invalid target");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void NormalAttack_Windup_ThreeSwings035_Recover_OneAttackIdPerSwing_FacingLockedFromSwing()
        {
            var t = NewTuning();
            var a = new FakeAttack { result = _ => DamageResult.IgnoredInvulnerable };
            var b = InWindup(t, a);
            Assert.That(b.TurnsToTarget, "turns during windup (D3)");
            Assert.That(Until(b, BabyDollState.Swing, Near(), a), Is.EqualTo(t.windup).Within(Frame + 1e-4f), "swing starts when the windup ends");
            Assert.That(b.TurnsToTarget, Is.False, "facing locked at first swing (D3)");
            var ids = new HashSet<int>();
            float swingTime = 0f;
            while (b.State == BabyDollState.Swing)
            {
                ids.Add(b.CurrentAttackId);
                b.Tick(Frame, Near(), a);
                swingTime += Frame;
                Assert.That(b.TurnsToTarget, Is.False);
                Assert.That(swingTime, Is.LessThan(2f));
            }
            Assert.That(b.State, Is.EqualTo(BabyDollState.Recover));
            Assert.That(swingTime, Is.EqualTo(1.05f).Within(Frame + 1e-4f), "3 × 0.35s");
            Assert.That(ids.Count, Is.EqualTo(3), "a new attack id per swing");
            Assert.That(b.SwingsStarted, Is.EqualTo(3));
            Assert.That(a.calls.Select(c => c.swing).Distinct(), Is.EqualTo(new[] { 0, 1, 2 }), "each swing tried inside its window");
            foreach (var c in a.calls)
            {
                var w = t.HitWindow(c.swing);
                Assert.That(c.time, Is.InRange(w.x - Frame, w.y + Frame), "attempt inside the window");
            }
            Assert.That(Until(b, BabyDollState.Chase, Near(), a), Is.EqualTo(t.recover).Within(Frame + 1e-4f), "recover → chase (re-evaluated)");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void AppliedHit_ResolvesSwing_NoRepeat_InvulnerableRetriesOnlyInsideWindow()
        {
            var t = NewTuning();
            var a = new FakeAttack();
            var b = InWindup(t, a);
            Run(b, t.windup, Near(), a);
            Run(b, 0.35f - Frame, Near(), a);
            Assert.That(a.calls.Count(c => c.swing == 0), Is.EqualTo(1), "applied once per swing");

            var t2 = NewTuning();
            var a2 = new FakeAttack { result = _ => DamageResult.IgnoredInvulnerable };
            var b2 = InWindup(t2, a2);
            Run(b2, t2.windup, Near(), a2);
            Run(b2, 0.35f - Frame, Near(), a2);
            var w = t2.HitWindow(0);
            int expected = Mathf.RoundToInt((w.y - w.x) / Frame);
            Assert.That(a2.calls.Count(c => c.swing == 0), Is.InRange(expected - 1, expected + 2), "invulnerable: retried every frame of the window only");
            Object.DestroyImmediate(t); Object.DestroyImmediate(t2);
        }

        [Test]
        public void TargetLeaves_RemainingSwingsCancelled_ImmediateRecover()
        {
            var t = NewTuning();
            var a = new FakeAttack();
            var b = InWindup(t, a);
            Run(b, t.windup, Near(), a);
            Run(b, 0.35f - Frame, Near(), a);
            var gone = Near(1.9f, reach: false);
            b.Tick(Frame, gone, a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Recover), "out of reach at the first swing boundary");
            Assert.That(b.LastReason, Is.EqualTo("target left"));
            int calls = a.calls.Count;
            Run(b, 0.5f, gone, a);
            Assert.That(a.calls.Count, Is.EqualTo(calls), "no remaining swing executes");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void Hit_CancelsWindupAndSwing_ReHitResetsTimer_KilledWins_SuperArmorOption()
        {
            var t = NewTuning();
            var a = new FakeAttack();
            var b = InWindup(t, a);
            Run(b, 0.2f, Near(), a);
            b.OnDamaged(DamageResult.Applied);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Hit), "windup cancelled");
            Run(b, 0.15f, Near(), a);
            b.OnDamaged(DamageResult.Applied);
            Assert.That(b.StateTime, Is.EqualTo(0f), "re-hit resets the stun");
            Assert.That(Until(b, BabyDollState.Chase, Near(), a), Is.EqualTo(t.hitStun).Within(Frame + 1e-4f), "full stun again, then chase");
            Assert.That(a.calls, Is.Empty, "cancelled windup never swings");

            b.Tick(Frame, Near(), a); // → Windup
            Run(b, t.windup + 0.1f, Near(), a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Swing));
            int id = b.CurrentAttackId;
            b.OnDamaged(DamageResult.Applied);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Hit), "swing cancelled (D2 default)");
            Assert.That(b.CurrentAttackId, Is.Not.EqualTo(id));
            int calls = a.calls.Count;
            Run(b, 0.15f, Near(), a);
            Assert.That(a.calls.Count, Is.EqualTo(calls), "cancelled swing window never fires later");

            b.OnDamaged(DamageResult.IgnoredInvulnerable);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Hit), "non-applied results change nothing");
            b.OnDamaged(DamageResult.Killed);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Dead));
            b.OnDamaged(DamageResult.Applied);
            Run(b, 1f, Near(), a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Dead), "dead is final");
            Assert.That(a.calls.Count, Is.EqualTo(calls));

            t.swingSuperArmor = true;
            var a2 = new FakeAttack();
            var b2 = InWindup(t, a2);
            Run(b2, t.windup + 0.05f, Near(), a2);
            b2.OnDamaged(DamageResult.Applied);
            Assert.That(b2.State, Is.EqualTo(BabyDollState.Swing), "super armor keeps the swing");
            b2.OnDamaged(DamageResult.Killed);
            Assert.That(b2.State, Is.EqualTo(BabyDollState.Dead), "death still wins over super armor");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void LargeDt_ConsumesWindowsAndBoundariesInOrder_OncePerSwing()
        {
            var t = NewTuning();
            var a = new FakeAttack { result = _ => DamageResult.IgnoredInvulnerable };
            var b = InWindup(t, a);
            b.Tick(2.0f, Near(), a); // 예고 + 휘두르기 1.05 + 멈칫 일부를 한 번에
            Assert.That(b.State, Is.EqualTo(BabyDollState.Recover));
            Assert.That(b.StateTime, Is.EqualTo(2.0f - t.windup - 1.05f).Within(1e-3f), "leftover time carried into recover");
            Assert.That(a.calls.Select(c => c.swing), Is.EqualTo(new[] { 0, 1, 2 }), "each skipped window judged once, in order");

            var a2 = new FakeAttack();
            var b2 = InWindup(t, a2);
            b2.Tick(t.windup, Near(), a2);
            var leftAfterFirst = Near(2f, reach: false);
            b2.Tick(0.9f, leftAfterFirst, a2);
            Assert.That(b2.State, Is.EqualTo(BabyDollState.Recover));
            Assert.That(a2.calls.Select(c => c.swing), Is.EqualTo(new[] { 0 }), "target out of reach at boundary: later swings never run, even inside one big dt");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void Activity_InactiveCancelsAttackAndStops_ResumesFromIdle()
        {
            var t = NewTuning();
            var a = new FakeAttack();
            var b = InWindup(t, a);
            Run(b, t.windup + 0.05f, Near(), a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Swing));
            var off = Near(); off.active = false;
            b.Tick(Frame, off, a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle));
            int calls = a.calls.Count;
            Run(b, 2f, off, a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Idle));
            Assert.That(a.calls.Count, Is.EqualTo(calls), "no attack while inactive");
            b.Tick(Frame, Near(), a);
            Assert.That(b.State, Is.EqualTo(BabyDollState.Chase), "resumes when active again");
            Object.DestroyImmediate(t);
        }

        [Test]
        public void StartAttack_RequiresLineOfSightHeightAndGround()
        {
            var t = NewTuning();
            var b = new BabyDollBrain(t);
            var s = Near();
            Assert.That(b.CanStartAttack(s));
            s.lineOfSight = false; Assert.That(b.CanStartAttack(s), Is.False, "wall between");
            s = Near(); s.height = 1.2f; Assert.That(b.CanStartAttack(s), Is.False, "target on a step above");
            s = Near(); s.height = -0.6f; Assert.That(b.CanStartAttack(s), Is.False, "target below");
            s = Near(); s.grounded = false; Assert.That(b.CanStartAttack(s), Is.False, "baby airborne");
            s = Near(1.51f); Assert.That(b.CanStartAttack(s), Is.False, "beyond 1.5m center distance");
            Object.DestroyImmediate(t);
        }
    }
}
