using System;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using UnityEngine;

namespace AlicesLastHope.Forest
{
    /// <summary>
    /// 마력숲 잡몹 조우 한 곳(Step 11 D4). 안정 식별자·진입 구역·입구 체크포인트·아기 인형 목록을 가진다.
    /// 아기 인형은 빌더가 자식으로 미리 배치하고 꺼 둔다. 진입(<see cref="Activate"/>) 때 켜고 플레이어를 대상으로 정한다.
    /// 정리는 목록의 아기 인형이 모두 실제로 쓰러졌을 때(<see cref="BabyDollController.Defeated"/>) 한 번 확정한다.
    /// 비활성화·파괴는 처치가 아니다. 진행 상태는 <see cref="ForestFlow"/>가 들고, 이 컴포넌트는 씬 안의 적만 다룬다.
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
        [Tooltip("이 조우의 아기 인형(빌더가 배치, 처음에는 꺼져 있음).")]
        [SerializeField] List<BabyDollController> enemies = new();

        readonly HashSet<BabyDollController> defeated = new();
        bool active;

        public string Id => encounterId;
        public BoxCollider Zone => zone;
        public Transform Checkpoint => checkpoint;
        public IReadOnlyList<BabyDollController> Enemies => enemies;
        public bool IsActive => active;
        public bool IsCleared { get; private set; }
        public int DefeatedCount => defeated.Count;
        public int EnemyCount => enemies.Count;

        /// <summary>모든 아기 인형을 처치한 순간 한 번.</summary>
        public event Action<ForestEncounter> Cleared;

        internal void Configure(string id, BoxCollider zoneCollider, Transform checkpointMarker, List<BabyDollController> list)
        {
            encounterId = id;
            zone = zoneCollider;
            checkpoint = checkpointMarker;
            enemies = list ?? new List<BabyDollController>();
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
            if (CountLiving() == 0) Complete(); // 목록이 비었거나 모두 이미 쓰러졌으면 바로 정리
            return true;
        }

        int CountLiving()
        {
            int n = 0;
            foreach (var e in enemies) if (e != null && !defeated.Contains(e)) n++;
            return n;
        }

        void OnDefeated(BabyDollController doll)
        {
            if (!active || IsCleared || doll == null || !enemies.Contains(doll)) return;
            defeated.Add(doll);
            if (CountLiving() == 0) Complete(); // 빠진 참조(null)는 세지 않는다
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
