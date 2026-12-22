using System;
using System.Collections.Generic;
using AlicesLastHope.Enemies;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 마력숲의 크로노 드롭(Step 15, DD-143). 언제 떨어뜨리고 복원할지는 <see cref="ForestFlow"/>가 정하고, 여기서는 기록·위치·오브젝트를 다룬다.
    /// 원본은 세션 인벤토리의 <see cref="ChronoLedger"/>다: 주운 적은 다시 떨어뜨리지 않고, 정리한 조우의 줍지 않은 드롭은 기록한 위치에 다시 놓는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestChronoDrops : MonoBehaviour
    {
        [SerializeField] ChronoDropTuning tuning;
        [SerializeField] ChronoDrop prefab;
        [SerializeField] PlayerInventory inventory;
        [SerializeField] PlayerController player;
        [SerializeField] FallRecovery recovery;

        static readonly Collider[] Overlaps = new Collider[32];
        static readonly RaycastHit[] Hits = new RaycastHit[16];
        readonly List<ChronoDrop> live = new();

        /// <summary>주웠을 때(수량).</summary>
        public event Action<int> Collected;

        public IReadOnlyList<ChronoDrop> Live => live;
        public ChronoDropTuning Tuning => tuning;

        /// <summary>실제 처치를 기록하고 떨어뜨린다. 이미 주웠거나 바닥에 있으면 아무것도 하지 않는다(null).</summary>
        public ChronoDrop DropFrom(string encounterId, int enemyIndex, EncounterEnemy enemy)
        {
            if (tuning == null || prefab == null || inventory == null || enemy == null) return null;
            string id = ChronoLedger.IdOf(encounterId, enemyIndex);
            int amount = tuning.AmountFor(enemy);
            Vector3 at = FindPlace(enemy.transform.position);
            return inventory.Model.Drops.TryRecord(id, amount, at) ? Spawn(id, amount, at) : null;
        }

        /// <summary>기록에 남은 드롭을 다시 놓는다(재시작 뒤). 이미 놓인 것은 건너뛴다.</summary>
        public void Restore()
        {
            if (inventory == null || prefab == null) return;
            foreach (var d in new List<ChronoLedger.Drop>(inventory.Model.Drops.Pending))
                if (!live.Exists(x => x != null && x.DropId == d.id)) Spawn(d.id, d.amount, d.position);
        }

        /// <summary>검수용 드롭: 기록하지 않으므로 실제 적의 일회성 보상에 영향이 없다.</summary>
        public ChronoDrop SpawnDev()
        {
            if (tuning == null || prefab == null || player == null) return null;
            return Spawn(null, tuning.devAmount, FindPlace(player.transform.position + player.transform.forward * 1.2f));
        }

        public void SetOffered(bool offered)
        {
            foreach (var d in live) if (d != null) d.Target.SetInteractable(offered);
        }

        ChronoDrop Spawn(string id, int amount, Vector3 at)
        {
            var drop = Instantiate(prefab, at, Quaternion.identity, transform);
            drop.name = "ChronoDrop_" + (id ?? "dev");
            drop.Setup(id, amount, tuning != null ? tuning.pickupRadius : 1.8f, Collect);
            live.Add(drop);
            return drop;
        }

        bool Collect(ChronoDrop drop)
        {
            if (drop == null || !live.Contains(drop) || inventory == null) return false;
            int amount = drop.IsDev ? (inventory.Model.AddChrono(drop.Amount) ? drop.Amount : 0) : inventory.Model.CollectDrop(drop.DropId);
            if (amount <= 0) return false;
            live.Remove(drop);
            Destroy(drop.gameObject);
            Collected?.Invoke(amount);
            return true;
        }

        // ------------------------------------------------------------------ 위치

        /// <summary>
        /// 쓰러진 자리 → 그 주변(0.7·1.4m) → 플레이어의 지금 자리 → 마지막 안전 접지 위치 순서로, 앨리스가 설 수 있는 지면을 찾는다.
        /// </summary>
        public Vector3 FindPlace(Vector3 origin)
        {
            if (TryGround(origin, origin.y, out var p)) return p;
            foreach (float r in new[] { 0.7f, 1.4f })
                for (int i = 0; i < 8; i++)
                {
                    var at = origin + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * r;
                    if (!WallBetween(origin, at) && TryGround(at, origin.y, out p)) return p;
                }
            if (player != null && TryGround(player.transform.position, player.transform.position.y, out p)) return p;
            if (recovery != null && recovery.HasSafePosition) return recovery.SafePosition;
            return player != null ? player.transform.position : origin;
        }

        /// <summary>at 아래의 걸을 수 있는 지면. 높이 차가 크거나, 벽·나무·지형에 막혔거나, 다른 드롭과 겹치면 false.</summary>
        bool TryGround(Vector3 at, float referenceY, out Vector3 ground)
        {
            ground = default;
            float delta = tuning != null ? tuning.maxHeightDelta : 1.5f;
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, referenceY + delta, at.z), Vector3.down, Hits, delta * 2f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            var normal = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                if (IsActor(Hits[i].collider) || Hits[i].distance >= best) continue;
                best = Hits[i].distance;
                normal = Hits[i].normal;
                ground = Hits[i].point;
            }
            if (best == float.MaxValue || normal.y < 0.7f) return false;
            // 앨리스 몸통 크기의 공간이 비어 있어야 가까이 가서 주울 수 있다.
            n = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * 0.55f, ground + Vector3.up * 1.3f, 0.3f, Overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!IsActor(Overlaps[i])) return false;
            foreach (var d in live) if (d != null && (d.transform.position - ground).sqrMagnitude < 0.36f) return false;
            return true;
        }

        /// <summary>쓰러진 자리와 옮길 자리 사이에 벽(투명벽 포함)이 있는지.</summary>
        bool WallBetween(Vector3 from, Vector3 to)
        {
            Vector3 start = from + Vector3.up * 0.9f, way = to - from;
            int n = Physics.RaycastNonAlloc(start, way.normalized, Hits, way.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!IsActor(Hits[i].collider)) return true;
            return false;
        }

        bool IsActor(Collider c) =>
            c == null || c.GetComponentInParent<EncounterEnemy>() != null || (player != null && c.transform.IsChildOf(player.transform));
    }
}
