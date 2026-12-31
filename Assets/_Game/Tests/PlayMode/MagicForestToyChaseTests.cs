#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 19-1: 적은 길 찾기 없이 직선으로 추적한다. 장난감 뒤에 숨었다가 나왔을 때 적이 장난감에 걸린 채 남지 않는지 실제 씬에서 본다.
    /// 장난감 뒤나 바로 옆에 서 있어 직선이 막힌 동안의 결과는 막은 물체와 함께 기록만 한다(직선 추적의 원래 한계).
    /// 앨리스가 아기에게서 직선으로 트인 곳으로 나오면 반드시 다시 다가와야 한다(영구 끼임 없음).
    /// </summary>
    public sealed class MagicForestToyChaseTests : MagicForestFixture
    {
        const float HideSeconds = 4f, ReturnSeconds = 6f;

        /// <summary>공격을 시작하는 거리(일반 1.5m, 거대 1.7m)에 여유 0.1m. 그보다 가까이는 스스로 오지 않는다.</summary>
        static float Reach(BabyDollController b) => b.Tuning.attackStartDistance + 0.1f;

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>장난감 중심에서 dir 쪽으로 물러난, 앨리스가 설 수 있는 지면. dir은 적 → 장난감 방향에서 turns만큼 돌린다.</summary>
        bool SpotBeside(Collider toy, Vector3 enemy, float[] turns, float gap, out Vector3 spot)
        {
            Vector3 c = toy.bounds.center, away = c - enemy;
            away.y = 0f;
            for (float extra = gap; extra <= gap + 1.2f; extra += 0.3f)
                foreach (float turn in turns)
                {
                    Vector3 p = c + Quaternion.Euler(0f, turn, 0f) * away.normalized * (Mathf.Max(toy.bounds.extents.x, toy.bounds.extents.z) + extra);
                    if (!Physics.Raycast(new Vector3(p.x, enemy.y + 2f, p.z), Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider.transform.IsChildOf(toy.transform.root) || Mathf.Abs(hit.point.y - enemy.y) > 1f || !recovery.IsPositionUsable(hit.point, out _)) continue;
                    spot = hit.point;
                    return true;
                }
            spot = default;
            return false;
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator Mobiles_Sway_BabiesBehindToys_ReachAliceAgain_AfterSheStepsOut()
        {
            GameSessionState.MarkForestArrivalSeen();
            GameSessionState.MarkForestNpcMet();
            yield return LoadForest();
            var toys = GameObject.Find("Toy Decorations").GetComponentsInChildren<BoxCollider>();
            // 모빌 14개: 받은 설정(height 0, tilt 1.2)대로 자리는 그대로 두고 천천히 기울어진다.
            var mobiles = GameObject.Find("Toy Decorations").GetComponentsInChildren<MonoBehaviour>().Where(b => b.GetType().Name == "FloatBob").Select(b => b.transform).ToList();
            Assert.That(mobiles.Count, Is.EqualTo(14));
            var before = mobiles.Select(m => (m.position, m.rotation)).ToList();
            yield return new WaitForSeconds(1.5f);
            for (int i = 0; i < mobiles.Count; i++)
            {
                Assert.That(Quaternion.Angle(before[i].rotation, mobiles[i].rotation), Is.GreaterThan(0.02f), "mobile sways");
                Assert.That(Vector3.Distance(before[i].position, mobiles[i].position), Is.LessThan(0.001f), "mobile stays in place");
            }

            Assert.That(flow.Health.SuppressDamage(this), Is.True);
            var stuck = new List<string>();
            int cases = 0, blocked = 0, beside = 0;
            Camera.main.enabled = false; // 화면은 보지 않는다
            foreach (var e in flow.Encounters)
            {
                yield return EnterEncounter(e);
                var babies = e.Enemies.OfType<BabyDollController>().ToList();
                var starts = babies.Select(b => b.transform.position).ToList();
                foreach (var toy in toys)
                    for (int k = 0; k < babies.Count; k++)
                    {
                        // 아기 감지 6m, 추적 해제 10m: 그 안에서 앨리스와 아기 사이에 들어올 수 있는 장난감만 본다.
                        if (Flat(toy.bounds.center, starts[k]) > 7f) continue;
                        var baby = babies[k];
                        string label = $"{e.Id} {baby.name} {toy.transform.parent.name} @ {toy.bounds.center:F1}";
                        if (!SpotBeside(toy, starts[k], new[] { 0f, 15f, -15f, 30f, -30f }, 0.6f, out Vector3 hide) || !SpotBeside(toy, starts[k], new[] { 90f, -90f, 110f, -110f, 70f, -70f }, 1.2f, out Vector3 side))
                        {
                            Debug.Log($"[Measure] {label}: nowhere to stand behind or beside it");
                            continue;
                        }
                        // 다른 적이 앞을 막고 줄을 서는 상황과 섞이지 않게 한 마리씩 본다(여러 마리 전투는 MagicForestFinalTuningTests).
                        foreach (var other in e.Enemies) other.gameObject.SetActive(other == baby);
                        Place(baby, starts[k]);
                        Teleport(starts[k] + baby.transform.forward * 3f, 0f); // 먼저 보이는 곳에서 추적을 시작하게 한다
                        yield return WaitUntil(() => baby.Brain.State != BabyDollState.Idle, 5f, "chase started");
                        Place(baby, starts[k]);
                        Teleport(hide, YawTo(hide, starts[k]));
                        yield return new WaitForSeconds(HideSeconds);
                        cases++;
                        float hidden = Flat(baby.transform.position, hide), best = float.MaxValue;
                        if (hidden > Reach(baby)) blocked++;
                        Teleport(side, YawTo(side, baby.transform.position));
                        yield return Approach(baby, d => best = d);
                        string blocker = best > Reach(baby) ? Blocker(baby, player.transform.position) : "-";
                        if (best > Reach(baby)) beside++;
                        float open = best;
                        if (best > Reach(baby))
                        {
                            Assert.That(OpenSpot(baby, out Vector3 clear), Is.True, label + ": no open spot around the baby");
                            Teleport(clear, YawTo(clear, baby.transform.position));
                            yield return Approach(baby, d => open = d);
                        }
                        string line = $"{label}: while hidden {hidden:F1} m, beside it {best:F1} m (blocked by {blocker}), in the open {open:F1} m ({baby.Brain.State})";
                        Debug.Log("[Measure] " + line);
                        TestContext.WriteLine(line);
                        if (open > Reach(baby)) stuck.Add(line);
                    }
                foreach (var enemy in e.Enemies) enemy.gameObject.SetActive(true);
                yield return ClearEncounter(e);
            }
            flow.Health.ReleaseDamageSuppression(this);
            TestContext.WriteLine($"{cases} cases, {blocked} blocked while hidden, {beside} blocked while beside the toy");
            Debug.Log($"[Measure] {cases} cases, {blocked} blocked while hidden, {beside} blocked while beside the toy");
            Assert.That(cases, Is.GreaterThan(5), "the toys near the encounters were really tested");
            Assert.That(stuck, Is.Empty, string.Join("\n", stuck));
        }

        IEnumerator Approach(BabyDollController baby, System.Action<float> closest)
        {
            float best = float.MaxValue;
            for (float t = 0f; t < ReturnSeconds && best > Reach(baby); t += Time.deltaTime)
            {
                yield return null;
                best = Mathf.Min(best, Flat(baby.transform.position, player.transform.position));
            }
            closest(best);
        }

        /// <summary>아기 몸통이 to까지 직선으로 갈 때 처음 막는 물체(없으면 "-"). 앨리스·적은 막는 것으로 보지 않는다.</summary>
        string Blocker(BabyDollController baby, Vector3 to)
        {
            Vector3 from = baby.transform.position, d = to - from;
            var body = baby.GetComponent<CharacterController>();
            float r = body.radius;
            var hit = Physics.CapsuleCastAll(from + Vector3.up * (r + 0.35f), from + Vector3.up * Mathf.Max(r + 0.35f, body.height - r), r * 0.9f, d.normalized, d.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                .Where(h => h.collider.GetComponentInParent<EncounterEnemy>() == null && !h.collider.transform.IsChildOf(player.transform)).OrderBy(h => h.distance).FirstOrDefault();
            return hit.collider == null ? "-" : hit.collider.transform.parent != null ? hit.collider.transform.parent.name + "/" + hit.collider.name : hit.collider.name;
        }

        bool OpenSpot(BabyDollController baby, out Vector3 spot)
        {
            Vector3 from = baby.transform.position;
            for (float dist = 3f; dist <= 5f; dist += 1f)
                for (int a = 0; a < 24; a++)
                {
                    Vector3 p = from + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * dist;
                    if (!Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(hit.point.y - from.y) > 0.5f || !recovery.IsPositionUsable(hit.point, out _) || Blocker(baby, hit.point) != "-") continue;
                    spot = hit.point;
                    return true;
                }
            spot = default;
            return false;
        }

        static void Place(BabyDollController baby, Vector3 feet)
        {
            var body = baby.GetComponent<CharacterController>();
            body.enabled = false;
            baby.transform.position = feet;
            body.enabled = true;
        }
    }
}
#endif
