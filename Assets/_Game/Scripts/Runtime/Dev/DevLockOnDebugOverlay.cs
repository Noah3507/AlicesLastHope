using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 락온 디버그 표시(F9로 토글, <see cref="DevLockOnTestControls"/>). 락온 런타임은 이 컴포넌트에 의존하지 않는다.
    /// 문자열은 0.1초마다 다시 만든다.
    /// </summary>
    public sealed class DevLockOnDebugOverlay : MonoBehaviour
    {
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PlayerLockOn lockOn;
        [SerializeField] DevLockOnTestControls controls;

        readonly System.Text.StringBuilder sb = new();
        string text = "";
        float nextRefresh;
        GUIStyle style;

        public void Configure(PlayerController p, PlayerCameraController cam, PlayerLockOn l, DevLockOnTestControls c)
        {
            player = p; playerCamera = cam; lockOn = l; controls = c;
        }

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.1f;
            text = Build();
        }

        string Build()
        {
            sb.Clear();
            if (controls != null && controls.Zones.Count > 0)
                sb.Append("Zone ").Append(controls.ZoneIndex + 1).Append('/').Append(controls.Zones.Count).Append(": ").Append(controls.Zones[controls.ZoneIndex].name).Append('\n');
            if (lockOn == null) return sb.Append("No PlayerLockOn").ToString();
            var target = lockOn.CurrentTarget;
            sb.Append("State: ").Append(lockOn.IsBlocked ? "BLOCKED (cutscene)" : target != null ? "LOCKED" : "free").Append('\n');
            if (target != null)
            {
                var profile = lockOn.CurrentProfile;
                sb.Append("Target: ").Append(target.name).Append("  profile: ").Append(profile != null ? profile.name : "-").Append('\n');
                sb.AppendFormat("Dist 3D {0:F2} m  horiz {1:F2} m\n", lockOn.CurrentDistance, lockOn.CurrentHorizontalDistance);
                sb.Append("Visible: ").Append(lockOn.CurrentTargetVisible).Append("  OnScreen: ").Append(lockOn.CurrentTargetOnScreen).Append('\n');
                sb.AppendFormat("Distance timer {0:F2}/{1:F1}s ({2})  Occlusion timer {3:F2}/{4:F1}s\n",
                    lockOn.DistanceTimer, profile != null ? profile.releaseTime : 0f, profile != null && profile.useDistanceRelease ? "on" : "off",
                    lockOn.OcclusionTimer, profile != null ? profile.occlusionReleaseTime : 0f);
            }
            sb.Append("Last release: ").Append(lockOn.LastReleaseReason).Append('\n');
            if (playerCamera != null)
            {
                sb.AppendFormat("Cam yaw {0:F1} (target {1:F1})  pitch {2:F1} (target {3:F1})\n",
                    playerCamera.Yaw, target != null ? playerCamera.LockDesiredYaw : float.NaN,
                    playerCamera.Pitch, target != null ? playerCamera.LockDesiredPitch : float.NaN);
                sb.AppendFormat("Radius {0:F2} (target {1:F2})  framing {2}  camera view {3}\n", playerCamera.Radius, playerCamera.DesiredRadius,
                    target == null ? "-" : playerCamera.LockFramingFeasible ? "ok" : "IMPOSSIBLE",
                    target == null ? "-" : playerCamera.LockTargetInView ? "clear" : "blocked");
                var cam = lockOn.ViewCamera;
                if (target != null && cam != null && player != null)
                {
                    Vector3 toTarget = target.TargetPosition - player.transform.position; toTarget.y = 0f;
                    Vector3 camToPlayer = player.transform.position - cam.transform.position; camToPlayer.y = 0f;
                    sb.AppendFormat("Collinear error {0:F2} deg\n", Vector3.Angle(camToPlayer, toTarget));
                }
            }
            if (player != null)
            {
                sb.AppendFormat("Speed {0:F2} m/s  grounded {1}\n", player.HorizontalSpeed, player.IsGrounded);
                if (target != null)
                {
                    Vector3 o = player.transform.position - target.transform.position; o.y = 0f;
                    sb.AppendFormat("Orbit radius (to target root) {0:F3} m\n", o.magnitude);
                }
            }
            if (controls != null && controls.LastAction.Length > 0) sb.Append("Last action: ").Append(controls.LastAction).Append('\n');
            sb.Append("[ ] zone  Home reset  K kill  L disable  Del destroy  R restore  M movers  B cutscene  F9 overlay");
            return sb.ToString();
        }

        void OnGUI()
        {
            style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, wordWrap = false };
            var content = new GUIContent(text);
            Vector2 size = style.CalcSize(content);
            GUI.Box(new Rect(10f, Screen.height - size.y - 10f, size.x + 8f, size.y), content, style);
        }
    }
}
