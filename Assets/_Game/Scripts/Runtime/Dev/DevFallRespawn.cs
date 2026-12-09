using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용: 플레이어가 일정 높이 아래로 떨어지면 시작 위치로 되돌린다. 실제 게임의 추락 규칙이 아니다(Q-012, Q-014).
    /// </summary>
    public sealed class DevFallRespawn : MonoBehaviour
    {
        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] Transform spawnPoint;
        [SerializeField] float killHeight = -10f;

        public int RespawnCount { get; private set; }

        void Awake()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (playerCamera == null) playerCamera = FindFirstObjectByType<PlayerCameraController>();
        }

        void LateUpdate()
        {
            if (player != null && player.transform.position.y < killHeight) Respawn();
        }

        public void Respawn()
        {
            Vector3 position = spawnPoint != null ? spawnPoint.position : Vector3.zero;
            float yaw = spawnPoint != null ? spawnPoint.eulerAngles.y : 0f;
            player.Teleport(position, yaw);
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            RespawnCount++;
        }
    }
}
