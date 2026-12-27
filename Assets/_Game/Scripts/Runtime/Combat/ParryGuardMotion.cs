using System;
using AlicesLastHope.Player;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 앨리스가 숟가락을 들어 막는 동작(시험 기능, 표시만). 패링이 받아들여지면 들고, 잠깐 유지한 뒤 내린다. 성공하면 뒤로 밀리고, 일반 패링은 퍼펙트보다 작게 밀린다.
    /// <list type="bullet">
    /// <item>Animator가 자세를 계산한 뒤(LateUpdate) 상체 뼈 위에 막는 자세를 섞는다. Animator Controller와 원본 클립은 바꾸지 않는다.</item>
    /// <item>서 있으면 다리도 버티는 자세가 되고, 움직이면 다리는 걷기·달리기를 그대로 쓴다.</item>
    /// <item>판정, 이동, <see cref="PlayerCombat.State"/>에는 영향을 주지 않는다.</item>
    /// <item>실행 순서 30: 평소 숟가락을 숨기는 <see cref="PlayerWeaponVisual"/>(20) 다음이라 막는 동안에만 숟가락을 보이게 한다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(30)]
    [RequireComponent(typeof(PlayerParry), typeof(PlayerCombat))]
    public sealed class ParryGuardMotion : MonoBehaviour
    {
        [SerializeField] ParryGuardMotionData data;

        /// <summary>뼈 하나. Animator가 이번 프레임에 뼈를 다시 쓰지 않았으면 지난번에 기억한 원래 회전을 쓴다(섞은 값이 쌓이지 않게).</summary>
        struct Bone
        {
            public Transform transform;
            public Quaternion source, written;
            public bool hasWritten;

            public void Blend(Quaternion target, float weight)
            {
                var current = transform.localRotation;
                if (!hasWritten || !current.Equals(written)) source = current;
                transform.localRotation = Quaternion.Slerp(source, target, weight);
                written = transform.localRotation;
                hasWritten = true;
            }
        }

        struct Offset
        {
            Vector3 source, written;
            bool hasWritten;

            public Vector3 Source(Vector3 current)
            {
                if (!hasWritten || !current.Equals(written)) source = current;
                return source;
            }

            public void Wrote(Vector3 value) { written = value; hasWritten = true; }
            public void Clear() => hasWritten = false;
        }

        readonly ParryGuardTimeline timeline = new();
        PlayerParry parry;
        PlayerCombat combat;
        PlayerController controller;
        PlayerWeaponVisual weaponVisual;
        Bone[] upper, lower;
        Transform hips, weapon;
        Offset hipsPosition, weaponPosition, weaponScale;
        float legs;
        int poseIndex = -1;
        bool showing;

        public ParryGuardMotionData Data => data;
        public bool IsGuarding => timeline.IsActive;
        /// <summary>지금 고른 후보. 실행 중에 바꿔도 데이터 에셋은 바뀌지 않는다.</summary>
        public int PoseIndex
        {
            get => Wrap(poseIndex < 0 ? data.defaultPose : poseIndex, data.poses.Length);
            set => poseIndex = Wrap(value, data.poses.Length);
        }
        public string PoseLabel => data != null && data.poses.Length > 0 ? data.poses[PoseIndex].label : "-";

        public void Configure(ParryGuardMotionData value) => data = value;

        void Awake()
        {
            parry = GetComponent<PlayerParry>();
            combat = GetComponent<PlayerCombat>();
            controller = GetComponent<PlayerController>();
            weaponVisual = GetComponentInChildren<PlayerWeaponVisual>(true);
        }

        void OnEnable()
        {
            if (!Bind()) { enabled = false; return; }
            parry.Pressed += OnPressed;
            parry.Parried += OnParried;
            parry.Guarded += OnGuarded;
        }

        void OnDisable()
        {
            parry.Pressed -= OnPressed;
            parry.Parried -= OnParried;
            parry.Guarded -= OnGuarded;
            timeline.Stop();
            Finish();
        }

        bool Bind()
        {
            var animator = GetComponentInChildren<Animator>(true);
            if (data == null || data.poses.Length == 0 || animator == null) return Fail("데이터나 Animator가 없습니다.");
            var root = animator.transform;
            hips = root.Find(data.hipsPath);
            upper = Find(root, data.upperPaths);
            lower = Find(root, data.lowerPaths);
            if (hips == null || upper == null || lower == null || upper.Length == 0) return Fail("모델에서 뼈를 찾지 못했습니다.");
            weapon = upper[upper.Length - 1].transform;
            foreach (var p in data.poses)
                if (p.holdUpper.Length != upper.Length || p.impactUpper.Length != upper.Length || p.holdLower.Length != lower.Length || p.impactLower.Length != lower.Length)
                    return Fail($"'{p.label}' 자세의 뼈 개수가 맞지 않습니다.");
            return true;
        }

        bool Fail(string reason)
        {
            Debug.LogError("[ParryGuardMotion] " + reason, this);
            return false;
        }

        static Bone[] Find(Transform root, string[] paths)
        {
            var bones = new Bone[paths.Length];
            for (int i = 0; i < paths.Length; i++)
                if ((bones[i].transform = root.Find(paths[i])) == null) return null;
            return bones;
        }

        void OnPressed(ParryReject reject)
        {
            if (reject != ParryReject.None) return;
            if (!timeline.IsActive) legs = LegsTarget();
            timeline.Press(data);
        }

        void OnParried(GameObject attacker) => timeline.Hit(data);

        /// <summary>일반 패링: 퍼펙트보다 작게 밀린다.</summary>
        void OnGuarded(GameObject attacker) => timeline.Hit(data, data.guardedImpact);

        float LegsTarget()
        {
            if (controller == null) return 0f;
            return controller.HasSupport ? 1f - Mathf.Clamp01(controller.LocomotionSpeed / data.legsFreeSpeed) : 0f;
        }

        void LateUpdate()
        {
            if (!timeline.IsActive) return;
            if (combat.State != CombatAction.None || !combat.CombatAllowed) timeline.Cancel(data);
            timeline.Tick(data, Time.deltaTime);
            if (!timeline.IsActive) { Finish(); return; }

            var pose = data.poses[PoseIndex];
            float w = timeline.Weight, k = timeline.Impact;
            legs = Mathf.MoveTowards(legs, LegsTarget(), Time.deltaTime / 0.1f);
            float lw = w * legs;

            Vector3 hipsSource = hipsPosition.Source(hips.localPosition);
            hips.localPosition = hipsSource + Vector3.Lerp(pose.holdHips, pose.impactHips, k) * lw;
            hipsPosition.Wrote(hips.localPosition);
            Blend(lower, pose.holdLower, pose.impactLower, k, lw);
            Blend(upper, pose.holdUpper, pose.impactUpper, k, w);
            ShowWeapon(pose, w, k);
        }

        static void Blend(Bone[] bones, Quaternion[] hold, Quaternion[] impact, float k, float weight)
        {
            for (int i = 0; i < bones.Length; i++) bones[i].Blend(Quaternion.Slerp(hold[i], impact[i], k), weight);
        }

        /// <summary>평소 숟가락 뼈의 크기는 0이다. 드는 동안 손에서 커지게 한다(공격할 때와 같은 방식).</summary>
        void ShowWeapon(in ParryGuardPose pose, float w, float k)
        {
            Vector3 position = weaponPosition.Source(weapon.localPosition), scale = weaponScale.Source(weapon.localScale);
            weapon.localPosition = Vector3.Lerp(position, Vector3.Lerp(pose.holdWeapon, pose.impactWeapon, k), w);
            weapon.localScale = Vector3.Max(scale, Vector3.one * Mathf.Clamp01(w * 1.6f));
            weaponPosition.Wrote(weapon.localPosition);
            weaponScale.Wrote(weapon.localScale);
            if (weaponVisual == null || (!showing && !weaponVisual.HasWeaponItem)) return;
            showing = true;
            foreach (var r in weaponVisual.Renderers)
                if (r != null) r.forceRenderingOff = false;
        }

        void Finish()
        {
            Clear(upper);
            Clear(lower);
            hipsPosition.Clear();
            weaponPosition.Clear();
            weaponScale.Clear();
            if (!showing) return;
            showing = false;
            if (weaponVisual == null) return;
            foreach (var r in weaponVisual.Renderers)
                if (r != null) r.forceRenderingOff = !weaponVisual.Visible;
        }

        static void Clear(Bone[] bones)
        {
            if (bones == null) return;
            for (int i = 0; i < bones.Length; i++) bones[i].hasWritten = false;
        }

        static int Wrap(int i, int count) => count > 0 ? ((i % count) + count) % count : 0;
    }
}
