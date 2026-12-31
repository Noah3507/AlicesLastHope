using UnityEngine;

namespace AlicesLastHope.Enemies
{
    public enum GuardBreakStyle { None, Reel, Dizzy, Limp }

    /// <summary>
    /// 패링당한 인형이 한 순간에 취할 자세. 맞는 동작 위에 더하는 각도(도)이며, 앞뒤는 뒤로 젖히는 쪽, 좌우는 인형의 오른쪽이 +이다.
    /// 팔은 (바깥, 위, 앞) 방향으로 armWeight만큼 당긴다.
    /// </summary>
    public struct GuardBreakPose
    {
        public float bodyPitch, bodyRoll, spinePitch, spineRoll, headPitch, headRoll, armWeight;
        public Vector3 rightArm, leftArm;

        const float Turn = 2f * Mathf.PI;

        /// <param name="t">휘청이기 시작한 뒤 지난 시간 s.</param>
        public static GuardBreakPose Evaluate(GuardBreakStyle style, float t)
        {
            var p = new GuardBreakPose();
            switch (style)
            {
                case GuardBreakStyle.Reel:
                {
                    // 뒤로 크게 젖혀졌다가 앞뒤로 흔들리며 잦아든다. 머리는 조금 늦게 따라간다.
                    float late = Mathf.Max(0f, t - 0.1f);
                    float lean = 27f * Mathf.Exp(-1.1f * t) * Mathf.Cos(0.95f * Turn * t);
                    p.bodyPitch = 0.5f * lean;
                    p.spinePitch = 0.8f * lean;
                    p.headPitch = 30f * Mathf.Exp(-1.1f * late) * Mathf.Cos(0.95f * Turn * late);
                    p.bodyRoll = 6f * Mathf.Exp(-1.1f * t) * Mathf.Sin(0.7f * Turn * t);
                    p.armWeight = 0.95f * Mathf.Exp(-1.1f * t);
                    float flail = 2.2f * Turn * t;
                    p.rightArm = new Vector3(0.8f, 0.6f + 0.6f * Mathf.Sin(flail), -0.15f + 0.4f * Mathf.Cos(flail));
                    p.leftArm = new Vector3(0.8f, 0.6f - 0.6f * Mathf.Sin(flail), -0.15f - 0.4f * Mathf.Cos(flail));
                    break;
                }
                case GuardBreakStyle.Dizzy:
                {
                    // 발을 축으로 원을 그리며 비틀거리고 머리는 반대로 돈다.
                    float a = 1.05f * Turn * t, r = Mathf.SmoothStep(0f, 1f, t / 0.25f) * Mathf.Exp(-0.25f * t), jolt = 18f * Mathf.Exp(-6f * t);
                    p.bodyPitch = 12f * r * Mathf.Cos(a) + 0.4f * jolt;
                    p.bodyRoll = 12f * r * Mathf.Sin(a);
                    p.spinePitch = 17f * r * Mathf.Cos(a - 0.5f) + jolt;
                    p.spineRoll = 17f * r * Mathf.Sin(a - 0.5f);
                    p.headPitch = 28f * r * Mathf.Cos(a - 1.6f) + jolt;
                    p.headRoll = 28f * r * Mathf.Sin(a - 1.6f);
                    p.armWeight = 0.8f;
                    p.rightArm = new Vector3(0.8f, -0.35f + 0.35f * Mathf.Sin(a), 0.2f);
                    p.leftArm = new Vector3(0.8f, -0.35f - 0.35f * Mathf.Sin(a), 0.2f);
                    break;
                }
                case GuardBreakStyle.Limp:
                {
                    // 실이 끊긴 것처럼 상체와 머리가 앞으로 툭 떨어지고 팔이 매달려 흔들린다.
                    float late = Mathf.Max(0f, t - 0.07f);
                    p.bodyPitch = 4f;
                    p.bodyRoll = 4f * Mathf.Sin(0.6f * Turn * t);
                    p.spinePitch = -42f * (1f - Mathf.Exp(-6f * t) * Mathf.Cos(10f * t));
                    p.headPitch = -34f * (1f - Mathf.Exp(-5f * late) * Mathf.Cos(11f * late));
                    p.headRoll = 10f * Mathf.Exp(-0.8f * t) * Mathf.Sin(0.9f * Turn * t);
                    p.armWeight = 0.95f;
                    float swing = 0.5f * Mathf.Exp(-1.2f * t) * Mathf.Sin(1.4f * Turn * t);
                    p.rightArm = new Vector3(0.22f, -1f, 0.15f + swing);
                    p.leftArm = new Vector3(0.22f, -1f, 0.15f + 0.8f * swing);
                    break;
                }
            }
            return p;
        }
    }
}
