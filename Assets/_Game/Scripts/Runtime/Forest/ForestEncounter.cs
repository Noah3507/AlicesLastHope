using System;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 마력숲 잡몹 조우 한 곳(Step 11 D4). 안정 식별자·진입 구역·입구 체크포인트·적 목록을 가진다.
    /// 적은 빌더가 자식으로 미리 배치하고 꺼 둔다. 진입(<see cref="Activate"/>) 때 켜고 플레이어를 대상으로 정한다.
    /// 정리는 목록의 적(아기 인형·오뚝이)이 모두 실제로 쓰러졌을 때(<see cref="EncounterEnemy.Defeated"/>) 한 번 확정한다.
    /// 비활성화·파괴는 처치가 아니다. 처치 기록 없이 사라진 적이 있으면 정리·보상을 주지 않는다(조우를 건너뛸 수 있고 체크포인트 재시작이 되살리므로 진행은 막히지 않는다, Step 14). 진행 상태는 <see cref="ForestFlow"/>가 들고, 이 컴포넌트는 씬 안의 적만 다룬다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestEncounter : MonoBehaviour
    {
        [Tooltip("안정 식별자(세션 기록 키). 바꾸면 이전 세션 기록과 연결이 끊긴다.")]
        [SerializeField] string encounterId;
        [Tooltip("진입 구역(트리거 레이어 2, 위치 판정에 쓴다).")]
        [SerializeField] BoxCollider zone;
        [Tooltip("입구 체크포인트(재시작 위치·방향, D2). 구역 바로 앞 경로 위.")]
        [SerializeField] Transform checkpoint;
        [Tooltip("이 조우의 적(빌더가 배치, 처음에는 꺼져 있음).")]
        [SerializeField] List<EncounterEnemy> enemies = new();

        readonly HashSet<EncounterEnemy> defeated = new();
        bool active, warnedMissing;

        public string Id => encounterId;
        public BoxCollider Zone => zone;
        public Transform Checkpoint => checkpoint;
        public IReadOnlyList<EncounterEnemy> Enemies => enemies;
        public bool IsActive => active;
        public bool IsCleared { get; private set; }
        public int DefeatedCount => defeated.Count;
        public int EnemyCount => enemies.Count;

        /// <summary>적 하나를 실제로 처치한 순간(목록 순번 포함). 마지막 적도 <see cref="Cleared"/>보다 먼저 온다(드롭 기록이 정리 확정보다 먼저, DD-143).</summary>
        public event Action<ForestEncounter, int, EncounterEnemy> EnemyDefeated;
        /// <summary>모든 적을 처치한 순간 한 번.</summary>
        public event Action<ForestEncounter> Cleared;

        internal void Configure(string id, BoxCollider zoneCollider, Transform checkpointMarker, List<EncounterEnemy> list)
        {
            encounterId = id;
            zone = zoneCollider;
            checkpoint = checkpointMarker;
            enemies = list ?? new List<EncounterEnemy>();
        }

        void Awake()
        {
            // 아직 진입하지 않은 조우의 적은 보이지 않고 움직이지 않는다(빌더 저장값이 켜져 있어도 맞춘다).
            if (!active) SetEnemiesActive(false);
        }

        void OnDestroy()
        {
            foreach (var e in enemies) if (e != null) e.Defeated -= OnDefeated;
        }

        /// <summary>이미 정리된 조우(세션 기록): 적을 꺼 둔 채 다시 만들지 않는다(D2).</summary>
        public void MarkAlreadyCleared()
        {
            IsCleared = true;
            active = false;
            SetEnemiesActive(false);
        }

        /// <summary>진입: 적을 켜고 대상을 정한다. 이미 진행 중이거나 정리됐으면 false.</summary>
        public bool Activate(PlayerHealth target)
        {
            if (active || IsCleared) return false;
            active = true;
            foreach (var e in enemies)
            {
                if (e == null) continue;
                e.Defeated -= OnDefeated;
                e.Defeated += OnDefeated;
                e.gameObject.SetActive(true);
                if (target != null) e.SetTarget(target);
            }
            if (AllDefeated()) Complete(); // 목록이 비었거나 모두 이미 쓰러졌으면 바로 정리
            return true;
        }

        /// <summary>목록의 모든 적에 처치 기록이 있는지. 페이드 뒤 파괴된 적도 기록으로 센다(참조 비교). 기록 없이 사라진 적은 처치가 아니다.</summary>
        bool AllDefeated()
        {
            foreach (var e in enemies) if (e is null || !defeated.Contains(e)) return false;
            return true;
        }

        void OnDefeated(EncounterEnemy enemy)
        {
            if (!active || IsCleared || enemy == null || !enemies.Contains(enemy)) return;
            if (!defeated.Add(enemy)) return;
            try { EnemyDefeated?.Invoke(this, enemies.IndexOf(enemy), enemy); }
            catch (Exception e) { Debug.LogException(e, this); }
            if (AllDefeated()) Complete();
        }

        void Update()
        {
            if (!active || warnedMissing) return;
            foreach (var e in enemies)
            {
                if (e != null || (e is not null && defeated.Contains(e))) continue;
                warnedMissing = true;
                Debug.LogWarning($"[ForestEncounter] '{encounterId}': an enemy disappeared without being defeated; this encounter will not clear or reward until the checkpoint restart.", this);
                return;
            }
        }

        void Complete()
        {
            if (IsCleared) return;
            IsCleared = true;
            active = false;
            try { Cleared?.Invoke(this); }
            catch (Exception e) { Debug.LogException(e, this); }
        }

        void SetEnemiesActive(bool on)
        {
            foreach (var e in enemies) if (e != null && e.gameObject.activeSelf != on) e.gameObject.SetActive(on);
        }

        /// <summary>개발 도구: 살아 있는 적을 모두 쓰러뜨린다(실제 피해 경로, 처치로 센다).</summary>
        public int DevKillAll(GameObject source)
        {
            int n = 0;
            foreach (var e in enemies)
            {
                if (e == null || defeated.Contains(e) || !e.gameObject.activeInHierarchy || e.Health == null || !e.Health.IsAlive) continue;
                var r = e.Health.TryApplyDamage(new DamageInfo(e.Health.Current + 1000, source, e.transform.position, -1, 0f));
                if (r == DamageResult.Applied || r == DamageResult.Killed) n++;
            }
            return n;
        }

        public override string ToString() => $"{encounterId} active={active} cleared={IsCleared} defeated={defeated.Count}/{enemies.Count}";
    }
}
