using System.IO;
using System.Linq;
using AlicesLastHope.Combat;
using AlicesLastHope.Editor;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AlicesLastHope.Tests.EditMode
{
    /// <summary>Step 9 전투 데이터·순수 규칙·자산 구성(요청서 17.1).</summary>
    public sealed class PlayerCombatLogicTests
    {
        const float Frame = 1f / 60f;
        static PlayerCombatTuning Tuning => AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>(PlayerPrototypeBuilder.CombatTuningPath);

        // ---------------------------------------------------------------- data

        [Test]
        public void TuningAsset_MatchesApprovedInitialValues()
        {
            var t = Tuning;
            Assert.That(t, Is.Not.Null, "combat tuning asset exists");
            Assert.That(t.attacks.Length, Is.EqualTo(3));
            float[] durations = { 0.68f, 0.64f, 0.74f }; // Step 16 P1
            int[] damage = { 10, 10, 20 };
            float[] advance = { 0.24f, 0.73f, 0.41f };
            for (int i = 0; i < 3; i++)
            {
                var a = t.Attack(i);
                Assert.That(a.duration, Is.EqualTo(durations[i]).Within(1e-4f), $"attack {i + 1} duration (Step 16 candidate P1)");
                Assert.That(a.damage, Is.EqualTo(damage[i]));
                Assert.That(a.advanceDistance, Is.EqualTo(advance[i]).Within(1e-4f));
                Assert.That(a.hitStart, Is.GreaterThanOrEqualTo(0f));
                Assert.That(a.hitEnd, Is.GreaterThan(a.hitStart));
                Assert.That(a.advanceStart + a.advanceDuration, Is.LessThanOrEqualTo(a.duration + 1e-4f));
                Assert.That(a.clipEnd, Is.GreaterThan(a.clipStart));
            }
            Assert.That(t.attacks.Sum(a => a.damage), Is.EqualTo(40), "10 + 10 + 20 = 40 (one combo defeats a 40 HP enemy)");
            CollectionAssert.AreEqual(new[] { 0.4f, 0.4f, 0.6f }, PlayerCombatTuning.OriginalSpecDurations, "1127 original kept for comparison");
            CollectionAssert.AreEqual(damage, PlayerCombatTuning.OriginalSpecDamage);
            Assert.That(t.comboWindow, Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That(t.comboRecovery, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(t.dodgeCancel, Is.EqualTo(DodgeCancelPolicy.Never), "no dodge while attacking (DD-156)");
            Assert.That(t.attacks.Select(a => (a.shakeAmplitude, a.shakeDuration)), Is.EqualTo(new[] { (0.04f, 0.10f), (0.055f, 0.10f), (0.075f, 0.20f) }));
            Assert.That(ScriptableObject.CreateInstance<PlayerCombatTuning>().dodgeCancel, Is.EqualTo(DodgeCancelPolicy.Never), "new assets start with the same rule");
            Assert.That(t.attackRange, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(t.attackHalfAngle, Is.EqualTo(45f).Within(1e-4f));
            Assert.That(t.attackHeightMin, Is.EqualTo(-0.3f).Within(1e-4f));
            Assert.That(t.attackHeightMax, Is.EqualTo(2.0f).Within(1e-4f));
            Assert.That(t.dodgeDistance, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(t.dodgeDuration, Is.EqualTo(0.42f).Within(1e-4f));
            Assert.That(t.dodgeInvulnerableStart, Is.EqualTo(0.05f).Within(1e-4f));
            Assert.That(t.dodgeInvulnerableEnd, Is.EqualTo(0.30f).Within(1e-4f));
            Assert.That(t.dodgeLanding, Is.EqualTo(0.20f).Within(1e-4f));
            Assert.That(t.dodgeGetUpRate, Is.EqualTo(1f).Within(1e-4f), "Step 16-3: get-up at the source rate (DD-161)");
            Assert.That(t.dodgeRecovery, Is.EqualTo(0.95f).Within(1e-4f), "kept for the fixed-time comparison");
            Assert.That(t.dodgeCooldown, Is.EqualTo(0.3f).Within(1e-4f));
            foreach (bool forward in new[] { true, false }) Assert.That(t.DodgeCycle(forward), Is.EqualTo(forward ? 2.27f : 2.32f).Within(1e-4f), "0.42 dodge + 0.20 landing + 1.35 / 1.40 get-up + 0.3 cooldown from the end of the get-up (D-4)");
            Assert.That(t.dodgeExitBlend, Is.EqualTo(0.20f).Within(1e-4f));
            Assert.That(t.comboRecoveryBlend, Is.InRange(0.2f, t.comboRecovery), "return-to-idle blend fits inside the recovery");
            // 일어나기 구간은 거의 선 자세(hips 0.88m 이상, 선 자세 0.917m)까지 쓰고 배속은 원본 그대로다(이전 ×2.5, 그 전 ×3.2).
            Assert.That((t.dodgeForwardGetUpEnd - t.dodgeForwardGetUpStart) / t.DodgeGetUpTime(true), Is.EqualTo(1f).Within(1e-4f));
            Assert.That((t.dodgeBackGetUpEnd - t.dodgeBackGetUpStart) / t.DodgeGetUpTime(false), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(t.dodgeForwardGetUpEnd, Is.GreaterThanOrEqualTo(2.5f));
            Assert.That(t.dodgeBackGetUpEnd, Is.GreaterThanOrEqualTo(2.55f));
            Assert.That(t.maxHealth, Is.EqualTo(100));
            Assert.That(t.hitInvulnerability, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(t.hitStun, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(t.knockbackDistance, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(t.knockbackDuration, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(t.healDemoAmount, Is.EqualTo(40));
            Assert.That(t.healApplyTime, Is.EqualTo(0.70f).Within(1e-4f));
        }

        [Test]
        public void AttackClipRanges_MapHitWindowsOntoAuthoredImpactFrames()
        {
            // 에셋 명세의 타격 구간(초): Attack_01 1.50~1.65, Attack_02 0.77~0.95, Attack_03 0.47~0.62. 논리 타격창의 클립 시각이 ±1프레임 안에서 겹쳐야 한다.
            (float start, float end)[] authored = { (1.50f, 1.65f), (0.77f, 0.95f), (0.47f, 0.62f) };
            string[] clips = { "ALC_Attack_01", "ALC_Attack_02", "ALC_Attack_03" };
            for (int i = 0; i < 3; i++)
            {
                var a = Tuning.Attack(i);
                float s = a.ClipTimeAt(a.hitStart), e = a.ClipTimeAt(a.hitEnd);
                TestContext.WriteLine($"{clips[i]}: logic hit {a.hitStart:F2}-{a.hitEnd:F2}s → clip {s:F3}-{e:F3}s at x{a.PlaybackSpeed:F2} (authored {authored[i].start:F2}-{authored[i].end:F2})");
                Assert.That(s, Is.EqualTo(authored[i].start).Within(Frame + 0.02f), clips[i] + " hit window start");
                Assert.That(e, Is.EqualTo(authored[i].end).Within(Frame + 0.02f), clips[i] + " hit window end");
                var clip = AliceCharacterImport.LoadInPlaceCombat(clips[i]);
                Assert.That(clip, Is.Not.Null);
                Assert.That(a.clipEnd, Is.LessThanOrEqualTo(clip.length + 1e-3f), "segment inside the clip");
            }
        }

        [Test]
        public void DodgeGetUp_AtSourceRate_TakesItsOwnSectionLengthPerDirection()
        {
            var t = Object.Instantiate(Tuning);
            try
            {
                var rebuilt = ScriptableObject.CreateInstance<PlayerCombatTuning>(); // 생성기가 에셋을 새로 만들 때 쓰는 값
                (float rate, float landing, DodgeCancelPolicy cancel) made = (rebuilt.dodgeGetUpRate, rebuilt.dodgeLanding, rebuilt.dodgeCancel);
                Object.DestroyImmediate(rebuilt);
                Assert.That(made, Is.EqualTo((t.dodgeGetUpRate, t.dodgeLanding, t.dodgeCancel)), "a rebuilt asset gets the approved values");
                Assert.That(t.DodgeGetUpTime(true), Is.EqualTo(1.35f).Within(1e-4f), "Dodge_F 1.15 -> 2.50 s");
                Assert.That(t.DodgeGetUpTime(false), Is.EqualTo(1.40f).Within(1e-4f), "Dodge_B 1.15 -> 2.55 s");
                Assert.That((t.DodgeRecoveryTotal(true), t.DodgeRecoveryTotal(false)), Is.EqualTo((0.20f + t.DodgeGetUpTime(true), 0.20f + t.DodgeGetUpTime(false))));
                Assert.That(t.DodgeCycle(false) - t.DodgeCycle(true), Is.EqualTo(0.05f).Within(1e-4f), "the cooldown follows each direction's own get-up");
                t.dodgeGetUpRate = 0f;
                Assert.That((t.DodgeGetUpTime(true), t.DodgeGetUpTime(false)), Is.EqualTo((0.95f, 0.95f)));
                Assert.That(Tuning.dodgeGetUpRate, Is.EqualTo(1f), "asset untouched");
            }
            finally { Object.DestroyImmediate(t); }
        }

        [Test]
        public void AttackAndDodgeClipRanges_ShowTheRaise_AndLeaveNoPoseJump()
        {
            var t = Tuning;
            var a1 = t.Attack(0);
            // 1타: 티스푼을 뒤로 내린 자세(원본 약 1.07~1.13초)부터 머리 위까지(1.47초) 드는 동작이 타격 전에 보인다.
            Assert.That(a1.clipStart, Is.LessThanOrEqualTo(1.13f), "attack 1 starts before the raise");
            Assert.That(a1.ClipTimeAt(a1.hitStart), Is.GreaterThanOrEqualTo(1.47f), "the raise is complete when the hit window opens");
            Assert.That(a1.hitStart, Is.GreaterThan(0.25f), "visible wind-up time");
            for (int i = 0; i < 3; i++) Assert.That(t.Attack(i).advanceStart + t.Attack(i).advanceDuration, Is.LessThanOrEqualTo(t.Attack(i).hitEnd + 1e-4f), $"attack {i + 1} advance ends with the swing");

            // 회피: 던지기 끝 = 착지 시작(같은 클립), 착지 끝은 엎드린 구간, 일어나기는 착지가 끝난 자세부터(건너뛰는 자세 없음).
            foreach (var (name, throwEnd, landEnd, upStart, upEnd) in new[]
                     { ("ALC_Dodge_F", t.dodgeForwardClipEnd, t.dodgeForwardLandingEnd, t.dodgeForwardGetUpStart, t.dodgeForwardGetUpEnd), ("ALC_Dodge_B", t.dodgeBackClipEnd, t.dodgeBackLandingEnd, t.dodgeBackGetUpStart, t.dodgeBackGetUpEnd) })
            {
                var clip = AliceCharacterImport.LoadInPlaceCombat(name);
                Assert.That(throwEnd, Is.LessThan(landEnd));
                Assert.That(landEnd, Is.LessThanOrEqualTo(upStart));
                Assert.That(upEnd, Is.LessThanOrEqualTo(clip.length));
                float gap = PlayerMotionAnalysis.PoseGap(clip, landEnd, clip, upStart).meters;
                float oldGap = PlayerMotionAnalysis.PoseGap(clip, throwEnd, clip, name == "ALC_Dodge_F" ? 1.50f : 1.70f).meters;
                TestContext.WriteLine($"{name}: pose gap landing→get-up {gap:F3} m (Step 15 throw→get-up {oldGap:F3} m), get-up x{(upEnd - upStart) / t.dodgeRecovery:F2}");
                Assert.That(gap, Is.LessThan(Mathf.Min(0.03f, oldGap)), name + " landing hands over to the get-up without a pose jump");
            }
        }

        // ---------------------------------------------------------------- health

        static DamageInfo D(int amount, int id = 0, GameObject src = null) => new DamageInfo(amount, src, Vector3.zero, id);

        [Test]
        public void HealthModel_DamageHealDeath_Boundaries()
        {
            var m = new HealthModel(100);
            Assert.That(m.Current, Is.EqualTo(100));
            Assert.That(m.TryApplyDamage(D(0), 0f, 1, false, 1f), Is.EqualTo(DamageResult.Invalid));
            Assert.That(m.TryApplyDamage(D(-5), 0f, 1, false, 1f), Is.EqualTo(DamageResult.Invalid));
            Assert.That(m.TryApplyDamage(D(15), 0f, 1, false, 1f), Is.EqualTo(DamageResult.Applied));
            Assert.That(m.Current, Is.EqualTo(85));
            Assert.That(m.TryApplyDamage(D(15), 0f, 2, false, 1f), Is.EqualTo(DamageResult.IgnoredInvulnerable), "1 s hit invulnerability");
            Assert.That(m.TryApplyDamage(D(15), 0.999f, 3, false, 1f), Is.EqualTo(DamageResult.IgnoredInvulnerable));
            Assert.That(m.TryApplyDamage(D(15), 1.0f, 4, false, 1f), Is.EqualTo(DamageResult.Applied), "ends exactly at 1 s");
            Assert.That(m.TryApplyDamage(D(15), 1.0f, 4, false, 1f), Is.EqualTo(DamageResult.IgnoredInvulnerable), "same frame twice");
            Assert.That(m.TryApplyDamage(D(10), 5f, 9, true, 1f), Is.EqualTo(DamageResult.IgnoredInvulnerable), "dodge i-frames independent of hit i-frames");
            Assert.That(m.Current, Is.EqualTo(70));
            Assert.That(m.TryHeal(0), Is.Zero);
            Assert.That(m.TryHeal(40), Is.EqualTo(30), "capped at max");
            Assert.That(m.TryHeal(10), Is.Zero, "full HP heals nothing");
            Assert.That(m.TryApplyDamage(D(500), 10f, 20, false, 1f), Is.EqualTo(DamageResult.Killed));
            Assert.That(m.Current, Is.Zero, "clamped at 0");
            Assert.That(m.TryApplyDamage(D(1), 20f, 30, false, 1f), Is.EqualTo(DamageResult.IgnoredDead));
            Assert.That(m.TryHeal(40), Is.Zero, "no heal after death");
            m.ResetFull(100);
            Assert.That(m.Current, Is.EqualTo(100));
            Assert.That(m.IsHitInvulnerable(10f), Is.False);
        }

        [Test]
        public void HealthModel_SameAttackId_PerAttacker_Once()
        {
            var a = new GameObject("A");
            var b = new GameObject("B");
            try
            {
                var m = new HealthModel(100);
                Assert.That(m.TryApplyDamage(D(10, 7, a), 0f, -1, false, 0f), Is.EqualTo(DamageResult.Applied));
                Assert.That(m.TryApplyDamage(D(10, 7, a), 1f, -1, false, 0f), Is.EqualTo(DamageResult.IgnoredDuplicate), "same attacker + same id");
                Assert.That(m.TryApplyDamage(D(10, 7, b), 1f, -1, false, 0f), Is.EqualTo(DamageResult.Applied), "different attacker, same id number");
                Assert.That(m.TryApplyDamage(D(10, 8, a), 1f, -1, false, 0f), Is.EqualTo(DamageResult.Applied), "new swing");
                int first = AttackIds.Next(), second = AttackIds.Next();
                Assert.That(second, Is.Not.EqualTo(first));
                Assert.That(first, Is.Not.Zero);
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        // ---------------------------------------------------------------- arc

        [Test]
        public void InArc_DistanceAngleHeight_Boundaries()
        {
            Vector3 f = Vector3.zero, fwd = Vector3.forward;
            bool In(Vector3 p) => CombatMath.InArc(f, fwd, p, 1.5f, 45f, -0.3f, 2.0f);
            Assert.That(In(new Vector3(0f, 1f, 1.49f)), Is.True);
            Assert.That(In(new Vector3(0f, 1f, 1.51f)), Is.False);
            Assert.That(In(Quaternion.Euler(0f, 44f, 0f) * Vector3.forward + Vector3.up), Is.True);
            Assert.That(In(Quaternion.Euler(0f, -44f, 0f) * Vector3.forward + Vector3.up), Is.True);
            Assert.That(In(Quaternion.Euler(0f, 46f, 0f) * Vector3.forward + Vector3.up), Is.False);
            Assert.That(In(Quaternion.Euler(0f, -46f, 0f) * Vector3.forward + Vector3.up), Is.False);
            Assert.That(In(new Vector3(0f, -0.29f, 1f)), Is.True);
            Assert.That(In(new Vector3(0f, -0.31f, 1f)), Is.False);
            Assert.That(In(new Vector3(0f, 1.99f, 1f)), Is.True);
            Assert.That(In(new Vector3(0f, 2.01f, 1f)), Is.False);
            Assert.That(In(new Vector3(0f, 1f, -1f)), Is.False, "behind");
        }

        // ---------------------------------------------------------------- windows

        [Test]
        public void ComboWindow_AndHitWindowCrossing_Boundaries()
        {
            Assert.That(CombatMath.InComboWindow(0.159f, 0.46f, 0.3f), Is.False, "too early");
            Assert.That(CombatMath.InComboWindow(0.16f, 0.46f, 0.3f), Is.True, "window opens 0.3 s before the end");
            Assert.That(CombatMath.InComboWindow(0.46f, 0.46f, 0.3f), Is.True, "closes at the end");
            Assert.That(CombatMath.InComboWindow(0.461f, 0.46f, 0.3f), Is.False, "too late");
            Assert.That(CombatMath.WindowCrossed(0.10f, 0.35f, 0.13f, 0.22f), Is.True, "a big step across the whole window still hits");
            Assert.That(CombatMath.WindowCrossed(0.00f, 0.13f, 0.13f, 0.22f), Is.True, "reaching the start");
            Assert.That(CombatMath.WindowCrossed(0.22f, 0.30f, 0.13f, 0.22f), Is.False, "after the end");
            Assert.That(CombatMath.WindowCrossed(0.10f, 0.12f, 0.13f, 0.22f), Is.False, "before the start");
            Assert.That(CombatMath.WindowCrossed(0.15f, 0.15f, 0.13f, 0.22f), Is.False, "no time passed");
            Assert.That(CombatMath.InWindow(0.0499f, 0.05f, 0.30f), Is.False);
            Assert.That(CombatMath.InWindow(0.05f, 0.05f, 0.30f), Is.True);
            Assert.That(CombatMath.InWindow(0.2999f, 0.05f, 0.30f), Is.True);
            Assert.That(CombatMath.InWindow(0.30f, 0.05f, 0.30f), Is.False);
        }

        [Test]
        public void DodgeDirection_EightInputs_AndNoInput()
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 move = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
                var (yaw, dir, forward) = CombatMath.DodgeDirection(move, 123f);
                Assert.That(Mathf.DeltaAngle(yaw, i * 45f), Is.EqualTo(0f).Within(1e-3f));
                Assert.That(Vector3.Dot(dir, move), Is.EqualTo(1f).Within(1e-4f));
                Assert.That(forward, Is.True);
            }
            var none = CombatMath.DodgeDirection(Vector3.zero, 90f);
            Assert.That(none.yaw, Is.EqualTo(90f));
            Assert.That(none.forward, Is.False);
            Assert.That(Vector3.Dot(none.direction, Vector3.left), Is.EqualTo(1f).Within(1e-4f), "back relative to facing (yaw 90 faces +X)");
            Assert.That(CombatMath.AttackYaw(Vector3.zero, 33f), Is.EqualTo(33f));
            Assert.That(CombatMath.AttackYaw(Vector3.right, 33f), Is.EqualTo(90f).Within(1e-3f));
        }

        // ---------------------------------------------------------------- session & scene policy

        [Test]
        public void SessionUnlock_ResetsOnNewGame_AndSceneWithoutPolicyNeverAllows()
        {
            GameSessionState.ResetForTests();
            try
            {
                Assert.That(GameSessionState.CombatUnlocked, Is.False);
                Assert.That(CombatScenePolicy.CombatAllowedNow, Is.False, "no policy → no combat");
                GameSessionState.UnlockCombat();
                Assert.That(CombatScenePolicy.CombatAllowedNow, Is.False, "session unlock alone does not allow combat in a scene without a policy (Meadow, Giant Room)");
                GameSessionState.StartNewGame();
                Assert.That(GameSessionState.CombatUnlocked, Is.False, "new game resets the unlock");
            }
            finally { GameSessionState.ResetForTests(); }
        }

        [Test]
        public void StoryScenes_HaveNoCombatPolicy_CombatTestDoes_AndIsNotInBuildSettings()
        {
            foreach (var path in new[] { "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity", "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity" })
                Assert.That(File.ReadAllText(path), Does.Not.Contain(ScriptGuid<CombatScenePolicy>()), path + " never allows combat in Step 9");
            Assert.That(File.Exists(CombatTestBuilder.ScenePath), Is.True);
            string scene = File.ReadAllText(CombatTestBuilder.ScenePath);
            Assert.That(scene, Does.Contain(ScriptGuid<CombatScenePolicy>()));
            Assert.That(scene, Does.Contain(ScriptGuid<Dev.DevCombatTestTools>()));
            Assert.That(EditorBuildSettings.scenes.Select(s => s.path), Has.None.EqualTo(CombatTestBuilder.ScenePath), "release scene list untouched");
        }

        static string ScriptGuid<T>() where T : MonoBehaviour
        {
            var go = new GameObject("probe");
            try
            {
                var mb = go.AddComponent<T>();
                return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(mb)));
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ---------------------------------------------------------------- assets

        [Test]
        public void Controllers_AandB_HaveSameCombatStates_AndJumpYieldsToCombat()
        {
            foreach (var path in new[] { PlayerPrototypeBuilder.ControllerPath, PlayerPrototypeBuilder.WalkCompareControllerPath })
            {
                var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                var sm = ac.layers[0].stateMachine;
                Assert.That(ac.parameters.Select(p => p.name), Does.Contain(CombatStates.CombatParameter).And.Contain("CombatSpeed"), path);
                Assert.That(ac.parameters.Single(p => p.name == "CombatSpeed").defaultFloat, Is.EqualTo(1f));
                foreach (var name in CombatStates.All)
                {
                    var s = sm.states.SingleOrDefault(c => c.state.name == name).state;
                    Assert.That(s, Is.Not.Null, path + " has " + name);
                    Assert.That(s.motion, Is.Not.Null, name + " motion");
                    Assert.That(s.speedParameterActive, Is.True);
                    Assert.That(s.speedParameter, Is.EqualTo("CombatSpeed"));
                    Assert.That(s.transitions, Is.Empty, "the bridge drives combat exits, not exit-time transitions");
                }
                foreach (var t in sm.anyStateTransitions.Where(t => t.conditions.Any(c => c.parameter == "Jump")))
                    Assert.That(t.conditions.Any(c => c.parameter == CombatStates.CombatParameter && c.mode == AnimatorConditionMode.IfNot), Is.True,
                        path + ": AnyState jump transitions never interrupt combat");
                Assert.That(sm.states.Single(c => c.state.name == CombatStates.Attack1).state.motion.name, Is.EqualTo("ALC_Attack_01_InPlace"));
                Assert.That(sm.states.Single(c => c.state.name == CombatStates.DodgeB).state.motion.name, Is.EqualTo("ALC_Dodge_B_InPlace"));
                Assert.That(sm.states.Single(c => c.state.name == CombatStates.Death).state.motion.name, Is.EqualTo("ALC_Death"));
            }
        }

        [Test]
        public void InPlaceCombatClips_RemoveHipsTravel_KeepHeightAndWeaponCurves()
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AliceCharacterImport.ModelPath));
            try
            {
                var hips = model.transform.Find(AliceCharacterImport.HipsPath);
                foreach (var name in AliceCharacterImport.InPlaceCombatClipNames)
                {
                    var derived = AliceCharacterImport.LoadInPlaceCombat(name);
                    var src = AliceCharacterImport.LoadClip(name);
                    Assert.That(derived, Is.Not.Null, name);
                    Assert.That(derived.length, Is.EqualTo(src.length).Within(1e-3f));
                    float maxDrift = 0f, maxSrcDrift = 0f, maxHeightDiff = 0f;
                    derived.SampleAnimation(model, 0f);
                    Vector3 d0 = model.transform.InverseTransformPoint(hips.position);
                    src.SampleAnimation(model, 0f);
                    Vector3 s0 = model.transform.InverseTransformPoint(hips.position);
                    for (float t = 0f; t <= src.length; t += 1f / 30f)
                    {
                        derived.SampleAnimation(model, t);
                        Vector3 d = model.transform.InverseTransformPoint(hips.position);
                        src.SampleAnimation(model, t);
                        Vector3 s = model.transform.InverseTransformPoint(hips.position);
                        maxDrift = Mathf.Max(maxDrift, new Vector2(d.x - d0.x, d.z - d0.z).magnitude);
                        maxSrcDrift = Mathf.Max(maxSrcDrift, new Vector2(s.x - s0.x, s.z - s0.z).magnitude);
                        maxHeightDiff = Mathf.Max(maxHeightDiff, Mathf.Abs(d.y - s.y));
                    }
                    TestContext.WriteLine($"{name}: source hips XZ travel {maxSrcDrift:F3} m → derived {maxDrift:F3} m, height diff {maxHeightDiff:F4} m");
                    Assert.That(maxDrift, Is.LessThanOrEqualTo(0.05f), name + " in place within 0.05 m");
                    Assert.That(maxHeightDiff, Is.LessThan(0.01f), name + " keeps the authored height");
                    var weaponBindings = AnimationUtility.GetCurveBindings(src).Where(b => b.path.EndsWith("weapon") && b.propertyName.StartsWith("m_LocalScale")).ToArray();
                    foreach (var b in weaponBindings)
                        Assert.That(AnimationUtility.GetEditorCurve(derived, b), Is.Not.Null, name + " keeps the weapon scale curve");
                }
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void PlayerPrefab_HasCombatComponents_WeaponHiddenByDefault()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrototypeBuilder.PlayerPrefabPath);
            var combat = prefab.GetComponent<PlayerCombat>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(prefab.GetComponent<PlayerHealth>(), Is.Not.Null);
            Assert.That(combat.Tuning, Is.EqualTo(Tuning));
            Assert.That(combat.Health, Is.EqualTo(prefab.GetComponent<PlayerHealth>()));
            var weapon = prefab.GetComponentInChildren<PlayerWeaponVisual>(true);
            Assert.That(weapon.Visible, Is.False);
            Assert.That(prefab.GetComponentInChildren<Animator>().applyRootMotion, Is.False);
        }
    
        [Test]
        public void PreviousCopy_KeepsStep15Values_SameImpactFrames_AssetUnchanged()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<PlayerCombatTuning>("Assets/_Game/Data/Player/PlayerCombatTuning.asset");
            Assert.That(tuning, Is.Not.Null);
            var a = PlayerCombatTuning.CreatePreviousCopy(tuning);
            try
            {
                var sb = new System.Text.StringBuilder("Step 15 vs Step 16:");
                for (int i = 0; i < 3; i++)
                {
                    var va = a.Attack(i); var vb = tuning.Attack(i);
                    Assert.That(va.duration, Is.EqualTo(new[] { 0.46f, 0.53f, 0.60f }[i]).Within(1e-5f), "Step 15 approved duration");
                    Assert.That(va.damage, Is.EqualTo(vb.damage));
                    Assert.That(va.advanceDistance, Is.EqualTo(vb.advanceDistance));
                    Assert.That((va.knockbackDistance, va.shakeAmplitude), Is.EqualTo((0f, 0f)), "no knockback or shake before Step 16");
                    Assert.That(va.ClipTimeAt(va.hitStart), Is.EqualTo(vb.ClipTimeAt(vb.hitStart)).Within(0.04f), "same impact part of the clip (exact frames: AttackClipRanges test)");
                    Assert.That(va.ClipTimeAt(va.hitEnd), Is.EqualTo(vb.ClipTimeAt(vb.hitEnd)).Within(0.04f));
                    Assert.That(vb.PlaybackSpeed, Is.LessThan(va.PlaybackSpeed), "the new swing plays slower");
                    Assert.That(vb.clipStart, Is.LessThan(va.clipStart), "the new swing shows more of the raise");
                    sb.Append($" | hit{i + 1} old {va.duration:F2}s x{va.PlaybackSpeed:F2} window {va.hitStart:F3}-{va.hitEnd:F3}s, new {vb.duration:F2}s x{vb.PlaybackSpeed:F2} window {vb.hitStart:F3}-{vb.hitEnd:F3}s");
                }
                Assert.That((a.dodgeDuration, a.dodgeLanding, a.dodgeRecovery, a.dodgeCooldown), Is.EqualTo((0.35f, 0f, 0.40f, 0.5f)));
                Assert.That((a.comboWindow, a.comboRecovery, a.dodgeCancel), Is.EqualTo((0.3f, 0.4f, DodgeCancelPolicy.Anytime)));
                Assert.That(tuning.Attack(0).duration, Is.EqualTo(0.68f).Within(1e-5f), "asset untouched");
                TestContext.WriteLine(sb.ToString());
            }
            finally { Object.DestroyImmediate(a); }
        }
}
}
