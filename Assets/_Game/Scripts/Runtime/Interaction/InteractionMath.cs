using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.Interaction
{
    /// <summary>후보 하나의 판정 결과(선택 계산용). 순수 값이라 EditMode에서 그대로 검증한다.</summary>
    public struct InteractionCandidate
    {
        /// <summary>안정적인 동점 해소 기준(보통 Instance ID).</summary>
        public int id;
        /// <summary>카메라 정면과 카메라→시선 기준점 사이 각도(도). 시선 판정을 생략하는 대상도 같은 값으로 순서를 정한다.</summary>
        public float aimAngle;
        /// <summary>플레이어 발과 접근 중심 사이 수평 거리(m).</summary>
        public float horizontalDistance;
    }

    /// <summary>
    /// 공통 상호작용(5단계, DD-060·DD-061)의 순수 계산: 접근 원기둥(TD-06), 카메라 시선 허용각, 화면 안, 플레이어 뒤쪽 제외, 후보 우선순위와 선택 유지.
    /// 물리·씬 상태를 읽지 않는다(가시선 Raycast는 <see cref="PlayerInteractor"/>가 한다).
    /// </summary>
    public static class InteractionMath
    {
        /// <summary>
        /// 플레이어 발이 접근 원기둥 안인지. 수평 거리 ≤ radius, 높이 차(발 − 중심)가 −heightBelow ~ +heightAbove(경계 포함).
        /// 카메라와 대상 거리는 쓰지 않는다.
        /// </summary>
        public static bool InCylinder(Vector3 feet, Vector3 center, float radius, float heightBelow, float heightAbove)
        {
            float dx = feet.x - center.x, dz = feet.z - center.z;
            if (dx * dx + dz * dz > radius * radius) return false;
            float dy = feet.y - center.y;
            return dy >= -heightBelow && dy <= heightAbove;
        }

        public static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>카메라 정면과 카메라→point 방향 사이 각도(도, 0~180). point가 카메라 위치와 같으면 180(유효하지 않음).</summary>
        public static float AimAngle(Vector3 cameraPosition, Vector3 cameraForward, Vector3 point)
        {
            Vector3 d = point - cameraPosition;
            if (d.sqrMagnitude < 1e-8f || cameraForward.sqrMagnitude < 1e-8f) return 180f;
            return Vector3.Angle(cameraForward, d);
        }

        /// <summary>
        /// 뷰포트 좌표(카메라 WorldToViewportPoint 결과)가 카메라 앞(near clip 너머)이고 화면 안(0~1)인지.
        /// </summary>
        public static bool InView(Vector3 viewport, float nearClip)
        {
            return viewport.z > nearClip && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }

        /// <summary>
        /// 대상이 플레이어보다 카메라 쪽(뒤쪽)에 있지 않은지. 카메라의 수평 정면으로 투영한 깊이가
        /// 플레이어 깊이 − tolerance 이상이면 앞쪽(허용)이다. 수평 투영이라 카메라 상하 회전이나 대상의 높이 차가 결과를 바꾸지 않는다.
        /// 카메라가 거의 수직으로 내려다보면(수평 정면이 없으면) 판정을 생략한다(허용).
        /// </summary>
        public static bool NotBehindPlayer(Vector3 cameraPosition, Vector3 cameraForward, Vector3 playerPoint, Vector3 targetPoint, float tolerance)
        {
            Vector3 f = new(cameraForward.x, 0f, cameraForward.z);
            if (f.sqrMagnitude < 1e-6f) return true;
            f.Normalize();
            float playerDepth = Vector3.Dot(new Vector3(playerPoint.x - cameraPosition.x, 0f, playerPoint.z - cameraPosition.z), f);
            float targetDepth = Vector3.Dot(new Vector3(targetPoint.x - cameraPosition.x, 0f, targetPoint.z - cameraPosition.z), f);
            return targetDepth >= playerDepth - tolerance;
        }

        /// <summary>a가 b보다 우선인지: 각도 작은 쪽 → 수평 거리 가까운 쪽 → id 작은 쪽(완전 결정적).</summary>
        public static bool IsBetter(in InteractionCandidate a, in InteractionCandidate b)
        {
            if (a.aimAngle != b.aimAngle) return a.aimAngle < b.aimAngle;
            if (a.horizontalDistance != b.horizontalDistance) return a.horizontalDistance < b.horizontalDistance;
            return a.id < b.id;
        }

        /// <summary>
        /// 유효 후보 중 하나를 고른다(없으면 −1). currentId가 후보 안에 있고(= 아직 모든 조건을 만족) 그 각도가 최선 후보 각도 + switchMargin 이하이면
        /// 현재 대상을 유지한다. 현재 대상이 후보에 없으면(조건을 벗어남) 유지하지 않는다. 반환값은 candidates의 인덱스.
        /// </summary>
        public static int Select(IReadOnlyList<InteractionCandidate> candidates, int currentId, bool hasCurrent, float switchMarginDegrees)
        {
            int best = -1, current = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (best < 0 || IsBetter(c, candidates[best])) best = i;
                if (hasCurrent && c.id == currentId) current = i;
            }
            if (best < 0) return -1;
            if (current >= 0 && current != best && candidates[current].aimAngle <= candidates[best].aimAngle + Mathf.Max(0f, switchMarginDegrees))
                return current;
            return best;
        }
    }
}
