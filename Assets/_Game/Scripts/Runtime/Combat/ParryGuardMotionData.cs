using System;
using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>막는 자세 후보 하나. 배열 순서는 <see cref="ParryGuardMotionData.upperPaths"/>, <see cref="ParryGuardMotionData.lowerPaths"/>와 같다.</summary>
    [Serializable]
    public struct ParryGuardPose
    {
        public string label;
        [Tooltip("막고 있는 자세: 뼈의 부모 기준 회전.")]
        public Quaternion[] holdUpper;
        public Quaternion[] holdLower;
        [Tooltip("적의 공격을 받아 밀린 자세.")]
        public Quaternion[] impactUpper;
        public Quaternion[] impactLower;
        [Tooltip("손 기준 숟가락 위치 m.")]
        public Vector3 holdWeapon;
        public Vector3 impactWeapon;
        [Tooltip("골반을 옮기는 거리 m(버티는 다리 자세와 함께 쓴다).")]
        public Vector3 holdHips;
        public Vector3 impactHips;
    }

    /// <summary>
    /// 앨리스가 숟가락으로 막는 동작의 자세와 시간. 모든 값은 [초안]이다. 패링 판정 시간(<see cref="ParryTuning"/>)과는 별개라 바꿔도 판정은 그대로다.
    /// 자세는 Blender에서 만든 값이다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/Combat/Parry Guard Motion", fileName = "ParryGuardMotion")]
    public sealed class ParryGuardMotionData : ScriptableObject
    {
        [Header("시간 [초안]")]
        [Tooltip("숟가락을 들어 올리는 시간 s.")]
        [Min(0f)] public float raise = 0.07f;
        [Tooltip("우클릭한 뒤 막는 자세를 유지하는 시간 s(들어 올리는 시간 포함).")]
        [Min(0f)] public float hold = 0.35f;
        [Tooltip("내리는 시간 s.")]
        [Min(0f)] public float lower = 0.22f;
        [Tooltip("공격이나 회피, 피격으로 끊길 때 내리는 시간 s.")]
        [Min(0f)] public float cancel = 0.08f;

        [Header("패링 성공 [초안]")]
        [Tooltip("밀리는 데 걸리는 시간 s. 슬로우모션 중에는 그만큼 천천히 보인다.")]
        [Min(0f)] public float impactIn = 0.035f;
        [Tooltip("밀린 자세에서 막는 자세로 돌아오는 시간 s.")]
        [Min(0f)] public float impactOut = 0.18f;
        [Tooltip("일반 패링에서 밀리는 정도. 1이면 퍼펙트와 같고 0이면 밀리지 않는다.")]
        [Range(0f, 1f)] public float guardedImpact = 0.4f;
        [Tooltip("성공한 뒤 막는 자세를 유지하는 시간 s.")]
        [Min(0f)] public float successHold = 0.3f;

        [Header("다리")]
        [Tooltip("이 속도 m/s 이상으로 움직이면 다리는 원래 걷기·달리기를 그대로 쓴다.")]
        [Min(0.01f)] public float legsFreeSpeed = 1f;

        [Header("자세 후보")]
        [Min(0)] public int defaultPose;
        public ParryGuardPose[] poses = Array.Empty<ParryGuardPose>();
        [Tooltip("Animator 오브젝트 기준 뼈 경로. 마지막은 숟가락(weapon) 뼈.")]
        public string[] upperPaths = Array.Empty<string>();
        public string[] lowerPaths = Array.Empty<string>();
        public string hipsPath = "Alice/hips";
    }
}
