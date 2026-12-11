using UnityEngine;

namespace AlicesLastHope.Player
{
    /// <summary>
    /// 지상에서 계단을 오르내릴 때 생기는 루트의 순간적인 높이 변화를 시각 모델과 카메라 중심에서만 부드럽게 만든다.
    /// 이동 로직(CharacterController 위치, 충돌, 판정)은 바꾸지 않는다. 경사로처럼 연속적인 높이 변화와 공중 이동에는 적용하지 않는다.
    /// 값은 임시(Q-019).
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public sealed class GroundStepSmoother : MonoBehaviour
    {
        [SerializeField] PlayerController controller;
        [Tooltip("높이 보정을 적용할 자식. 기본: CameraPivot, Visual")]
        [SerializeField] Transform[] targets;
        [Tooltip("보정이 줄어드는 시간 상수 s (임시). 0이면 보정하지 않는다.")]
        [Min(0f)] [SerializeField] float smoothTime = 0.08f;
        [Tooltip("보정 최대 크기 m. 이보다 큰 높이 변화(순간 이동 등)는 보정하지 않는다.")]
        [Min(0f)] [SerializeField] float maxOffset = 0.45f;

        float offset;
        float appliedOffset;
        float lastY;
        Vector3 lastPlanar;
        bool lastGrounded;
        bool initialized;

        /// <summary>현재 보정량 m. 양수면 대상이 루트보다 위에 있다.</summary>
        public float Offset => offset;
        public float SmoothTime { get => smoothTime; set => smoothTime = Mathf.Max(0f, value); }

        void Awake()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (targets == null || targets.Length == 0)
            {
                var list = new System.Collections.Generic.List<Transform>();
                var pivot = transform.Find("CameraPivot");
                var visual = transform.Find("Visual");
                if (pivot != null) list.Add(pivot);
                if (visual != null) list.Add(visual);
                targets = list.ToArray();
            }
        }

        void OnEnable()
        {
            if (controller != null) controller.Teleported += OnTeleported;
        }

        void OnDisable()
        {
            if (controller != null) controller.Teleported -= OnTeleported;
            offset = 0f;
            Apply();
            initialized = false;
        }

        void Update()
        {
            Vector3 position = transform.position;
            Vector3 planar = new Vector3(position.x, 0f, position.z);
            bool grounded = controller != null && controller.IsGrounded;

            if (!initialized)
            {
                initialized = true;
            }
            else
            {
                float dy = position.y - lastY;
                float horizontal = (planar - lastPlanar).magnitude;
                float slopeLimit = controller != null && controller.Tuning != null ? controller.Tuning.slopeLimit + 2f : 47f;
                float continuousLimit = horizontal * Mathf.Tan(slopeLimit * Mathf.Deg2Rad) + 0.005f;

                if (Mathf.Abs(dy) > maxOffset)
                    offset = 0f; // 순간 이동·복귀
                else if (grounded && lastGrounded && smoothTime > 0f && Mathf.Abs(dy) > continuousLimit)
                    offset = Mathf.Clamp(offset - dy, -maxOffset, maxOffset); // 계단: 화면상 높이를 직전 값으로 유지
            }

            if (smoothTime > 0f) offset *= Mathf.Exp(-Time.deltaTime / smoothTime);
            else offset = 0f;
            if (Mathf.Abs(offset) < 1e-4f) offset = 0f;
            Apply();

            lastY = position.y;
            lastPlanar = planar;
            lastGrounded = grounded;
        }

        // 순간 이동 직후에는 보정을 버리고 다음 프레임 상태부터 새로 기록한다(이동 전 접지·높이와 비교해 계단처럼 보정하지 않게).
        void OnTeleported()
        {
            offset = 0f;
            Apply();
            initialized = false;
        }

        /// <summary>보정을 즉시 없앤다(순간 이동, 구간 시작).</summary>
        public void ResetOffset()
        {
            offset = 0f;
            Apply();
            lastY = transform.position.y;
            lastPlanar = new Vector3(transform.position.x, 0f, transform.position.z);
        }

        void Apply()
        {
            float delta = offset - appliedOffset;
            if (delta == 0f || targets == null) return;
            foreach (var t in targets)
                if (t != null) t.localPosition += Vector3.up * delta;
            appliedOffset = offset;
        }
    }
}
