using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 이동 계산의 순수 함수 모음. MonoBehaviour·물리와 무관하므로 EditMode에서 검증한다.
    /// 모든 벡터는 수평면(XZ) 기준이며 y 성분은 무시한다.
    /// </summary>
    public static class LocomotionMath
    {
        const float Epsilon = 1e-4f;

        /// <summary>
        /// 입력(x=좌우, y=앞뒤)을 카메라 수평 방향 기준 월드 이동 벡터로 바꾼다. 크기는 최대 1로 정규화한다.
        /// 카메라 상하 각도는 yaw만 쓰므로 영향을 주지 않는다.
        /// </summary>
        public static Vector3 CameraRelativeMove(Vector2 input, float cameraYawDegrees)
        {
            if (input.sqrMagnitude > 1f) input.Normalize();
            var rotation = Quaternion.Euler(0f, cameraYawDegrees, 0f);
            return rotation * new Vector3(input.x, 0f, input.y);
        }

        /// <summary>
        /// 지상 속력 스칼라를 목표 속력으로 이동한다. 걷기 속도를 경계로 구간별 가속도를 다르게 쓴다.
        /// 정지↔걷기: walkSpeed/walkAccelTime(가속)·walkSpeed/walkDecelTime(감속),
        /// 걷기↔달리기: (run-walk)/walkToRunTime(가속)·(run-walk)/runToWalkTime(감속).
        /// 한 프레임 안에서 경계를 넘으면 남은 시간을 다음 구간 가속도로 처리해 프레임률 영향을 줄인다.
        /// </summary>
        public static float StepGroundSpeed(float current, float target, PlayerMovementTuning t, float dt)
        {
            float remaining = dt;
            for (int i = 0; i < 4 && remaining > 0f && !Mathf.Approximately(current, target); i++)
            {
                bool accelerating = target > current;
                float walk = t.walkSpeed;
                bool aboveWalk = accelerating ? current >= walk - Epsilon : current > walk + Epsilon;
                float rate;
                if (accelerating)
                    rate = aboveWalk ? (t.runSpeed - walk) / t.walkToRunTime : walk / t.walkAccelTime;
                else if (aboveWalk && target >= walk - Epsilon)
                    rate = (t.runSpeed - walk) / t.runToWalkTime;
                else
                    rate = walk / t.walkDecelTime;

                // 구간 경계: 걷기 속도를 가로지르면 그 지점에서 가속도를 바꾼다.
                float boundary = target;
                if (accelerating && current < walk - Epsilon && target > walk) boundary = walk;
                else if (!accelerating && current > walk + Epsilon && target < walk) boundary = walk;

                float timeToBoundary = Mathf.Abs(boundary - current) / rate;
                if (timeToBoundary >= remaining)
                {
                    current = Mathf.MoveTowards(current, boundary, rate * remaining);
                    remaining = 0f;
                }
                else
                {
                    current = boundary;
                    remaining -= timeToBoundary;
                }
            }
            return current;
        }

        /// <summary>도약 순간의 공중 수평 속력 상한. 도약 속력과 제자리 점프 상한 중 큰 값(임시 해석 Q-004).</summary>
        public static float AirSpeedCap(float takeoffHorizontalSpeed, PlayerMovementTuning t)
            => Mathf.Max(takeoffHorizontalSpeed, t.airStandingMaxSpeed);

        /// <summary>
        /// 공중 수평 속도 한 단계. 기획 답변(2026-12-09)과 임시 해석 Q-005를 따른다.
        /// - 입력이 없으면 속도를 그대로 유지한다(자동 감속 없음).
        /// - 입력 방향과 진행 방향이 다르면 속력을 유지한 채 방향만 회전한다. 구심 가속도가 airAccel을 넘지 않도록
        ///   각속도를 airAccel / 속력으로 제한한다.
        /// - 방향이 맞으면(1도 이내) 속력을 airAccel로 상한(cap)까지 올린다. 상한보다 빠르면 감속하지 않는다.
        /// - 속력이 airDirectionMinSpeed 미만이면 입력 방향으로 바로 출발한다.
        /// 회전과 가속을 같은 단계에서 동시에 쓰지 않으므로 속도 변화량의 크기는 airAccel·dt를 넘지 않는다.
        /// </summary>
        public static Vector3 StepAirVelocity(Vector3 horizontalVelocity, Vector3 inputDirection, float cap,
            float airAccel, float minDirectionSpeed, float dt)
        {
            horizontalVelocity.y = 0f;
            inputDirection.y = 0f;
            float inputMagnitude = Mathf.Clamp01(inputDirection.magnitude);
            if (inputMagnitude < Epsilon || dt <= 0f) return horizontalVelocity;

            Vector3 desiredDir = inputDirection / inputDirection.magnitude;
            float targetSpeed = cap * inputMagnitude;
            float speed = horizontalVelocity.magnitude;
            float budget = airAccel * dt;

            if (speed < minDirectionSpeed)
            {
                // 정지에 가까우면 회전할 방향이 없으므로 입력 방향으로 가속한다.
                Vector3 v = horizontalVelocity + desiredDir * budget;
                return Vector3.ClampMagnitude(v, Mathf.Max(targetSpeed, speed));
            }

            Vector3 dir = horizontalVelocity / speed;
            float angle = Vector3.Angle(dir, desiredDir);
            if (angle > 1f)
            {
                float maxRadians = budget / speed;
                Vector3 newDir = Vector3.RotateTowards(dir, desiredDir, maxRadians, 0f);
                // 정확히 반대 방향이면 RotateTowards의 회전축이 모호하므로 오른쪽으로 돌린다.
                if (angle > 179.9f)
                    newDir = Quaternion.AngleAxis(maxRadians * Mathf.Rad2Deg, Vector3.up) * dir;
                newDir.y = 0f;
                return newDir.normalized * speed;
            }

            if (speed < targetSpeed)
                speed = Mathf.Min(targetSpeed, speed + budget);
            return desiredDir * speed;
        }

        /// <summary>yaw(도)를 목표 yaw로 최대 maxDegrees만큼 최단 방향으로 회전한다.</summary>
        public static float StepYaw(float currentYaw, float targetYaw, float maxDegrees)
            => Mathf.MoveTowardsAngle(currentYaw, targetYaw, maxDegrees);

        public static float YawOf(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
    }
}
