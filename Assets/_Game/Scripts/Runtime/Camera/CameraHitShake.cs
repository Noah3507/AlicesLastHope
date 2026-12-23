using AlicesLastHope.Combat;
using AlicesLastHope.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace AlicesLastHope.PlayerCamera
{
    /// <summary>
    /// 공격이 맞았을 때의 짧은 카메라 흔들림(Step 16). 크기·시간은 공격 데이터(<see cref="AttackStep"/>)가 정하고 0이면 꺼진다.
    /// <list type="bullet">
    /// <item>유효 피해에만, 휘두르기 한 번에 한 번만 시작한다(여러 적이 맞아도 중복 없음).</item>
    /// <item>벽 충돌 처리까지 끝난 카메라 위치에만 더한다. 회전·궤도 축·이동 입력 기준은 바뀌지 않는다.</item>
    /// <item>시간이 끝나면 정확히 0이다. 사망·순간 이동·조작 제한(연출·대화·인벤토리)·비활성화 때 바로 지운다.</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera))]
    public sealed class CameraHitShake : CinemachineExtension
    {
        const float Frequency = 18f;
        /// <summary>흔들린 위치에서 벽까지 남겨 둘 거리 m(근접 평면 모서리보다 크게).</summary>
        const float WallMargin = 0.1f;

        PlayerCameraController rig;
        PlayerCombat combat;
        PlayerController player;
        float amplitude, duration, elapsed;
        int startFrame;

        /// <summary>카메라 기준 현재 흔들림 m(x 오른쪽, y 위). 쉬는 동안 정확히 0.</summary>
        public Vector2 Offset { get; private set; }
        public int ShakeCount { get; private set; }

        void Start()
        {
            rig = GetComponent<PlayerCameraController>();
            Bind();
        }

        void Bind()
        {
            var next = rig != null && rig.Target != null ? rig.Target.GetComponent<PlayerCombat>() : null;
            if (next == combat) return;
            Unbind();
            combat = next;
            if (combat == null) return;
            player = rig.Target;
            combat.HitApplied += OnHitApplied;
            player.Teleported += Clear;
        }

        void Unbind()
        {
            if (combat != null) combat.HitApplied -= OnHitApplied;
            if (player != null) player.Teleported -= Clear;
            combat = null;
            player = null;
        }

        void OnDisable() => Clear();

        protected override void OnDestroy()
        {
            Unbind();
            base.OnDestroy();
        }

        void OnHitApplied(IDamageable target, DamageResult result, int attackIndex)
        {
            if (!isActiveAndEnabled || combat.SwingHitCount != 1 || combat.Tuning == null) return;
            var step = combat.Tuning.Attack(attackIndex);
            if (!(step.shakeAmplitude > 0f) || !(step.shakeDuration > 0f)) return;
            amplitude = Mathf.Max(step.shakeAmplitude, amplitude * Envelope); // 더하지 않고 큰 쪽을 쓴다
            duration = step.shakeDuration;
            elapsed = 0f;
            startFrame = Time.frameCount;
            ShakeCount++;
            Offset = new Vector2(0f, -amplitude);
        }

        float Envelope => duration > 0f ? Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 2f) : 0f;

        public void Clear()
        {
            amplitude = duration = elapsed = 0f;
            Offset = Vector2.zero;
        }

        void LateUpdate()
        {
            Bind();
            if (!(duration > 0f)) return;
            if (combat == null || combat.IsDead || combat.Gate != null && combat.Gate.IsBlocked) { Clear(); return; }
            if (Time.frameCount == startFrame) return; // 맞은 프레임에는 설정한 크기를 그대로 보인다(바로 줄이면 60fps에서 절반만 보인다)
            elapsed += Time.deltaTime;
            if (elapsed >= duration) { Clear(); return; }
            float phase = 2f * Mathf.PI * Frequency * elapsed;
            Offset = new Vector2(0.5f * Mathf.Sin(phase), -Mathf.Cos(phase)) * (amplitude * Envelope);
        }

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Finalize || Offset == Vector2.zero) return;
            Vector3 move = state.GetFinalOrientation() * new Vector3(Offset.x, Offset.y, 0f);
            float length = move.magnitude;
            // 좁은 곳에서는 벽 쪽으로 흔들지 않는다.
            if (Physics.Raycast(state.GetFinalPosition(), move / length, length + WallMargin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            state.PositionCorrection += move;
        }
    }
}
