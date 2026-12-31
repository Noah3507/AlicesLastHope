using System;
using AlicesLastHope.Combat;
using AlicesLastHope.Enemies;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using UnityEngine;

namespace AlicesLastHope.Arena
{
    /// <summary>
    /// 경기장 유니콘 전투 한 판의 시작과 정리(Step 21-1): 보스 켜기, 관문 틈을 막는 투명벽, 카메라 거리, 체력바.
    /// 어떤 이유로 끝나도 <see cref="End"/> 한 곳에서 되돌린다. 처치 기록·보상·목표·승리 화면은 여기 없다(21-2에서 잇는다).
    /// 21-1에서는 개발 키로만 시작한다.
    /// </summary>
    [DefaultExecutionOrder(60)] // ArenaFlow(50) 뒤
    [DisallowMultipleComponent]
    public sealed class ArenaBossFight : MonoBehaviour
    {
        public const string BossName = "흔들말";

        public enum EndReason { None, BossDefeated, PlayerDied, Aborted }

        [SerializeField] ArenaFlow flow;
        [SerializeField] UnicornBossLink boss;
        [SerializeField] OfficialUi ui;
        [SerializeField] PlayerCameraController playerCamera;
        [Tooltip("관문 두 곳의 틈을 막는 투명벽. 전투 중에만 켠다.")]
        [SerializeField] GameObject gateWalls;
        [Tooltip("전투 중 카메라 거리 m [임시]. 후보 4.5 / 5 / 6.")]
        [SerializeField, Min(1f)] float cameraDistance = 5f;
        [Tooltip("앨리스가 중심에서 이 거리보다 멀어지면 전투를 중단한다 m.")]
        [SerializeField, Min(1f)] float leaveRadius = 46f;

        bool subscribed, cameraHeld;
        float startTime;

        public UnicornBossLink Boss => boss;
        public GameObject GateWalls => gateWalls;
        /// <summary>전투 중인지(보스가 쓰러지는 동작은 포함하지 않는다).</summary>
        public bool IsActive { get; private set; }
        public EndReason LastEnd { get; private set; }
        /// <summary>이번(또는 마지막) 전투 시간 s. 게임 시간 기준.</summary>
        public float Seconds { get; private set; }
        public event Action<EndReason> Ended;

        public float CameraDistance
        {
            get => cameraDistance;
            set
            {
                cameraDistance = Mathf.Max(1f, value);
                if (cameraHeld) playerCamera.DistanceOverride = cameraDistance;
            }
        }

        /// <summary>처음부터 시작하거나, 진행 중이면 처음부터 다시. 앨리스는 관문 안쪽에 선다.</summary>
        public bool StartFight()
        {
            if (!flow.InFreePlay || !isActiveAndEnabled) return false;
            Subscribe();
            flow.PlaceAt(flow.InsideSpawn);
            gateWalls.SetActive(true);
            cameraHeld = true;
            playerCamera.DistanceOverride = cameraDistance;
            ui.ShowBoss(BossName);
            IsActive = true;
            LastEnd = EndReason.None;
            startTime = Time.time;
            Seconds = 0f;
            if (boss.gameObject.activeSelf) boss.Boss.ResetFight();
            else boss.gameObject.SetActive(true); // 켜지면 원본이 스스로 시작한다(다시 켤 때는 처음부터)
            return true;
        }

        void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;
            boss.HpChanged += OnHpChanged;
            boss.Defeated += OnDefeated;
            boss.Collapsed += OnCollapsed;
            flow.Health.Died += OnPlayerDied;
        }

        void OnDisable()
        {
            Abort();
            if (!subscribed) return;
            subscribed = false;
            if (boss != null)
            {
                boss.HpChanged -= OnHpChanged;
                boss.Defeated -= OnDefeated;
                boss.Collapsed -= OnCollapsed;
            }
            if (flow != null && flow.Health != null) flow.Health.Died -= OnPlayerDied;
        }

        void Update()
        {
            if (!IsActive) return;
            Seconds = Time.time - startTime;
            Vector3 d = flow.Player.transform.position - flow.ArenaCenter.position;
            bool left = new Vector2(d.x, d.z).magnitude > leaveRadius;
            if (left || flow.Cutscenes.IsRunning || flow.Director.IsRestarting || flow.Director.IsLoadRequested) Abort();
        }

        void OnHpChanged(int hp, int max)
        {
            if (IsActive) ui.SetBossHp(hp, max);
        }

        void OnDefeated() => End(EndReason.BossDefeated);
        void OnPlayerDied(DamageInfo _) => End(EndReason.PlayerDied);

        /// <summary>쓰러지는 동작이 끝난 뒤 카메라와 관문을 되돌린다.</summary>
        void OnCollapsed()
        {
            if (!IsActive) ReleaseArena();
        }

        /// <summary>강제 종료: 공격과 예고를 바로 지우고 보스를 끈다.</summary>
        public void Abort()
        {
            if (IsActive) End(EndReason.Aborted);
            else ReleaseArena();
        }

        void End(EndReason reason)
        {
            if (!IsActive) return;
            IsActive = false;
            LastEnd = reason;
            Seconds = Time.time - startTime;
            if (ui != null) ui.HideBoss();
            if (reason != EndReason.BossDefeated)
            {
                if (boss != null)
                {
                    boss.Boss.StopFight();
                    if (reason == EndReason.Aborted) boss.gameObject.SetActive(false);
                }
                ReleaseArena();
            }
            Ended?.Invoke(reason);
        }

        void ReleaseArena()
        {
            if (gateWalls != null) gateWalls.SetActive(false);
            if (!cameraHeld) return;
            cameraHeld = false;
            if (playerCamera != null) playerCamera.DistanceOverride = 0f;
        }
    }
}
