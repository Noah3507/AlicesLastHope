using System;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용: 테스트 씬에서 이동 튜닝 프리셋을 F1/F2/F3/F8(D 후보)로 바꿔 조작감을 비교한다. 실제 게임 입력 액션과 UI에는 연결하지 않는다.
    /// 프리셋은 같은 PlayerController에 다른 PlayerMovementTuning 에셋을 넣을 뿐이며, 지상에서 멈춘 상태에서만 적용한다.
    /// F4: 이동 방향 방식(즉시/몸 방향 따라감) 비교 토글, F5: 마우스 감도 배율 ×1.0/×1.5 토글,
    /// F7: 카메라 벽 당김 감쇠(튜닝 값/비교값) 토글, F6: 안내 표시 켜고 끄기.
    /// 토글은 원본 에셋을 바꾸지 않도록 런타임 복사본에 적용한다.
    /// </summary>
    public sealed class DevTuningPresetSwitcher : MonoBehaviour
    {
        [Serializable]
        public sealed class Preset
        {
            public string displayName;
            public PlayerMovementTuning movement;
            [Tooltip("PlayerCameraController.SensitivityScale에 넣을 값")]
            public float sensitivityScale = 1f;
        }

        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] Preset[] presets = Array.Empty<Preset>();
        [SerializeField] bool showOverlay = true;
        [Tooltip("이 속력 미만이고 지상일 때만 프리셋을 바꾼다 m/s")]
        [SerializeField] float applySpeedThreshold = 0.05f;
        [Tooltip("F7로 비교할 카메라 벽 당김 감쇠 시간 s")]
        [SerializeField] float comparisonPullInTime = 0.05f;

        int currentIndex = -1;
        int pendingIndex = -1;
        bool directionOverride;      // 현재 프리셋의 moveDirectionFollowsFacing을 뒤집는다
        bool sensitivityOverride;    // 현재 프리셋의 감도 배율 대신 ×1.0/×1.5 중 다른 쪽
        bool pullInOverride;         // 카메라 벽 당김 감쇠 비교값 사용
        PlayerMovementTuning runtimeCopy;
        GUIStyle style;

        public int CurrentIndex => currentIndex;
        public int PendingIndex => pendingIndex;
        public string CurrentName => currentIndex >= 0 && currentIndex < presets.Length ? presets[currentIndex].displayName : "Custom";
        public bool DirectionOverride => directionOverride;
        public bool SensitivityOverride => sensitivityOverride;

        void Awake()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (playerCamera == null) playerCamera = FindFirstObjectByType<PlayerCameraController>();
        }

        void Start()
        {
            if (player == null) return;
            currentIndex = Array.FindIndex(presets, p => p.movement == player.Tuning);
            if (currentIndex >= 0 && playerCamera != null) playerCamera.SensitivityScale = presets[currentIndex].sensitivityScale;
        }

        void OnDestroy()
        {
            if (runtimeCopy != null) Destroy(runtimeCopy);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.f1Key.wasPressedThisFrame) Request(0);
                if (keyboard.f2Key.wasPressedThisFrame) Request(1);
                if (keyboard.f3Key.wasPressedThisFrame) Request(2);
                if (keyboard.f4Key.wasPressedThisFrame) { directionOverride = !directionOverride; Request(currentIndex, keepOverrides: true); }
                if (keyboard.f5Key.wasPressedThisFrame) { sensitivityOverride = !sensitivityOverride; ApplySensitivity(); }
                if (keyboard.f6Key.wasPressedThisFrame) showOverlay = !showOverlay;
                if (keyboard.f7Key.wasPressedThisFrame) TogglePullIn();
                if (keyboard.f8Key.wasPressedThisFrame) Request(3);
            }

            if (pendingIndex >= 0 && CanApplyNow()) ApplyNow(pendingIndex);
        }

        /// <summary>프리셋 변경을 요청한다. 지상 정지 상태가 되면 적용된다.</summary>
        public void Request(int index, bool keepOverrides = false)
        {
            if (index < 0 || index >= presets.Length || presets[index].movement == null) return;
            if (!keepOverrides) { directionOverride = false; sensitivityOverride = false; }
            pendingIndex = index;
        }

        bool CanApplyNow() => player != null && player.IsGrounded && player.HorizontalSpeed < applySpeedThreshold;

        void ApplyNow(int index)
        {
            var preset = presets[index];
            PlayerMovementTuning tuning = preset.movement;
            if (directionOverride)
            {
                if (runtimeCopy != null) Destroy(runtimeCopy);
                runtimeCopy = Instantiate(preset.movement);
                runtimeCopy.name = preset.movement.name + " (Runtime)";
                runtimeCopy.moveDirectionFollowsFacing = !preset.movement.moveDirectionFollowsFacing;
                tuning = runtimeCopy;
            }
            player.SetTuning(tuning);
            currentIndex = index;
            pendingIndex = -1;
            ApplySensitivity();
            Debug.Log($"[DevTuningPreset] {CurrentName} applied (direction follows facing: {tuning.moveDirectionFollowsFacing}, sensitivity ×{(playerCamera != null ? playerCamera.SensitivityScale : 1f):0.##})");
        }

        /// <summary>카메라 벽 당김 감쇠를 튜닝 값과 비교값 사이에서 바꾼다. 에셋은 바꾸지 않는다.</summary>
        public void TogglePullIn()
        {
            pullInOverride = !pullInOverride;
            if (playerCamera != null) playerCamera.SetCollisionPullInTime(pullInOverride ? comparisonPullInTime : -1f);
        }

        void ApplySensitivity()
        {
            if (playerCamera == null) return;
            float baseScale = currentIndex >= 0 && currentIndex < presets.Length ? presets[currentIndex].sensitivityScale : 1f;
            playerCamera.SensitivityScale = sensitivityOverride ? (Mathf.Approximately(baseScale, 1f) ? 1.5f : 1f) : baseScale;
        }

        void OnGUI()
        {
            if (!showOverlay || player == null) return;
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, richText = true };
            var t = player.Tuning;
            string pending = pendingIndex >= 0 ? $"\n<color=yellow>대기: {presets[pendingIndex].displayName} (지상에서 멈추면 적용)</color>" : "";
            string text =
                $"<b>[DEV] 이동 프리셋: {CurrentName}</b>{pending}\n" +
                (t != null
                    ? $"걷기 {t.walkSpeed:0.##} / 달리기 {t.runSpeed:0.##} m/s  가속 {t.walkAccelTime:0.###}s  감속 {t.walkDecelTime:0.###}s\n" +
                      $"180도 회전 {t.turn180Time:0.###}s  점프 {t.jumpHeight:0.##}m / 체공 {t.jumpAirTime:0.##}s  공중 가속 {t.AirAcceleration:0.#}m/s²{(t.useIndependentAirAcceleration ? " (독립값)" : " (지상×" + t.airAccelRatio.ToString("0.##") + ")")}\n" +
                      $"이동 방향: {(t.moveDirectionFollowsFacing ? "몸 방향 따라감" : "즉시 전환")}{(directionOverride ? " (F4 변경)" : "")}\n"
                    : "") +
                $"마우스 감도 ×{(playerCamera != null ? playerCamera.SensitivityScale : 1f):0.##}{(sensitivityOverride ? " (F5 변경)" : "")}" +
                $"   카메라 벽 당김 감쇠 {(playerCamera != null ? playerCamera.CollisionPullInTime : 0f):0.###}s{(pullInOverride ? " (F7 비교값)" : "")}\n" +
                "F1 Original  F2 Balanced  F3 Smooth  F8 D 후보  F4 이동 방향  F5 감도  F7 카메라 당김  F6 숨기기";
            GUI.Box(new Rect(10, 10, 700, 130), text, style);
        }
    }
}
