using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>전투 규칙의 순수 계산(MonoBehaviour·물리 없음). EditMode 테스트가 경계값을 직접 확인한다.</summary>
    public static class CombatMath
    {
        /// <summary>
        /// 이번 프레임 [prev, now] 동안 판정 창 [start, end)를 지났는지. 큰 dt로 창을 통째로 건너뛰어도 true(저fps 누락 방지),
        /// 시간이 흐르지 않은 프레임(now == prev)은 false. end 시각부터는 창 밖이다.
        /// </summary>
        public static bool WindowCrossed(float prev, float now, float start, float end)
        {
            if (now <= prev || end <= start) return false;
            return now >= start && prev < end;
        }

        /// <summary>시각 t가 [start, end) 안인지(회피 무적: 0.05 포함, 0.30 제외).</summary>
        public static bool InWindow(float t, float start, float end) => t >= start && t < end;

        /// <summary>다음 타 예약 창: 현재 타 종료 window초 전부터 종료 시각까지(양 끝 포함).</summary>
        public static bool InComboWindow(float t, float duration, float window) => t >= duration - window && t <= duration;

        /// <summary>
        /// 회피 방향(D-3): 카메라 기준 이동 입력이 있으면 그 방향으로 몸을 돌리고 앞구르기(forward=true),
        /// 없으면 현재 몸 방향을 유지하고 뒤로(forward=false, 이동 방향은 몸 뒤쪽). 반환: 몸 yaw, 이동 방향(수평 단위 벡터).
        /// </summary>
        public static (float yaw, Vector3 direction, bool forward) DodgeDirection(Vector3 cameraRelativeMove, float currentYaw)
        {
            cameraRelativeMove.y = 0f;
            if (cameraRelativeMove.sqrMagnitude > 0.01f)
            {
                Vector3 d = cameraRelativeMove.normalized;
                return (Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, d, true);
            }
            Vector3 back = Quaternion.Euler(0f, currentYaw, 0f) * Vector3.back;
            return (currentYaw, back, false);
        }

        /// <summary>공격 방향(D-7, 자동 조준 없음): 입력이 있으면 카메라 기준 입력 방향, 없으면 현재 몸 방향.</summary>
        public static float AttackYaw(Vector3 cameraRelativeMove, float currentYaw)
        {
            cameraRelativeMove.y = 0f;
            if (cameraRelativeMove.sqrMagnitude <= 0.01f) return currentYaw;
            return Mathf.Atan2(cameraRelativeMove.x, cameraRelativeMove.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// 부채꼴 판정(1127 논리 판정, 요청서 8.3): 공격자 발 feet, 몸 방향 forward 기준으로 점 point가
        /// 수평 거리 range 이하, 중심선과의 수평 각도 halfAngle 이하, 높이(point.y - feet.y)가 [minHeight, maxHeight] 안이면 true.
        /// 수평 거리가 거의 0이면(대상이 공격자와 겹침) 각도와 관계없이 true. 경계는 포함한다.
        /// </summary>
        public static bool InArc(Vector3 feet, Vector3 forward, Vector3 point, float range, float halfAngle, float minHeight, float maxHeight)
        {
            float h = point.y - feet.y;
            if (h < minHeight - 1e-4f || h > maxHeight + 1e-4f) return false;
            Vector3 flat = point - feet;
            flat.y = 0f;
            float dist = flat.magnitude;
            if (dist > range + 1e-4f) return false;
            if (dist < 1e-3f) return true;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-8f) return false;
            return Vector3.Angle(forward, flat) <= halfAngle + 1e-3f;
        }

        /// <summary>두 점의 수평(XZ) 거리. 높이는 무시한다(Step 10 아기 인형 감지·공격 시작 거리, D1).</summary>
        public static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// 수직 캡슐 두 개의 수평 표면 간 거리(D1): 수평 중심 거리 − 두 반지름, 최소 0. 반지름은 실제 스케일을 반영한 값을 넘긴다.
        /// </summary>
        public static float SurfaceDistance(Vector3 centerA, float radiusA, Vector3 centerB, float radiusB) =>
            Mathf.Max(0f, HorizontalDistance(centerA, centerB) - Mathf.Max(0f, radiusA) - Mathf.Max(0f, radiusB));

        /// <summary>
        /// 근접 도달 판정(Step 10, D1): 표면 거리 range 이하, 공격자 방향 forward와 대상 중심의 수평 각도 halfAngle 이하,
        /// 높이(targetFeet.y − feet.y)가 [minHeight, maxHeight] 안. 중심이 거의 겹치면 각도와 관계없이 통과. 경계 포함. 가림은 따로 본다.
        /// </summary>
        public static bool InMeleeReach(Vector3 feet, Vector3 forward, float radius, Vector3 targetFeet, float targetRadius,
            float range, float halfAngle, float minHeight, float maxHeight)
        {
            float h = targetFeet.y - feet.y;
            if (h < minHeight - 1e-4f || h > maxHeight + 1e-4f) return false;
            if (SurfaceDistance(feet, radius, targetFeet, targetRadius) > range + 1e-4f) return false;
            Vector3 flat = targetFeet - feet;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f) return true;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-8f) return false;
            return Vector3.Angle(forward, flat) <= halfAngle + 1e-3f;
        }

        /// <summary>
        /// 3D 원뿔 판정(Step 14 오뚝이 브레스): origin에서 point까지의 거리가 length 이하이고 axis와의 3D 각도가 halfAngle 이하면 true. 경계 포함.
        /// 길이 0 이하·축 없음·유한하지 않은 입력은 false. 점이 원점과 겹치면 각도와 관계없이 true. 가림은 따로 본다.
        /// </summary>
        public static bool InCone3D(Vector3 origin, Vector3 axis, Vector3 point, float length, float halfAngle)
        {
            Vector3 d = point - origin;
            float dist = d.magnitude, axisLength = axis.magnitude;
            if (!float.IsFinite(dist) || !float.IsFinite(axisLength) || !float.IsFinite(length) || !float.IsFinite(halfAngle)) return false;
            if (length <= 0f || axisLength < 1e-4f || dist > length + 1e-4f) return false;
            return dist < 1e-3f || Vector3.Angle(axis, d) <= halfAngle + 1e-3f;
        }

        /// <summary>넉백 방향: 공격 기준점 origin에서 대상 쪽 수평 방향. 겹치거나 기준이 없으면 대상 몸 뒤쪽.</summary>
        public static Vector3 KnockbackDirection(Vector3 origin, Vector3 target, float targetYaw, bool hasOrigin)
        {
            if (hasOrigin)
            {
                Vector3 d = target - origin;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-6f) return d.normalized;
            }
            return Quaternion.Euler(0f, targetYaw, 0f) * Vector3.back;
        }
    }

    /// <summary>
    /// HP 규칙(순수 C#, 요청서 11장). 정수 0~max, 피격 무적 타이머는 호출자가 주는 현재 시각(초) 기준이다.
    /// 같은 프레임 두 번째 피해, 같은 공격 회차, 무적, 사망, 0 이하 피해를 순서대로 거부한다. PlayerHealth·EnemyHealth가 함께 쓴다.
    /// </summary>
    public sealed class HealthModel
    {
        readonly RecentAttackSet recent = new();
        int lastAppliedFrame = int.MinValue;
        float invulnerableUntil = float.NegativeInfinity;

        public int Max { get; private set; }
        public int Current { get; private set; }
        public bool IsAlive => Current > 0;

        public HealthModel(int max)
        {
            Max = Mathf.Max(1, max);
            Current = Max;
        }

        public bool IsHitInvulnerable(float now) => now < invulnerableUntil;
        public float HitInvulnerableRemaining(float now) => Mathf.Max(0f, invulnerableUntil - now);

        /// <summary>
        /// 피해 한 건. frame = 현재 프레임 번호(0 이상이면 같은 프레임 두 번째 피해를 거부, 음수면 검사하지 않음).
        /// extraInvulnerable = 회피 무적 등 행동 쪽 무적(피격 무적과 OR). invulnerability = 유효 피해 뒤 줄 피격 무적 s.
        /// Applied/Killed일 때만 HP·무적·공격 회차 기록이 바뀐다.
        /// </summary>
        public DamageResult TryApplyDamage(in DamageInfo info, float now, int frame, bool extraInvulnerable, float invulnerability)
        {
            if (info.amount <= 0) return DamageResult.Invalid;
            if (!IsAlive) return DamageResult.IgnoredDead;
            if (info.attackId != 0 && !recent.CanRegister(info.source, info.attackId)) return DamageResult.IgnoredDuplicate;
            if ((frame >= 0 && frame == lastAppliedFrame) || extraInvulnerable || IsHitInvulnerable(now)) return DamageResult.IgnoredInvulnerable;
            recent.TryRegister(info.source, info.attackId);
            lastAppliedFrame = frame;
            Current = Mathf.Max(0, Current - info.amount);
            if (Current == 0) return DamageResult.Killed;
            invulnerableUntil = now + Mathf.Max(0f, invulnerability);
            return DamageResult.Applied;
        }

        /// <summary>실제 회복량. 사망·가득 참·0 이하 입력이면 0. 최대를 넘지 않는다.</summary>
        public int TryHeal(int amount)
        {
            if (amount <= 0 || !IsAlive || Current >= Max) return 0;
            int healed = Mathf.Min(amount, Max - Current);
            Current += healed;
            return healed;
        }

        /// <summary>즉사(개발용). 이미 사망이면 false.</summary>
        public bool Kill()
        {
            if (!IsAlive) return false;
            Current = 0;
            return true;
        }

        /// <summary>최대 HP로 되살리고 무적·공격 기록을 지운다(재시작·더미 복구).</summary>
        public void ResetFull(int max)
        {
            Max = Mathf.Max(1, max);
            Current = Max;
            invulnerableUntil = float.NegativeInfinity;
            lastAppliedFrame = int.MinValue;
            recent.Clear();
        }
    }
}
