using UnityEngine;

namespace AlicesLastHope.Enemies
{
    /// <summary>
    /// 오뚝이 코드 연출(Step 14, Animator 없음). 상태와 상태 시간으로 매 프레임 자세를 새로 계산해 <c>Visual</c>에만 쓴다(누적 없음, 원본 크기 유지).
    /// 상태가 바뀌면 직전에 보이던 자세에서 짧게 이어 붙인다. 판정·이동·충돌에는 영향이 없다.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class TumblerVisual : MonoBehaviour
    {
        /// <summary>자세: 기울기(로컬 x·z 방향 × 각도 °), 크기(가로·세로 배율), 떠 있는 높이 m.</summary>
        public struct Pose
        {
            public Vector2 tilt;
            public float width, tall, hop;
            public static Pose Rest => new() { width = 1f, tall = 1f };
        }

        const float BlendTime = 0.12f;
        /// <summary>모델 옆 윤곽 실측(반지름, 높이) m. 기울였을 때 바닥을 파고들지 않게 들어 올리는 데 쓴다.</summary>
        static readonly Vector2[] Profile =
            { new(0.21f, 0f), new(0.27f, 0.06f), new(0.32f, 0.19f), new(0.333f, 0.38f), new(0.30f, 0.56f), new(0.24f, 0.8f), new(0.16f, 0.97f) };

        [SerializeField] TumblerController controller;
        [SerializeField] Transform visual;

        Vector3 baseScale = Vector3.one;
        Pose shown = Pose.Rest, from = Pose.Rest;
        int epoch = -1;
        float sinceChange;

        public Pose Shown => shown;

        public void Configure(TumblerController c, Transform v)
        {
            controller = c;
            visual = v;
        }

        void Awake() => baseScale = visual.localScale;

        void OnDisable()
        {
            shown = from = Pose.Rest;
            epoch = -1;
            Apply(shown);
        }

        void LateUpdate()
        {
            var brain = controller.Brain;
            sinceChange += Time.deltaTime;
            if (epoch != brain.Epoch)
            {
                epoch = brain.Epoch;
                sinceChange = 0f;
                from = shown;
                if (brain.State == TumblerState.Hit) { from.width = from.tall = 1f; } // 명세: 피격 시 크기는 바로 100%
            }
            Vector3 push = controller.transform.InverseTransformDirection(controller.LastHitPush);
            // 사망 뒤에는 상태 기계가 멈추므로 연출 시간을 따로 센다.
            float t = brain.IsDead ? sinceChange : brain.StateTime;
            Pose target = Evaluate(brain.State, t, controller.Tuning, new Vector2(push.x, push.z));
            float k = Mathf.SmoothStep(0f, 1f, sinceChange / BlendTime);
            shown.tilt = Vector2.Lerp(from.tilt, target.tilt, k);
            shown.width = Mathf.Lerp(from.width, target.width, k);
            shown.tall = Mathf.Lerp(from.tall, target.tall, k);
            shown.hop = Mathf.Lerp(from.hop, target.hop, k);
            Apply(shown);
        }

        void Apply(in Pose p)
        {
            if (visual == null) return;
            float angle = p.tilt.magnitude;
            Vector3 axis = angle > 1e-4f ? Vector3.Cross(Vector3.up, new Vector3(p.tilt.x, 0f, p.tilt.y)).normalized : Vector3.right;
            visual.localRotation = Quaternion.AngleAxis(angle, axis);
            visual.localScale = Vector3.Scale(baseScale, new Vector3(p.width, p.tall, p.width));
            visual.localPosition = Vector3.up * (p.hop + GroundLift(angle, p.width, p.tall));
        }

        /// <summary>바닥 중심을 축으로 angle만큼 기울였을 때 가장 낮은 점이 바닥에 닿게 올리는 높이.</summary>
        public static float GroundLift(float angle, float width = 1f, float tall = 1f)
        {
            float sin = Mathf.Sin(angle * Mathf.Deg2Rad), cos = Mathf.Cos(angle * Mathf.Deg2Rad), low = 0f;
            foreach (var p in Profile) low = Mathf.Min(low, p.y * tall * cos - p.x * width * sin);
            return -low;
        }

        /// <summary>상태·상태 시간의 목표 자세(순수 계산). push = 피격이 미는 로컬 수평 방향(x, z).</summary>
        public static Pose Evaluate(TumblerState state, float t, TumblerTuning tuning, Vector2 push)
        {
            var p = Pose.Rest;
            float size = 1f;
            switch (state)
            {
                case TumblerState.Idle:
                    p.tilt.x = 10f * Mathf.Sin(t * 2f * Mathf.PI / 1.6f);
                    break;
                case TumblerState.Hop:
                    float c = Mathf.Repeat(t, tuning.hopPeriod), air = c - tuning.hopCrouch, land = air - tuning.HopAir;
                    if (air < 0f) p.tall = Mathf.Lerp(1f, 0.9f, c / tuning.hopCrouch);
                    else if (land < 0f)
                    {
                        float a = air / tuning.HopAir;
                        p.hop = tuning.hopHeight * 4f * a * (1f - a);
                        p.tall = Mathf.Lerp(0.9f, 1f, a * 4f);
                    }
                    else p.tall = 1f - 0.1f * Mathf.Sin(Mathf.Clamp01(land / tuning.hopLand) * Mathf.PI);
                    p.width = 1f + (1f - p.tall) * 0.5f;
                    return p;
                case TumblerState.Windup:
                    float w = Mathf.Clamp01(t / tuning.windup);
                    size = Mathf.Lerp(1f, 1.1f, w);
                    p.tilt.y = -5f * w;
                    break;
                case TumblerState.Blow:
                    size = Mathf.Lerp(1.1f, 1f, t / tuning.breathDuration);
                    p.tilt.y = 10f;
                    break;
                case TumblerState.Rest:
                    size = Mathf.Lerp(1f, 0.92f, t / 0.15f);
                    if (t > 0.15f) size += 0.03f * Mathf.Sin((t - 0.15f) * 2f * Mathf.PI / 0.25f);
                    size = Mathf.Lerp(size, 1f, (t - (tuning.rest - 0.3f)) / 0.3f);
                    break;
                case TumblerState.Hit:
                    // 0.1초에 밀리고 남은 경직 동안 돌아온다.
                    p.tilt = push * (30f * (t < 0.1f ? t / 0.1f : Mathf.SmoothStep(1f, 0f, (t - 0.1f) / Mathf.Max(0.01f, tuning.hitStun - 0.1f))));
                    break;
                case TumblerState.Dead:
                    float d = Mathf.Clamp01(t / tuning.deathDuration);
                    p.tilt.x = (push.x < 0f ? -90f : 90f) * d * d;
                    break;
            }
            p.width = p.tall = size;
            return p;
        }
    }
}
