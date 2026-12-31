using AlicesLastHope.Combat;
using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 아기 인형 패링 신호(노란 섬광). 상태 기계를 읽기만 하고 공격 시점은 바꾸지 않는다.
    /// 1타는 오른손, 2타는 왼손, 3타는 양손에서 켠다(Swing 클립 실측). 대상 앨리스에게 켜진 <see cref="PlayerParry"/>가 없으면 아무것도 하지 않는다.
    /// 실행 순서 +15: 인형 판단(+10) 다음. 손을 따라가는 일은 애니메이션이 끝난 LateUpdate에서 한다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(15)]
    [RequireComponent(typeof(BabyDollController))]
    public sealed class BabyDollParryFlash : MonoBehaviour
    {
        [Tooltip("손목에서 손끝 쪽으로 더 나가는 거리 m.")]
        [SerializeField, Min(0f)] float handTipOffset = 0.07f;
        [Tooltip("몸에 가리지 않게 카메라 쪽으로 당기는 거리 m.")]
        [SerializeField, Min(0f)] float towardCamera = 0.25f;

        sealed class Hand
        {
            public Transform bone, parent;
            public ParticleSystem effect, prefab;
            public ParticleSystem[] layers;
        }

        BabyDollController controller;
        PlayerHealth target;
        PlayerParry parry;
        readonly Hand right = new(), left = new();
        int flashedMask;

        /// <summary>지금까지 켠 섬광 수(3타 양손은 1회).</summary>
        public int FlashCount { get; private set; }

        void Awake()
        {
            controller = GetComponent<BabyDollController>();
            var animator = GetComponentInChildren<Animator>();
            Bind(right, animator, HumanBodyBones.RightHand);
            Bind(left, animator, HumanBodyBones.LeftHand);
        }

        static void Bind(Hand hand, Animator animator, HumanBodyBones bone)
        {
            hand.bone = animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null;
            hand.parent = hand.bone != null ? hand.bone.parent : null;
        }

        void OnDisable()
        {
            Stop(right);
            Stop(left);
            flashedMask = 0;
        }

        void OnDestroy()
        {
            if (right.effect != null) Destroy(right.effect.gameObject);
            if (left.effect != null) Destroy(left.effect.gameObject);
        }

        void Update()
        {
            var brain = controller.Brain;
            if (!brain.IsAttacking)
            {
                // 공격이 끊기거나 끝나면 남은 섬광도 끈다.
                if (flashedMask != 0) { Stop(right); Stop(left); flashedMask = 0; }
                return;
            }
            if (controller.Target != target)
            {
                target = controller.Target;
                parry = target != null ? target.GetComponent<PlayerParry>() : null;
            }
            if (parry == null || !parry.CanParry) return;
            var tuning = parry.Tuning;
            if (!TryGetFlash(brain, tuning.firstFlashLead, tuning.nextFlashLead, out int swing)) return;
            int bit = 1 << swing;
            if ((flashedMask & bit) != 0) return;
            flashedMask |= bit;
            if (tuning.hideFlashWhileInvulnerable && target.IsHitInvulnerable) return;
            float scale = swing == 0 ? tuning.firstFlashScale : tuning.nextFlashScale;
            float playback = swing == 0 ? 1f : tuning.nextFlashPlayback;
            if (swing != 1) Play(right, parry.Flash.prefab, scale, playback);
            if (swing != 0) Play(left, parry.Flash.prefab, scale, playback);
            FlashCount++;
        }

        /// <summary>
        /// 지금 섬광이 켜져 있어야 할 회차. 1타는 예고 중에도 켜진다. 2·3타는 자기 휘두르기가 시작된 뒤에만 켠다
        /// (앞 회차가 끝날 때 앨리스가 멀어지면 다음 회차가 없으므로, 오지 않을 공격을 미리 알리지 않는다).
        /// </summary>
        public static bool TryGetFlash(BabyDollBrain brain, float firstLead, float nextLead, out int swing)
        {
            swing = 0;
            var t = brain.Tuning;
            if (t == null) return false;
            if (brain.State == BabyDollState.Windup)
                return t.windup - brain.StateTime + t.HitWindow(0).x <= firstLead;
            if (brain.State != BabyDollState.Swing) return false;
            swing = brain.SwingIndex;
            var window = t.HitWindow(swing);
            return brain.StateTime < window.y && window.x - brain.StateTime <= (swing == 0 ? firstLead : nextLead);
        }

        void Play(Hand hand, ParticleSystem prefab, float scale, float playback)
        {
            if (prefab == null || hand.bone == null) return;
            if (hand.effect == null || hand.prefab != prefab)
            {
                if (hand.effect != null) Destroy(hand.effect.gameObject);
                hand.effect = Instantiate(prefab);
                hand.prefab = prefab;
                hand.layers = hand.effect.GetComponentsInChildren<ParticleSystem>();
            }
            hand.effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            hand.effect.transform.localScale = Vector3.one * scale;
            foreach (var layer in hand.layers)
            {
                var main = layer.main;
                main.simulationSpeed = playback;
            }
            Follow(hand);
            hand.effect.Play(true);
        }

        static void Stop(Hand hand)
        {
            if (hand.effect != null) hand.effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void LateUpdate()
        {
            Follow(right);
            Follow(left);
        }

        void Follow(Hand hand)
        {
            if (hand.effect == null || hand.bone == null) return;
            Vector3 point = hand.bone.position;
            if (hand.parent != null) point += (point - hand.parent.position).normalized * handTipOffset;
            var cam = Camera.main;
            if (cam != null) point = Vector3.MoveTowards(point, cam.transform.position, towardCamera);
            hand.effect.transform.position = point;
        }
    }
}
