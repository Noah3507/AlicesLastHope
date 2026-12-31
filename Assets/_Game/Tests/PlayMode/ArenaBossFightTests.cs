#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AliceProto;
using AlicesLastHope.Arena;
using AlicesLastHope.Combat;
using AlicesLastHope.Dev;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Attack = AlicesLastHope.Enemies.UnicornBossLink.Attack;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 21-1: 경기장에서 개발 키로 시작하는 유니콘 단독 전투. 실제 씬·입력·판정으로 피해 연결, 공격별 회피, 특수 돌진과 그로기, 관문 틈, 정리를 확인한다.
    /// 프레임은 60fps로 고정한다.
    /// </summary>
    public sealed class ArenaBossFightTests : ArenaFixture
    {
        const float React = 0.25f; // 예고를 보고 움직이기 시작할 때까지
        ArenaBossFight fight;
        UnicornBossLink link;
        UnicornBoss boss;
        UnicornBossWarnings warnings;
        PlayerCombat combat;
        OfficialUi ui;
        readonly List<string> events = new();
        readonly List<(Attack attack, int amount, int id, DamageResult result)> hits = new();

        IEnumerator Begin(Action<UnicornBoss> tune = null)
        {
            yield return LoadArena();
            fight = arena.BossFight;
            link = fight.Boss;
            boss = link.Boss;
            warnings = boss.GetComponent<UnicornBossWarnings>();
            combat = player.GetComponent<PlayerCombat>();
            ui = UnityEngine.Object.FindAnyObjectByType<OfficialUi>();
            events.Clear();
            hits.Clear();
            boss.onEvent += events.Add;
            link.PlayerHitResolved += (a, info, r) => hits.Add((a, info.amount, info.attackId, r));
            tune?.Invoke(boss);
            Assert.That(boss.gameObject.activeSelf || fight.GateWalls.activeSelf, Is.False, "nothing runs before the fight is started");
            yield return Tap(Key.LeftCtrl, Key.LeftShift, DevArenaTools.StartBossKey);
            Assert.That(fight.IsActive, Is.True, "the dev key starts the fight");
            yield return WaitUntil(() => boss.Fighting, 5f, "boss running");
        }

        IEnumerator Force(Key key)
        {
            yield return Tap(Key.LeftCtrl, Key.LeftShift, key);
        }

        static void Calm(UnicornBoss b)
        {
            b.specialCooldown = 999f;
            b.patternRest = 999f;
        }

        static void Frozen(UnicornBoss b)
        {
            Calm(b);
            b.chaseSpeed = b.farChaseSpeed = b.turnSpeed = 0f;
            b.attackGap = -10f;
        }

        Vector3 Center => arena.ArenaCenter.position;
        Vector3 Alice => player.transform.position;
        int Applied(Attack a) => hits.Count(h => h.attack == a && h.result == DamageResult.Applied);

        /// <summary>보스 앞 distance m에 보스를 보고 선다.</summary>
        void FaceBoss(float distance)
        {
            Vector3 p = boss.transform.position + boss.transform.forward * distance;
            Teleport(p, YawTo(p, boss.transform.position));
        }

        void Run(float yaw)
        {
            if (!held.Contains(Key.W)) Press(Key.W, Key.LeftShift);
            camCtl.SnapBehind(yaw);
        }

        void Stand()
        {
            if (held.Contains(Key.W)) Release(Key.W, Key.LeftShift);
        }

        void Mouse(bool down)
        {
            var s = new MouseState();
            InputSystem.QueueStateEvent(mouse, down ? s.WithButton(MouseButton.Left) : s);
        }

        IEnumerator Click()
        {
            Mouse(true);
            yield return null;
            Mouse(false);
            yield return null;
        }

        /// <summary>특수 돌진 동안의 이동: 예고 중에는 직선에 수직으로 달린다(벽이 가까우면 안쪽으로). 회피(구르기)는 쓰지 않는다.</summary>
        float side;
        void SidestepDash(ref float aimed)
        {
            if (!boss.dashAiming) { aimed = 0f; Stand(); return; }
            Vector3 dir = Vector3.ProjectOnPlane(boss.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, dir);
            if (aimed == 0f) side = Vector3.Dot(Center - Alice, right) >= 0f ? 1f : -1f;
            aimed += Time.deltaTime;
            if (aimed >= React) Run(Quaternion.LookRotation(right * side).eulerAngles.y);
        }

        // ------------------------------------------------------------------ 앨리스 → 보스, 시작과 정리

        [UnityTest]
        public IEnumerator Start_BarCameraWalls_ComboHitsOnceEach_GroggyDoubles_SpecialInvulnerable_DefeatLeavesNoRecord()
        {
            yield return Begin(Frozen);
            Assert.That((boss.hp, boss.maxHp, ui.BossShown, ui.BossNameText), Is.EqualTo((400, 400, true, "흔들말")));
            Assert.That(ui.Ui.boss.Shown && ui.Ui.bossBar != null, Is.True, "official bar visible");
            Assert.That((camCtl.DistanceOverride, fight.GateWalls.activeSelf), Is.EqualTo((5f, true)));
            Assert.That(Flat(Alice, arena.InsideSpawn.position), Is.LessThan(0.3f));
            Assert.That(Vector3.Angle(boss.transform.forward, arena.InsideSpawn.position - Center), Is.LessThan(2f), "faces the south gate");
            Assert.That(boss.HitBox.isTrigger, Is.False);
            Assert.That(boss.HitBox.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer("Enemy")));
            var top = boss.GetComponentInChildren<SkinnedMeshRenderer>().bounds;
            TestContext.WriteLine($"boss renderer bounds size {top.size:F2}, top {top.max.y - boss.FloorY:F2} m; hit box {boss.HitBox.size:F2}");

            // 3타 연계: 휘두르기마다 한 번
            FaceBoss(3f);
            yield return Frames(3);
            Assert.That(Physics.GetIgnoreCollision(boss.HitBox, player.GetComponent<CharacterController>()), Is.True, "re-applied after the teleport");
            var drops = new List<int>();
            link.HpChanged += (hp, _) => drops.Add(hp);
            for (int i = 0; i < 3; i++)
            {
                int swing = i;
                yield return WaitUntil(() => combat.State == (swing == 0 ? CombatAction.None : swing == 1 ? CombatAction.Attack1 : CombatAction.Attack2), 5f, "swing " + i);
                if (i > 0) yield return Frames(20);
                yield return Click();
            }
            yield return WaitUntil(() => combat.State == CombatAction.None, 10f, "combo ends");
            Assert.That(drops, Is.EqualTo(new[] { 390, 380, 360 }));

            // 같은 공격 번호는 한 번만
            var info = new DamageInfo(10, player.gameObject, Alice, AttackIds.Next());
            Assert.That((link.TryApplyDamage(info), link.TryApplyDamage(info), boss.hp), Is.EqualTo((DamageResult.Applied, DamageResult.IgnoredDuplicate, 350)));

            // 그로기 2배
            yield return Force(Key.Equals);
            Assert.That(boss.groggy, Is.True);
            Assert.That(link.TryApplyDamage(new DamageInfo(20, player.gameObject, Alice, AttackIds.Next())), Is.EqualTo(DamageResult.Applied));
            Assert.That(boss.hp, Is.EqualTo(310), "20 x 2");

            // 특수 패턴 무적
            arena.Health.SuppressDamage(this);
            yield return Force(DevArenaTools.SpecialDashKey);
            Assert.That(link.TryApplyDamage(new DamageInfo(20, player.gameObject, Alice, AttackIds.Next())), Is.EqualTo(DamageResult.IgnoredInvulnerable));
            Assert.That(boss.hp, Is.EqualTo(310));
            arena.Health.ReleaseDamageSuppression(this);

            // 처음부터 → HP 1 → 처치
            yield return Force(DevArenaTools.StartBossKey);
            Assert.That((boss.hp, boss.invincible, fight.IsActive), Is.EqualTo((400, false, true)));
            FaceBoss(3f);
            yield return Force(Key.K);
            Assert.That(boss.hp, Is.EqualTo(1));
            var before = (GameSessionState.Inventory.Chrono, GameSessionState.HeartPotionCount, director.Progress.CurrentObjectiveId);
            yield return WaitUntil(() => combat.State == CombatAction.None, 5f, "ready");
            yield return Click();
            yield return WaitUntil(() => boss.Dead, 5f, "defeat by a real swing");
            Assert.That((fight.IsActive, fight.LastEnd, ui.BossShown, boss.HitBox.enabled, link.IsAlive), Is.EqualTo((false, ArenaBossFight.EndReason.BossDefeated, false, false, false)));
            yield return WaitUntil(() => camCtl.DistanceOverride == 0f, 30f, "camera back after the collapse");
            Assert.That(fight.GateWalls.activeSelf, Is.False);
            Assert.That((GameSessionState.Inventory.Chrono, GameSessionState.HeartPotionCount, director.Progress.CurrentObjectiveId), Is.EqualTo(before), "dev fight leaves no reward or objective");
        }

        // ------------------------------------------------------------------ 보스 → 앨리스

        [UnityTest]
        public IEnumerator NormalAttacks_StandingStill_HitOnceWithPlannedDamage()
        {
            yield return Begin(Calm);
            foreach (var (attack, damage) in new[] { (Attack.Horn, 20), (Attack.FrontLeg, 10), (Attack.HindLeg, 25) })
            {
                int taken = -1;
                yield return TryNormal(attack, 2.7f, Escape.None, 0f, d => taken = d);
                Assert.That(taken, Is.EqualTo(damage), attack.ToString());
                Assert.That(Applied(attack), Is.EqualTo(1), "one hit per attack");
                Assert.That(hits.Select(h => h.id).Distinct().Count(), Is.EqualTo(1), "one attack id");
            }
        }

        enum Escape { None, RunBack, RunSide, RollBack, RollSide }

        static readonly Dictionary<Attack, (Key key, string warn, string end)> Normal = new()
        {
            [Attack.Horn] = (Key.Digit7, "horn:warn", "horn:end"),
            [Attack.FrontLeg] = (Key.Digit8, "swipe:snort", "swipe:end"),
            [Attack.HindLeg] = (Key.J, "spin:warn", "spin:end"),
        };

        /// <summary>처음부터 다시 시작해 정한 거리에서 공격 하나를 받는다. 예고 뒤 react초에 피하기 시작한다.</summary>
        IEnumerator TryNormal(Attack attack, float distance, Escape escape, float react, Action<int> taken)
        {
            var (key, warn, end) = Normal[attack];
            Stand();
            yield return Force(DevArenaTools.StartBossKey);
            yield return WaitUntil(() => boss.Fighting && combat.State == CombatAction.None, 5f, "restarted");
            FaceBoss(distance);
            yield return Frames(3);
            events.Clear();
            hits.Clear();
            int hp = arena.Health.Current;
            yield return Force(key);
            yield return WaitUntil(() => events.Contains(warn), 5f, warn);
            float yaw = YawTo(boss.transform.position, Alice) + (escape is Escape.RunSide or Escape.RollSide ? 90f : 0f);
            bool rolled = false;
            for (float t = 0f; !events.Contains(end); t += Time.deltaTime)
            {
                if (escape != Escape.None && t >= react && t < react + 1f)
                {
                    Run(yaw);
                    if (escape is Escape.RollBack or Escape.RollSide)
                    {
                        if (!rolled) { rolled = true; Press(Key.R); }
                        else if (held.Contains(Key.R)) Release(Key.R);
                    }
                }
                yield return null;
                Assert.That(warnings.StripVisible || warnings.CircleVisible, Is.False, "normal attacks have no ground warning");
            }
            Release(Key.R);
            Stand();
            taken(hp - arena.Health.Current);
        }

        /// <summary>일반 공격을 실제 입력으로 피할 수 있는지 거리·방법·반응 시간별로 적는다. 반응 0.25초의 구르기로는 모두 피할 수 있어야 한다.</summary>
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator NormalAttacks_DodgeMatrix()
        {
            yield return Begin(Calm);
            var never = new List<string>();
            foreach (var attack in Normal.Keys)
            {
                foreach (float distance in new[] { 2.7f, 3.6f })
                {
                    var row = new List<string>();
                    bool any = false;
                    foreach (var escape in new[] { Escape.RunBack, Escape.RunSide, Escape.RollBack, Escape.RollSide })
                    {
                        foreach (float react in new[] { 0.15f, 0.25f, 0.35f })
                        {
                            int taken = 0;
                            yield return TryNormal(attack, distance, escape, react, d => taken = d);
                            row.Add($"{escape}@{react:0.00}={(taken == 0 ? "safe" : "hit")}");
                            any |= taken == 0 && react >= 0.25f;
                        }
                    }
                    TestContext.WriteLine($"{attack} {distance:0.0} m: {string.Join(" ", row)}");
                    if (!any) never.Add($"{attack} {distance}");
                }
            }
            Assert.That(never, Is.Empty, "every normal attack has an answer at a 0.25 s reaction");
        }

        /// <summary>기상 회전 예고(0.8초)를 보고 몸 바로 옆에서 빠져나갈 수 있는지. 3타째를 휘두르는 중이었을 때도 적는다.</summary>
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator WakeSpin_CanBeEscapedFromBesideTheBody()
        {
            yield return Begin(b => { Calm(b); b.groggyTime = 2f; });
            foreach (bool swinging in new[] { false, true })
            foreach (bool roll in new[] { false, true })
            foreach (float react in new[] { 0.25f, 0.4f })
            {
                Stand();
                yield return Force(DevArenaTools.StartBossKey);
                yield return WaitUntil(() => boss.Fighting && combat.State == CombatAction.None, 5f, "restarted");
                yield return Force(Key.Equals);
                Vector3 p = boss.transform.position + boss.transform.right * 1.3f;
                Teleport(p, YawTo(p, boss.transform.position));
                yield return Frames(3);
                hits.Clear();
                events.Clear();
                if (swinging)
                {
                    yield return WaitUntil(() => boss.groggy && combat.State == CombatAction.None, 5f, "groggy");
                    yield return new WaitForSeconds(0.9f);
                    yield return Click();
                }
                yield return WaitUntil(() => warnings.CircleVisible, 10f, "circle");
                var state = combat.State;
                bool pressed = false;
                float yaw = YawTo(boss.transform.position, Alice);
                for (float t = 0f; !events.Contains("wake:end"); t += Time.deltaTime)
                {
                    if (t >= react && t < react + 1.2f)
                    {
                        Run(yaw);
                        if (roll && !pressed && combat.CanDodge(out _)) { pressed = true; Press(Key.R); }
                        else if (held.Contains(Key.R)) Release(Key.R);
                    }
                    yield return null;
                }
                Release(Key.R);
                Stand();
                int applied = Applied(Attack.WakeSpin);
                TestContext.WriteLine($"swinging={swinging} ({state}) roll={roll} react={react}: {(applied == 0 ? "safe" : "hit")}");
                if (react <= 0.25f && !swinging) Assert.That(applied, Is.Zero, "escapable at a 0.25 s reaction");
            }
        }

        [UnityTest]
        public IEnumerator Invulnerability_BlocksHits_DodgeAndHitWindow_ThenSuppressed()
        {
            yield return Begin(Calm);
            // 피격 무적: 판정 시간 내내 무적이면 피해 없음
            FaceBoss(2.7f);
            yield return Force(Key.Digit7);
            yield return WaitUntil(() => events.Contains("horn:strike"), 5f, "strike");
            // 뿔 판정 시작 직후 다른 피해로 무적이 되면(또는 이미 맞았으면) 총 한 번만 피해
            yield return WaitUntil(() => events.Contains("horn:end"), 5f, "end");
            Assert.That(hits.Count(h => h.result == DamageResult.Applied), Is.EqualTo(1));

            yield return Force(DevArenaTools.StartBossKey);
            FaceBoss(2.7f);
            yield return Frames(3);
            events.Clear();
            hits.Clear();
            yield return Force(Key.Digit7);
            yield return WaitUntil(() => events.Contains("horn:warn"), 5f, "warn");
            yield return new WaitForSeconds(0.4f);
            Assert.That(arena.Health.TryApplyDamage(new DamageInfo(1, arena.gameObject, Alice, AttackIds.Next(), 0f)), Is.EqualTo(DamageResult.Applied));
            yield return WaitUntil(() => events.Contains("horn:end"), 5f, "end");
            Assert.That(arena.Health.Current, Is.EqualTo(99), "hit invulnerability");
            Assert.That(hits.Count > 0 && hits.All(h => h.result == DamageResult.IgnoredInvulnerable), Is.True, "touched but ignored");

            // 회피 무적: 앞발을 뒤로 구르기로
            yield return Force(DevArenaTools.StartBossKey);
            FaceBoss(2.7f);
            yield return Frames(3);
            events.Clear();
            hits.Clear();
            yield return Force(Key.Digit8);
            yield return WaitUntil(() => events.Contains("swipe:snort"), 5f, "warn");
            yield return new WaitForSeconds(0.55f);
            yield return Tap(Key.R);
            Assert.That(combat.State, Is.EqualTo(CombatAction.Dodge));
            yield return WaitUntil(() => events.Contains("swipe:end"), 5f, "end");
            Assert.That(arena.Health.Current, Is.EqualTo(100), "dodged");

            // 피해 억제(연출 등)
            yield return Force(DevArenaTools.StartBossKey);
            FaceBoss(2.7f);
            yield return Frames(3);
            events.Clear();
            hits.Clear();
            arena.Health.SuppressDamage(this);
            yield return Force(Key.J);
            yield return WaitUntil(() => events.Contains("spin:end"), 8f, "end");
            arena.Health.ReleaseDamageSuppression(this);
            Assert.That(hits.Count > 0 && hits.All(h => h.result == DamageResult.IgnoredDisabled), Is.True);
            Assert.That(arena.Health.Current, Is.EqualTo(100));
        }

        // ------------------------------------------------------------------ 특수 돌진과 그로기

        [UnityTest]
        public IEnumerator SpecialDash_SidestepAvoidsAllThree_Groggy_WakeSpinCircle([Values(5f, 34f)] float fromCenter)
        {
            yield return Begin(b => b.patternRest = 999f);
            Vector3 spot = Center + Quaternion.Euler(0f, 30f, 0f) * Vector3.forward * fromCenter;
            Teleport(spot, 0f);
            yield return Force(DevArenaTools.SpecialDashKey);
            int dashes = 0;
            float aimed = 0f, lockedAt = -1f, warnAt = 0f, worstLock = 0f;
            Vector3 lockedDir = default;
            bool wasAiming = false;
            float until = Time.time + 40f;
            while (!boss.groggy && !events.Contains("dash:failed") && Time.time < until)
            {
                SidestepDash(ref aimed);
                yield return null;
                if (boss.dashAiming)
                {
                    if (!wasAiming) { dashes++; warnAt = Time.time; lockedAt = -1f; }
                    yield return new WaitForEndOfFrame();
                    Assert.That(warnings.StripVisible, Is.True, "red strip while aiming");
                    var s = warnings.Strip;
                    Assert.That(s.halfWidth, Is.EqualTo(0.24f * 3.3f + 0.3f).Within(0.01f));
                    Assert.That(Flat(s.start + s.direction * s.length, Center), Is.EqualTo(43.4f).Within(0.1f), "strip ends at the wall");
                    Assert.That(warnings.Emphasized, Is.EqualTo(boss.dashLocked));
                    if (boss.dashLocked)
                    {
                        if (lockedAt < 0f) { lockedAt = Time.time; lockedDir = s.direction; Assert.That(lockedAt - warnAt, Is.InRange(0.5f, 0.6f)); }
                        worstLock = Mathf.Max(worstLock, Vector3.Angle(lockedDir, s.direction));
                    }
                }
                else if (wasAiming)
                {
                    yield return new WaitForEndOfFrame();
                    Assert.That(warnings.StripVisible, Is.False, "gone when the dash starts");
                    Assert.That(Vector3.Angle(boss.transform.forward, lockedDir), Is.LessThan(0.5f), "dashes along the locked strip");
                    Assert.That(Time.time - warnAt, Is.InRange(0.75f, 0.9f));
                }
                wasAiming = boss.dashAiming;
            }
            Stand();
            Assert.That((dashes, Applied(Attack.Dash), boss.groggy), Is.EqualTo((3, 0, true)), $"three dashes avoided by running sideways, events {string.Join(" ", events.TakeLast(8))}");
            Assert.That(worstLock, Is.LessThan(0.1f), "direction fixed after the lock");
            Assert.That(hits.Any(h => h.result == DamageResult.IgnoredInvulnerable), Is.False, "no dodge used");
            float groggyAt = Time.time, distance = Flat(Alice, boss.transform.position);
            TestContext.WriteLine($"from {fromCenter} m: groggy starts {distance:F1} m away, {distance / 6f:F1} s to run");

            // 그로기 끝 0.8초 전부터 원 표시, 안에 서 있으면 한 번만 20
            FaceBoss(2.6f);
            yield return WaitUntil(() => warnings.CircleVisible, 60f, "wake circle");
            Assert.That(Time.time - groggyAt, Is.InRange(7.1f, 7.35f));
            Assert.That(boss.WakeRadius, Is.EqualTo(3f).Within(0.02f));
            Assert.That(boss.groggy, Is.True);
            hits.Clear();
            yield return WaitUntil(() => events.Contains("wake:end"), 30f, "wake spin");
            yield return null;
            Assert.That(warnings.CircleVisible, Is.False);
            Assert.That((Applied(Attack.WakeSpin), arena.Health.Current), Is.EqualTo((1, 80)));
        }

        [UnityTest]
        public IEnumerator SpecialDash_StandingStillIsHit_NoGroggy_NoBounceOrStuck()
        {
            yield return Begin(b => b.patternRest = 999f);
            Teleport(Center + Vector3.forward * 8f, 0f);
            yield return Force(DevArenaTools.SpecialDashKey);
            yield return WaitUntil(() => Applied(Attack.Dash) == 1, 60f, "first dash hits");
            Assert.That(arena.Health.Current, Is.EqualTo(50));
            // 밀림은 기존 피격 시스템 한 번만(원본 거리 2.6m)
            Vector3 at = Alice;
            yield return new WaitForSeconds(0.5f);
            Assert.That(Flat(at, Alice), Is.InRange(1.5f, 2.8f), "one knockback only");
            Assert.That(boss.groggy, Is.False);

            // 피해를 막고 돌진선 위에 서 있기: 충돌로 튕기거나 끼지 않는다
            arena.Health.ResetFull();
            arena.Health.SuppressDamage(this);
            yield return Force(DevArenaTools.StartBossKey);
            Teleport(Center + Vector3.right * 6f, 0f);
            yield return Frames(3);
            events.Clear();
            yield return Force(DevArenaTools.SpecialDashKey);
            float worst = 0f;
            Vector3 last = Alice;
            for (float t = 0f; t < 25f && !boss.groggy; t += Time.deltaTime)
            {
                yield return null;
                worst = Mathf.Max(worst, Vector3.Distance(last, Alice));
                last = Alice;
            }
            Assert.That(boss.groggy, Is.True, "passes through: counted as avoided");
            Assert.That(events.Count(e => e.StartsWith("dash:go")), Is.EqualTo(3));
            TestContext.WriteLine($"largest one-frame movement while dashes pass through: {worst:F3} m");
            Assert.That(worst, Is.LessThan(0.15f), "no bounce");
            Assert.That(Alice.y, Is.EqualTo(Center.y).Within(0.15f), "still on the floor");
            arena.Health.ReleaseDamageSuppression(this);
        }

        // ------------------------------------------------------------------ 정리, 관문

        [UnityTest]
        public IEnumerator Death_StopsBossAtOnce_RestartIsClean_LeavingAborts()
        {
            yield return Begin(Calm);
            // 돌진 예고 중 이탈: 예고·보스·벽·카메라가 바로 정리된다
            Teleport(Center + Vector3.forward * 10f, 0f);
            yield return Force(DevArenaTools.SpecialDashKey);
            yield return WaitUntil(() => boss.dashAiming && warnings.StripVisible, 60f, "dash warning");
            Teleport(arena.ArrivalSpawn.position, 0f);
            yield return Frames(2);
            Assert.That((fight.IsActive, fight.LastEnd, boss.gameObject.activeSelf, warnings.StripVisible, ui.BossShown, fight.GateWalls.activeSelf, camCtl.DistanceOverride),
                Is.EqualTo((false, ArenaBossFight.EndReason.Aborted, false, false, false, false, 0f)));

            // 공격에 맞아 사망: 같은 프레임에 멈춘다
            yield return Force(DevArenaTools.StartBossKey);
            yield return WaitUntil(() => boss.Fighting, 5f, "started again");
            Assert.That(boss.hp, Is.EqualTo(400));
            Assert.That(arena.Health.TryApplyDamage(new DamageInfo(90, arena.gameObject, Alice, AttackIds.Next(), 0f)), Is.EqualTo(DamageResult.Applied));
            yield return new WaitForSeconds(1.1f);
            FaceBoss(2.7f);
            hits.Clear();
            yield return Force(Key.Digit7);
            yield return WaitUntil(() => !arena.Health.IsAlive, 10f, "killed by the horn");
            Assert.That((fight.LastEnd, boss.Fighting, ui.BossShown, camCtl.DistanceOverride), Is.EqualTo((ArenaBossFight.EndReason.PlayerDied, false, false, 0f)));
            Assert.That(hits.Count(h => h.result == DamageResult.Killed), Is.EqualTo(1));
            int n = hits.Count;
            Vector3 stopped = boss.transform.position;
            yield return new WaitForSeconds(1.5f);
            Assert.That((hits.Count, Flat(stopped, boss.transform.position) < 0.01f), Is.EqualTo((n, true)), "no more attacks after death");
            yield return WaitUntil(() => arenaLoads == 2, 90f, "restart");
            yield return WaitArenaControl();
            Assert.That(arena.BossFight.IsActive || arena.BossFight.Boss.gameObject.activeSelf || arena.BossFight.GateWalls.activeSelf, Is.False, "no boss until started again");
            Assert.That(UnityEngine.Object.FindObjectsByType<UnicornBoss>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GateWalls_NoSafeZone_CameraInside_NotStuck_FinishBlockedDuringFight()
        {
            yield return Begin(Frozen);
            arena.Health.SuppressDamage(this);
            foreach (float angle in new[] { 0f, -7f, 7f, 180f, 173f, 187f })
            {
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.ProjectOnPlane(arena.InsideSpawn.position - Center, Vector3.up).normalized;
                float yaw = Quaternion.LookRotation(dir).eulerAngles.y;
                Teleport(Center + dir * 38f, yaw);
                for (float t = 0f; t < 2f; t += Time.deltaTime) { Run(yaw); yield return null; }
                Stand();
                float r = Flat(Alice, Center);
                Assert.That(r, Is.InRange(42f, 43.7f), $"gate wall at {angle}: {r:F2}");
                Assert.That(r, Is.LessThan(41.75f + 0.85f * 3.3f), "inside the reach of the dash");
                camCtl.SnapBehind(yaw + 180f);
                yield return Frames(60);
                Assert.That(Flat(Camera.main.transform.position, Center), Is.LessThan(43.8f), "camera stays inside");
                for (float t = 0f; t < 0.7f; t += Time.deltaTime) { Run(yaw + 180f); yield return null; }
                Stand();
                Assert.That(Flat(Alice, Center), Is.LessThan(r - 2f), "walks away from the wall freely");
            }
            Vector3 finish = arena.FinishTarget.transform.position;
            Teleport(finish, YawTo(finish, arena.FinishTarget.LookPoint));
            yield return Frames(20);
            Assert.That(interactor.DisplayedTarget, Is.Null, "no temporary finish during the fight");
            arena.Health.ReleaseDamageSuppression(this);

            // ESC·인벤토리 뒤에도 전투가 이어진다
            var menu = UnityEngine.Object.FindAnyObjectByType<OfficialPauseMenu>();
            yield return Tap(Key.Escape);
            Assert.That(menu.IsOpen, Is.True, menu.LastRefusal);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Tap(Key.Escape);
            yield return Frames(5);
            Assert.That((menu.IsOpen, fight.IsActive, boss.Fighting, ui.BossShown), Is.EqualTo((false, true, true, true)));
            foreach (float expected in new[] { 6f, 4.5f, 5f })
            {
                yield return Force(DevArenaTools.BossCameraKey);
                Assert.That(camCtl.DistanceOverride, Is.EqualTo(expected));
            }
        }

        // ------------------------------------------------------------------ 측정

        /// <summary>단순한 자동 플레이로 대표 전투의 길이와 받은 피해를 적는다. 난이도 판단이 아니라 참고 기록이다. 체력이 낮아지면 채우고 총 피해만 센다.</summary>
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Measure_RepresentativeFight([Values(1, 2)] int seed)
        {
            yield return Begin();
            UnityEngine.Random.InitState(seed);
            float aimed = 0f, seen = 0f, groggyDamage = 0f, wall = 0f;
            int swings = 0, eventIndex = 0, specials = 0, perfect = 0, lastHp = 400;
            string danger = null;
            while (fight.IsActive && fight.Seconds < 240f)
            {
                yield return null;
                float dt = Time.deltaTime;
                if (boss.hp < lastHp && boss.groggy) groggyDamage += lastHp - boss.hp;
                lastHp = boss.hp;
                if (arena.Health.Current <= 50 && arena.Health.IsAlive) arena.Health.ResetFull();
                for (; eventIndex < events.Count; eventIndex++)
                {
                    string e = events[eventIndex];
                    if (e is "horn:warn" or "swipe:snort" or "spin:warn") { danger = e; seen = 0f; }
                    else if (e is "horn:end" or "swipe:end" or "spin:end") { danger = null; swings = 0; }
                    else if (e == "dash:begin") { specials++; danger = null; }
                    else if (e == "dash:perfect") perfect++;
                }
                Vector3 toBoss = boss.transform.position - Alice;
                float yaw = YawTo(Alice, boss.transform.position);
                if (boss.invincible) { SidestepDash(ref aimed); continue; }
                if (boss.wakeWarning) { Run(yaw + 180f); continue; }
                if (danger != null)
                {
                    seen += dt;
                    if (seen < React) continue;
                    Run(danger == "horn:warn" ? yaw + 90f : yaw + 180f);
                    continue;
                }
                if (boss.Gap() > 1f) { Run(yaw); continue; }
                Stand();
                camCtl.SnapBehind(yaw);
                bool ready = combat.State == CombatAction.None || combat.State is CombatAction.Attack1 or CombatAction.Attack2;
                wall -= dt;
                if (ready && wall <= 0f && (boss.groggy || swings < 2)) { yield return Click(); swings++; wall = 0.3f; }
            }
            Stand();
            int taken = hits.Where(h => h.result is DamageResult.Applied or DamageResult.Killed).Sum(h => h.amount);
            TestContext.WriteLine($"seed {seed}: {fight.LastEnd} in {fight.Seconds:F1} s, boss HP {boss.hp}, damage taken {taken} ({string.Join(", ", hits.Where(h => h.result == DamageResult.Applied).GroupBy(h => h.attack).Select(g => g.Key + " x" + g.Count()))}), specials {specials}, groggy {perfect}, damage during groggy {groggyDamage}");
            Assert.That(fight.LastEnd, Is.EqualTo(ArenaBossFight.EndReason.BossDefeated), "beatable with move, attack and no parry");
        }
    }
}
#endif
