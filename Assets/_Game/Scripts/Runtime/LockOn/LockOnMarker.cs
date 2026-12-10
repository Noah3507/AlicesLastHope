using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace AlicesLastHope.LockOn
{
    /// <summary>
    /// 임시 락온 마커: 현재 대상 기준점 위치에 작은 원을 그린다(DD-024, 임시 Q-029). 최종 아트가 아니다.
    /// 위치는 CinemachineBrain이 카메라를 갱신한 직후(<see cref="CinemachineCore.CameraUpdatedEvent"/>) 실제 출력 카메라로 계산해 한 프레임 늦게 따라가지 않는다.
    /// Screen Space Overlay Canvas의 Image(raycastTarget 끔)만 쓰고 GraphicRaycaster·EventSystem이 없어 입력을 가로채지 않는다.
    /// </summary>
    [DefaultExecutionOrder(1100)]
    public sealed class LockOnMarker : MonoBehaviour
    {
        [Tooltip("비우면 씬에서 PlayerLockOn을 찾는다.")]
        [SerializeField] PlayerLockOn lockOn;
        [Tooltip("마커 위치 계산 카메라. 비우면 Camera.main.")]
        [SerializeField] Camera targetCamera;
        [SerializeField] Image image;

        Texture2D texture;
        Sprite sprite;
        RectTransform rect;

        /// <summary>마커가 보이는지.</summary>
        public bool IsShown { get; private set; }
        /// <summary>마커 중심 화면 좌표 px(왼쪽 아래 원점).</summary>
        public Vector2 ScreenPosition { get; private set; }
        /// <summary>마커 불투명도.</summary>
        public float Alpha { get; private set; }
        /// <summary>마커가 가리키는 대상.</summary>
        public LockOnTarget ShownTarget { get; private set; }
        /// <summary>위치를 마지막으로 계산한 프레임.</summary>
        public int LastUpdateFrame { get; private set; } = -1;

        void Awake()
        {
            if (lockOn == null) lockOn = FindFirstObjectByType<PlayerLockOn>();
            if (image != null)
            {
                rect = image.rectTransform;
                image.raycastTarget = false;
                if (image.sprite == null)
                {
                    texture = CreateRingTexture(64, 0.16f);
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = "LockOnMarkerRing (runtime)";
                    image.sprite = sprite;
                }
            }
            Hide();
        }

        /// <summary>락온 컴포넌트를 지정한다(테스트·씬 구성용).</summary>
        public void Bind(PlayerLockOn newLockOn, Camera cam = null)
        {
            Unsubscribe();
            lockOn = newLockOn;
            if (cam != null) targetCamera = cam;
            if (isActiveAndEnabled) Subscribe();
            Refresh(targetCamera != null ? targetCamera : Camera.main);
        }

        void OnEnable()
        {
            CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
            Subscribe();
        }

        void OnDisable()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);
            Unsubscribe();
            Hide();
        }

        void Subscribe()
        {
            if (lockOn == null) return;
            lockOn.LockAcquired += OnLockChanged;
            lockOn.TargetChanged += OnTargetChanged;
            lockOn.LockReleased += OnReleased;
        }

        void Unsubscribe()
        {
            if (lockOn == null) return;
            lockOn.LockAcquired -= OnLockChanged;
            lockOn.TargetChanged -= OnTargetChanged;
            lockOn.LockReleased -= OnReleased;
        }

        void OnDestroy()
        {
            if (sprite != null) Destroy(sprite);
            if (texture != null) Destroy(texture);
        }

        void OnLockChanged(LockOnTarget _) => Refresh(Cam);
        void OnTargetChanged(LockOnTarget a, LockOnTarget b) => Refresh(Cam);
        void OnReleased(LockOnTarget _, LockOnReleaseReason __) => Hide();

        Camera Cam => targetCamera != null ? targetCamera : Camera.main;

        void OnCameraUpdated(CinemachineBrain brain)
        {
            if (brain == null) return;
            var output = brain.OutputCamera;
            var cam = Cam;
            if (cam != null && output != cam) return;
            Refresh(output);
        }

        // Cinemachine Brain이 없는 경우의 대비. Brain이 있으면 위 이벤트가 Brain 갱신 뒤 다시 계산한다.
        void LateUpdate() => Refresh(Cam);

        /// <summary>현재 상태로 마커를 다시 계산한다.</summary>
        public void Refresh(Camera cam)
        {
            if (lockOn == null || cam == null || image == null || !lockOn.TryGetTargetPoint(out Vector3 point)) { Hide(); return; }
            Vector3 screen = cam.WorldToScreenPoint(point);
            LastUpdateFrame = Time.frameCount;
            ShownTarget = lockOn.CurrentTarget;
            bool onScreen = screen.z > cam.nearClipPlane && screen.x >= 0f && screen.x <= cam.pixelWidth && screen.y >= 0f && screen.y <= cam.pixelHeight;
            if (!onScreen) { SetShown(false); return; } // 화면 밖이면 숨기지만 락온은 유지된다.
            var tuning = lockOn.Tuning;
            ScreenPosition = new Vector2(screen.x, screen.y);
            rect.position = new Vector3(screen.x, screen.y, 0f);
            rect.sizeDelta = Vector2.one * tuning.markerSize; // CanvasScaler(1080p 기준, 높이 맞춤)가 화면 높이에 비례해 키운다.
            Alpha = lockOn.CurrentTargetVisible ? 1f : tuning.occludedMarkerAlpha;
            var color = image.color;
            color.a = Alpha;
            image.color = color;
            SetShown(true);
        }

        void Hide()
        {
            ShownTarget = null;
            SetShown(false);
        }

        void SetShown(bool shown)
        {
            IsShown = shown;
            if (image != null && image.enabled != shown) image.enabled = shown;
        }

        /// <summary>안티앨리어싱된 고리 모양 텍스처(런타임 생성, OnDestroy에서 정리).</summary>
        static Texture2D CreateRingTexture(int size, float thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "LockOnMarkerRing (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.hideFlags = HideFlags.DontSave;
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f, outer = size * 0.5f - 1f, inner = outer - size * thickness;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
