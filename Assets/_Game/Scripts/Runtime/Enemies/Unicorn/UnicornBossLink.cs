using System;
using AliceProto;
using AlicesLastHope.Combat;
using AlicesLastHope.Player;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 기획자의 유니콘 보스(<see cref="UnicornBoss"/>)와 게임의 피해 계약을 잇는다(Step 21-1). AI·판정·HP는 모두 원본이 가지고, 여기서는 옮기기만 한다.
    /// <list type="bullet">
    /// <item>앨리스 → 보스: <see cref="IDamageable"/>로 받아 <see cref="UnicornBoss.TakeDamage"/>에 넘긴다. 특수 패턴 무적과 그로기 2배는 원본이 처리한다.</item>
    /// <item>보스 → 앨리스: <see cref="UnicornBossTarget.customHit"/>에서 <see cref="PlayerHealth.TryApplyDamage"/>를 부르고, 실제로 피해가 들어갔을 때만 "맞음"을 돌려준다.</item>
    /// <item>공격마다(돌진은 한 번마다) 새 공격 번호를 받으므로 한 공격이 두 번 피해를 줄 수 없다. 밀림은 기존 피격 시스템만 쓴다.</item>
    /// <item>피격 상자는 일반 충돌체라 앨리스의 공격에 맞는다. 앨리스 몸과의 물리 충돌은 꺼서 빠르게 지나가는 보스에 튕기지 않는다.</item>
    /// </list>
    /// 패링을 나중에 넣는다면 <see cref="OnBossHit"/>에서 피해를 주기 직전이 연결 지점이다(Docs/Systems/UnicornBoss.md).
    /// </summary>
    [DefaultExecutionOrder(-60)] // 앨리스 이동(-50) 전에 충돌 제외를 확인한다
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnicornBoss))]
    public sealed class UnicornBossLink : MonoBehaviour, IDamageable
    {
        public enum Attack { None, Horn, FrontLeg, HindLeg, Dash, WakeSpin }

        [SerializeField] UnicornBoss boss;
        [SerializeField] PlayerHealth player;
        [SerializeField] UnicornBossTarget target;

        readonly RecentAttackSet recent = new();
        CharacterController playerBody;
        PlayerController playerController;
        int attackId;
        bool subscribed;

        /// <summary>보스 HP가 바뀜(현재, 최대). 시작·다시 시작 때도 한 번 보낸다.</summary>
        public event Action<int, int> HpChanged;
        /// <summary>HP가 0이 된 순간.</summary>
        public event Action Defeated;
        /// <summary>쓰러지는 동작까지 끝남.</summary>
        public event Action Collapsed;
        /// <summary>보스 공격 판정이 앨리스에 닿은 결과. 무적으로 무시된 프레임에도 보낸다.</summary>
        public event Action<Attack, DamageInfo, DamageResult> PlayerHitResolved;

        public UnicornBoss Boss => boss;
        public PlayerHealth Player => player;
        public Attack CurrentAttack { get; private set; }
        public int CurrentAttackId => attackId;
        public DamageResult LastResult { get; private set; } = DamageResult.Invalid;
        public bool IsAlive => boss != null && boss.Fighting && boss.hp > 0;
        public Vector3 AimPoint => transform.position + Vector3.up * (0.5f * boss.bossScale);

        public void Configure(UnicornBoss b, PlayerHealth health, UnicornBossTarget t)
        {
            boss = b;
            player = health;
            target = t;
            boss.target = t;
        }

        void Awake()
        {
            playerBody = player.GetComponent<CharacterController>();
            playerController = player.GetComponent<PlayerController>();
        }

        void OnEnable()
        {
            if (subscribed) return;
            subscribed = true;
            target.customHit = OnBossHit;
            boss.onEvent += OnBossEvent;
            boss.onHpChanged.AddListener(OnHpChanged);
            boss.onDefeated.AddListener(OnDefeated);
            boss.onCollapsed.AddListener(OnCollapsed);
            playerController.Teleported += IgnoreBody;
        }

        void OnDisable()
        {
            if (!subscribed) return;
            subscribed = false;
            if (target != null) target.customHit = null;
            boss.onEvent -= OnBossEvent;
            boss.onHpChanged.RemoveListener(OnHpChanged);
            boss.onDefeated.RemoveListener(OnDefeated);
            boss.onCollapsed.RemoveListener(OnCollapsed);
            if (playerController != null) playerController.Teleported -= IgnoreBody;
            CurrentAttack = Attack.None;
        }

        void Update() => IgnoreBody();

        /// <summary>충돌 제외는 충돌체를 껐다 켜면(보스 재시작, 앨리스 순간 이동) 풀리므로 풀렸을 때마다 다시 건다.</summary>
        void IgnoreBody()
        {
            var box = boss.HitBox;
            if (box == null || playerBody == null || !box.enabled || !playerBody.enabled || !box.gameObject.activeInHierarchy || !playerBody.gameObject.activeInHierarchy) return;
            if (!Physics.GetIgnoreCollision(box, playerBody)) Physics.IgnoreCollision(box, playerBody, true);
        }

        // ------------------------------------------------------------------ 보스 → 앨리스

        void OnBossEvent(string e)
        {
            switch (e)
            {
                case "horn:warn": Begin(Attack.Horn); break;
                case "swipe:snort": Begin(Attack.FrontLeg); break;
                case "spin:warn": Begin(Attack.HindLeg); break;
                case "dash:warn": Begin(Attack.Dash); break; // 돌진 한 번마다
                case "groggy:end": Begin(Attack.WakeSpin); break;
            }
        }

        void Begin(Attack attack)
        {
            CurrentAttack = attack;
            attackId = AttackIds.Next();
        }

        /// <summary>원본 판정이 앨리스에 닿은 프레임마다 불린다. true를 돌려주면 원본은 이 공격의 판정을 끝낸다.</summary>
        bool OnBossHit(int damage)
        {
            if (!boss.Fighting) return false;
            Vector3 origin = player.transform.position - boss.knockDir; // 원본이 정한 방향으로 밀리게 기준점을 반대쪽에 둔다
            var info = new DamageInfo(damage, gameObject, origin, attackId, boss.knockDistance);
            var result = player.TryApplyDamage(info);
            PlayerHitResolved?.Invoke(CurrentAttack, info, result);
            return result == DamageResult.Applied || result == DamageResult.Killed;
        }

        // ------------------------------------------------------------------ 앨리스 → 보스

        public DamageResult TryApplyDamage(in DamageInfo info) => LastResult = Resolve(info);

        DamageResult Resolve(in DamageInfo info)
        {
            if (info.amount <= 0) return DamageResult.Invalid;
            if (boss.Dead) return DamageResult.IgnoredDead;
            if (!boss.Fighting) return DamageResult.IgnoredDisabled;
            if (!recent.CanRegister(info.source, info.attackId)) return DamageResult.IgnoredDuplicate;
            if (boss.invincible) return DamageResult.IgnoredInvulnerable;
            recent.TryRegister(info.source, info.attackId);
            boss.TakeDamage(info.amount);
            return boss.Dead || boss.hp <= 0 ? DamageResult.Killed : DamageResult.Applied;
        }

        void OnHpChanged(float _)
        {
            IgnoreBody(); // 원본이 피격 상자를 켠 직후에 불린다
            HpChanged?.Invoke(boss.hp, boss.maxHp);
        }

        void OnDefeated() => Defeated?.Invoke();
        void OnCollapsed() => Collapsed?.Invoke();
    }
}
