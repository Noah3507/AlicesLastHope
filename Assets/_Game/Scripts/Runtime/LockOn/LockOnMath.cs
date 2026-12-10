using System.Collections.Generic;
using UnityEngine;

namespace AlicesLastHope.LockOn
{
    /// <summary>락온 후보 한 개의 판정 결과. 화면 좌표는 Camera.WorldToViewportPoint 값(0~1, z = 카메라 앞 거리)이다.</summary>
    public struct LockOnCandidate
    {
        /// <summary>일관된 동점 처리용 식별자(InstanceID).</summary>
        public int id;
        public Vector3 viewport;
        /// <summary>앨리스 가슴 기준점과 대상 기준점 사이 3D 거리 m.</summary>
        public float distance;
        /// <summary>카메라 앞에 있다(viewport.z가 근접 평면보다 크다). 뒤에 있으면 viewport x·y는 의미가 없다.</summary>
        public bool inFront;
        /// <summary>카메라 앞이고 화면(0~1) 안이다.</summary>
        public bool onScreen;
        /// <summary>카메라 정면과 대상 방향 사이 각도 deg. 화면 밖 후보 정렬용.</summary>
        public float offAxisAngle;
    }

    /// <summary>
    /// 락온 대상 선택·전환, 해제 타이머, 카메라 상하 각도 계산. MonoBehaviour·물리와 무관한 순수 함수이며 EditMode에서 검증한다.
    /// 대상 기준 이동 계산은 <see cref="AlicesLastHope.Player.LocomotionMath"/>에 있다.
    /// </summary>
    public static class LockOnMath
    {
        /// <summary>화면 중심 거리·화면 x 비교의 동점 허용 오차(화면 높이 비율). 1080p에서 약 0.1px.</summary>
        public const float ScreenEpsilon = 1e-4f;
        /// <summary>3D 거리 동점 허용 오차 m.</summary>
        public const float DistanceEpsilon = 1e-3f;
        /// <summary>타이머 비교 허용 오차 s. 프레임 시간 누적의 부동소수점 오차로 경계 프레임이 하나 밀리지 않게 한다.</summary>
        public const float TimerEpsilon = 1e-4f;

        public static bool IsOnScreen(Vector3 viewport, float nearPlane)
            => viewport.z > nearPlane && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;

        /// <summary>
        /// 화면 중심까지의 거리를 화면 높이 단위로 계산한다. 가로 차이에 종횡비를 곱해 실제 픽셀 거리 / 화면 높이와 같게 만든다.
        /// </summary>
        public static float ScreenCenterDistance(Vector3 viewport, float aspect)
        {
            float dx = (viewport.x - 0.5f) * aspect;
            float dy = viewport.y - 0.5f;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// 최초 락온 대상. 화면 안 후보 중 화면 중심에 가장 가까운 후보, 같으면 3D 거리가 가까운 후보, 그래도 같으면 id가 작은 후보.
        /// 화면 안 후보가 없으면 화면 밖 허용 후보(호출자가 미리 걸러 넣은 화면 밖 후보) 중 카메라 정면과 각도가 작은 후보를 고른다(임시 Q-026).
        /// 화면 뒤 후보의 투영 좌표는 쓰지 않는다. 없으면 -1.
        /// </summary>
        public static int SelectInitial(IReadOnlyList<LockOnCandidate> candidates, float aspect)
        {
            int best = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!candidates[i].onScreen) continue;
                if (best < 0 || CompareInitial(candidates[i], candidates[best], aspect) < 0) best = i;
            }
            if (best >= 0) return best;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].onScreen) continue;
                if (best < 0 || CompareOffscreen(candidates[i], candidates[best]) < 0) best = i;
            }
            return best;
        }

        static int CompareInitial(in LockOnCandidate a, in LockOnCandidate b, float aspect)
        {
            float da = ScreenCenterDistance(a.viewport, aspect), db = ScreenCenterDistance(b.viewport, aspect);
            if (Mathf.Abs(da - db) > ScreenEpsilon) return da < db ? -1 : 1;
            if (Mathf.Abs(a.distance - b.distance) > DistanceEpsilon) return a.distance < b.distance ? -1 : 1;
            return a.id.CompareTo(b.id);
        }

        static int CompareOffscreen(in LockOnCandidate a, in LockOnCandidate b)
        {
            if (Mathf.Abs(a.offAxisAngle - b.offAxisAngle) > 0.01f) return a.offAxisAngle < b.offAxisAngle ? -1 : 1;
            if (Mathf.Abs(a.distance - b.distance) > DistanceEpsilon) return a.distance < b.distance ? -1 : 1;
            return a.id.CompareTo(b.id);
        }

        /// <summary>
        /// 화면 좌우 순서. x(가로)가 작을수록 왼쪽. x가 <see cref="ScreenEpsilon"/> 이내로 같으면 y가 낮은(화면 아래) 쪽을 왼쪽,
        /// 그것도 같으면 id가 작은 쪽을 왼쪽으로 본다. 모든 후보에 겹치지 않는 하나의 순서를 주므로 같은 x의 후보도 휠로 갈 수 있고 순환하지 않는다.
        /// </summary>
        public static int CompareScreenOrder(Vector3 a, int idA, Vector3 b, int idB)
        {
            if (Mathf.Abs(a.x - b.x) > ScreenEpsilon) return a.x < b.x ? -1 : 1;
            if (Mathf.Abs(a.y - b.y) > ScreenEpsilon) return a.y < b.y ? -1 : 1;
            return idA.CompareTo(idB);
        }

        /// <summary>
        /// 휠 전환 대상. direction &gt; 0(휠 위)은 현재 대상보다 오른쪽, &lt; 0(휠 아래)은 왼쪽에서 화면 좌우 순서상 가장 가까운 후보.
        /// 카메라 앞에 있는 후보만 비교한다. 현재 대상이 카메라 뒤에 있거나 해당 방향에 후보가 없으면 -1(현재 대상 유지). 반대편으로 순환하지 않는다.
        /// </summary>
        public static int SelectSwitch(IReadOnlyList<LockOnCandidate> candidates, in LockOnCandidate current, int direction)
        {
            if (direction == 0 || !current.inFront) return -1;
            int best = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (!c.inFront || c.id == current.id) continue;
                int order = CompareScreenOrder(c.viewport, c.id, current.viewport, current.id);
                if (direction > 0 ? order <= 0 : order >= 0) continue;
                if (best < 0) { best = i; continue; }
                int vsBest = CompareScreenOrder(c.viewport, c.id, candidates[best].viewport, candidates[best].id);
                if (direction > 0 ? vsBest < 0 : vsBest > 0) best = i;
            }
            return best;
        }

        /// <summary>
        /// 거리 해제 타이머 한 단계. 해제 거리 이상이면 누적하고 미만이면 0으로 초기화한다.
        /// 누적 시간이 limit를 "초과"하면 true(해제). limit 정각은 해제하지 않는다(허용 오차 <see cref="TimerEpsilon"/>).
        /// </summary>
        public static bool StepDistanceTimer(ref float timer, bool beyond, float dt, float limit)
        {
            if (!beyond) { timer = 0f; return false; }
            timer += dt;
            return timer > limit + TimerEpsilon;
        }

        /// <summary>
        /// 가림 해제 타이머 한 단계. 가려져 있으면 누적하고 보이면 0으로 초기화한다. 누적 시간이 limit에 "이르면" true(해제).
        /// </summary>
        public static bool StepOcclusionTimer(ref float timer, bool occluded, float dt, float limit)
        {
            if (!occluded) { timer = 0f; return false; }
            timer += dt;
            return timer >= limit - TimerEpsilon;
        }

        /// <summary>플레이어에서 대상으로의 수평 yaw. 수평 거리가 minDistance 미만이면 false(직전 값 유지용).</summary>
        public static bool TryHorizontalYaw(Vector3 from, Vector3 to, float minDistance, out float yaw)
        {
            Vector3 d = to - from;
            d.y = 0f;
            if (d.sqrMagnitude < minDistance * minDistance) { yaw = 0f; return false; }
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>카메라 상하 각도 계산 입력.</summary>
        public struct FramingInput
        {
            /// <summary>카메라 회전 중심(앨리스 발 + pivotHeight). 계단 보정 오프셋은 넣지 않는다.</summary>
            public Vector3 pivot;
            /// <summary>대상 기준점.</summary>
            public Vector3 target;
            /// <summary>대상 세로 범위의 절반 m.</summary>
            public float targetHalfHeight;
            /// <summary>카메라 yaw deg(카메라가 바라보는 수평 방향).</summary>
            public float yaw;
            public float radius;
            public float verticalFov;
            public float safeFraction;
            public float minPitch, maxPitch, preferredPitch;
            /// <summary>직전에 고른 상하 각도. NaN이면 없음.</summary>
            public float previousPitch;
            public float hysteresis;
            /// <summary>앨리스 몸의 아래·위 끝(세로 축 위의 점). 시야 확인을 할 때만 쓴다.</summary>
            public Vector3 playerBottom, playerTop;
            /// <summary>대상 기준점이 화면에서 앨리스 몸 세로 범위와 떨어져야 하는 최소 거리(NDC). 시야 확인을 할 때만 쓴다.</summary>
            public float playerSeparation;
        }

        /// <summary>후보 카메라 위치에서 대상 기준점까지 지형·벽에 가려지지 않는지 확인하는 콜백(SolveFramingPitch용). 앨리스 몸은 ClearOfPlayer가 따로 본다.</summary>
        public delegate bool FramingLineOfSight(Vector3 cameraPosition);

        /// <summary>
        /// 대상 세로 범위가 화면 세로 안전 영역에 들어가는 상하 각도를 1도 간격으로 찾는다. 카메라는 회전 중심을 바라보는 기존 구조(HardLookAt)이므로
        /// 앨리스는 항상 화면 중앙에 있다. 가능한 각도 중 선호 각도에 가장 가까운 값을 고르고, 직전 값도 가능하며 차이가 hysteresis 미만이면 직전 값을 유지한다.
        /// 가능한 각도가 없으면 넘친 정도가 가장 작은 각도를 고르고 feasible = false. 결과는 항상 [minPitch, maxPitch] 안이다. 메모리를 할당하지 않는다.
        /// </summary>
        public static float SolveFramingPitch(in FramingInput input, out bool feasible) => SolveFramingPitch(input, null, out feasible, out _);

        /// <summary>
        /// 위와 같되 lineOfSight가 있으면 화면 안전 영역에 들어가는 각도 중 대상 기준점이 보이는 각도를 먼저 고른다.
        /// 보인다 = 화면에서 앨리스 몸 세로 범위 밖에 있고(ClearOfPlayer, 카메라·앨리스·대상이 수평 일직선이라 세로만 본다) lineOfSight가 true.
        /// 선호 각도에 가까운 순서로 확인하고 처음 보이는 각도에서 멈춘다. 보이는 각도가 없으면 기존 규칙과 같은 결과를 내고 targetVisible = false.
        /// </summary>
        public static float SolveFramingPitch(in FramingInput input, FramingLineOfSight lineOfSight, out bool feasible, out bool targetVisible)
        {
            float lo = Mathf.Min(input.minPitch, input.maxPitch), hi = Mathf.Max(input.minPitch, input.maxPitch);
            float preferred = Mathf.Clamp(input.preferredPitch, lo, hi);
            float bestFeasible = float.NaN, bestOverflowPitch = preferred, bestOverflow = float.MaxValue;
            int start = Mathf.CeilToInt(lo), end = Mathf.FloorToInt(hi);
            for (int p = start; p <= end + 1; p++)
            {
                // 정수 각도와 함께 선호 각도 자체도 후보로 본다.
                float pitch = p <= end ? p : preferred;
                float overflow = FramingOverflow(input, pitch);
                if (overflow <= 0f)
                {
                    if (float.IsNaN(bestFeasible) || Mathf.Abs(pitch - preferred) < Mathf.Abs(bestFeasible - preferred)) bestFeasible = pitch;
                }
                else if (overflow < bestOverflow - 1e-6f || (Mathf.Abs(overflow - bestOverflow) <= 1e-6f && Mathf.Abs(pitch - preferred) < Mathf.Abs(bestOverflowPitch - preferred)))
                {
                    bestOverflow = overflow;
                    bestOverflowPitch = pitch;
                }
            }
            feasible = !float.IsNaN(bestFeasible);
            float result = feasible ? bestFeasible : bestOverflowPitch;

            targetVisible = false;
            if (feasible && lineOfSight != null)
            {
                float visible = float.NaN;
                if (ClearOfPlayer(input, bestFeasible) && lineOfSight(FramingCameraPosition(input, bestFeasible))) visible = bestFeasible;
                else
                {
                    // 정수 각도를 선호 각도에 가까운 순서로 확인한다(k가 같으면 더 가까운 쪽 먼저).
                    int center = Mathf.RoundToInt(preferred);
                    bool upFirst = preferred >= center;
                    for (int k = 0; k <= end - start + 1 && float.IsNaN(visible); k++)
                    {
                        for (int side = 0; side < 2 && float.IsNaN(visible); side++)
                        {
                            if (k == 0 && side == 1) break;
                            int p = (side == 0) == upFirst ? center + k : center - k;
                            if (p < start || p > end || Mathf.Approximately(p, bestFeasible)) continue;
                            if (FramingOverflow(input, p) > 0f || !ClearOfPlayer(input, p)) continue;
                            if (lineOfSight(FramingCameraPosition(input, p))) visible = p;
                        }
                    }
                }
                if (!float.IsNaN(visible)) { result = visible; targetVisible = true; }
            }

            float prev = input.previousPitch;
            if (!float.IsNaN(prev) && prev >= lo && prev <= hi && Mathf.Abs(prev - result) < input.hysteresis)
            {
                bool prevFits = FramingOverflow(input, prev) <= 0f;
                bool keep = targetVisible ? prevFits && ClearOfPlayer(input, prev) && lineOfSight(FramingCameraPosition(input, prev)) : (prevFits || !feasible);
                if (keep) result = prev;
            }
            return Mathf.Clamp(result, lo, hi);
        }

        /// <summary>
        /// 해당 상하 각도에서 대상 기준점이 화면 세로로 앨리스 몸 범위(playerBottom~playerTop)에서 playerSeparation 이상 떨어져 있는지(위나 아래).
        /// 카메라 뒤의 점이 있으면 false.
        /// </summary>
        public static bool ClearOfPlayer(in FramingInput input, float pitch)
        {
            Vector3 cam = FramingCameraPosition(input, pitch);
            Vector3 camForward = (input.pivot - cam).normalized;
            Vector3 camRight = Vector3.Cross(Vector3.up, camForward).normalized;
            Vector3 camUp = Vector3.Cross(camForward, camRight);
            float tanHalf = Mathf.Tan(input.verticalFov * 0.5f * Mathf.Deg2Rad);
            if (!TryNdcY(input.target - cam, camForward, camUp, tanHalf, out float t)
                || !TryNdcY(input.playerBottom - cam, camForward, camUp, tanHalf, out float b)
                || !TryNdcY(input.playerTop - cam, camForward, camUp, tanHalf, out float top)) return false;
            float lo = Mathf.Min(b, top), hi = Mathf.Max(b, top);
            return t >= hi + input.playerSeparation || t <= lo - input.playerSeparation;
        }

        static bool TryNdcY(Vector3 v, Vector3 forward, Vector3 up, float tanHalf, out float ndcY)
        {
            float z = Vector3.Dot(v, forward);
            ndcY = 0f;
            if (z <= 0.05f) return false;
            ndcY = Vector3.Dot(v, up) / z / tanHalf;
            return true;
        }

        /// <summary>해당 상하 각도에서 명목 반경의 카메라 위치(Deoccluder 보정 전).</summary>
        public static Vector3 FramingCameraPosition(in FramingInput input, float pitch)
        {
            float yawRad = input.yaw * Mathf.Deg2Rad, pitchRad = pitch * Mathf.Deg2Rad;
            Vector3 forwardH = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            return input.pivot - forwardH * (input.radius * Mathf.Cos(pitchRad)) + Vector3.up * (input.radius * Mathf.Sin(pitchRad));
        }

        /// <summary>
        /// 해당 상하 각도에서 대상 세로 범위의 위·아래 끝이 화면 세로 안전 영역을 넘는 정도(NDC 단위, 0 이하면 들어감).
        /// 대상이 카메라 뒤에 있으면 큰 값을 돌려준다.
        /// </summary>
        public static float FramingOverflow(in FramingInput input, float pitch)
        {
            Vector3 cam = FramingCameraPosition(input, pitch);
            Vector3 camForward = (input.pivot - cam).normalized;
            Vector3 camRight = Vector3.Cross(Vector3.up, camForward).normalized;
            Vector3 camUp = Vector3.Cross(camForward, camRight);
            float tanHalf = Mathf.Tan(input.verticalFov * 0.5f * Mathf.Deg2Rad);
            float worst = float.MinValue;
            for (int i = 0; i < 2; i++)
            {
                Vector3 q = input.target + Vector3.up * (i == 0 ? input.targetHalfHeight : -input.targetHalfHeight);
                Vector3 v = q - cam;
                float z = Vector3.Dot(v, camForward);
                if (z <= 0.05f) return 100f;
                float ndcY = Vector3.Dot(v, camUp) / z / tanHalf;
                worst = Mathf.Max(worst, Mathf.Abs(ndcY) - input.safeFraction);
            }
            return worst;
        }
    }
}
