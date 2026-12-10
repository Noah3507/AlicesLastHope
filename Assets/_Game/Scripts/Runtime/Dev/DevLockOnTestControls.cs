using System.Collections.Generic;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// LockOnTest 씬 개발 조작. 구역 이동·초기화와 대상 사망·비활성화·파괴·복구, 이동기 토글, 컷씬(락온 차단) 토글, 디버그 표시 토글.
    /// 키: [ / ] 구역 이전·다음, Home 현재 구역 초기화, K 사망, L 비활성화, Delete 파괴, R 모든 대상 복구, M 이동기 토글,
    /// B 컷씬 시작·종료, F9 디버그 표시. 기존 이동(WASD·Shift·Space)·F1~F8·Esc·1/2·C·E와 겹치지 않는다.
    /// 실제 게임 기능이 아니며 런타임 시스템이 이 컴포넌트에 의존하지 않는다.
    /// </summary>
    public sealed class DevLockOnTestControls : MonoBehaviour
    {
        [System.Serializable]
        public struct Zone
        {
            public string name;
            public Transform spawn;
        }

        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] PlayerLockOn lockOn;
        [SerializeField] Behaviour debugOverlay;
        [SerializeField] List<Zone> zones = new();

        struct TargetRecord
        {
            public LockOnTarget instance;
            public GameObject template;
            public Transform parent;
            public Vector3 position;
            public Quaternion rotation;
            public string name;
        }

        readonly List<TargetRecord> records = new();
        Transform templateRoot;

        public int ZoneIndex { get; private set; }
        public IReadOnlyList<Zone> Zones => zones;
        public string LastAction { get; private set; } = "";
        public bool CutsceneActive => lockOn != null && lockOn.IsBlocked;

        public void Configure(PlayerController p, PlayerCameraController cam, PlayerLockOn l, Behaviour overlay)
        {
            player = p; playerCamera = cam; lockOn = l; debugOverlay = overlay;
        }

        public void AddZone(string zoneName, Transform spawn) => zones.Add(new Zone { name = zoneName, spawn = spawn });

        void Awake()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (playerCamera == null) playerCamera = FindFirstObjectByType<PlayerCameraController>();
            if (lockOn == null && player != null) lockOn = player.GetComponent<PlayerLockOn>();
        }

        void Start()
        {
            // 복구용 비활성 사본. 파괴된 대상도 원래 상태로 되살릴 수 있다.
            templateRoot = new GameObject("[DevLockOnTargetTemplates]").transform;
            templateRoot.gameObject.SetActive(false);
            foreach (var target in FindObjectsByType<LockOnTarget>(FindObjectsSortMode.InstanceID))
            {
                var t = target.transform;
                var template = Instantiate(target.gameObject, templateRoot);
                template.name = target.name;
                records.Add(new TargetRecord { instance = target, template = template, parent = t.parent, position = t.position, rotation = t.rotation, name = target.name });
            }
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.leftBracketKey.wasPressedThisFrame) GoToZone(ZoneIndex - 1);
            if (k.rightBracketKey.wasPressedThisFrame) GoToZone(ZoneIndex + 1);
            if (k.homeKey.wasPressedThisFrame) GoToZone(ZoneIndex);
            if (k.kKey.wasPressedThisFrame) KillCurrent();
            if (k.lKey.wasPressedThisFrame) DisableCurrent();
            if (k.deleteKey.wasPressedThisFrame) DestroyCurrent();
            if (k.rKey.wasPressedThisFrame) RestoreAll();
            if (k.mKey.wasPressedThisFrame) ToggleMovers();
            if (k.bKey.wasPressedThisFrame) ToggleCutscene();
            if (k.f9Key.wasPressedThisFrame && debugOverlay != null) debugOverlay.enabled = !debugOverlay.enabled;
        }

        /// <summary>구역 시작점으로 이동한다. 락온을 먼저 해제하고 카메라를 시작 방향 뒤로 맞춘다.</summary>
        public void GoToZone(int index)
        {
            if (zones.Count == 0 || player == null) return;
            ZoneIndex = (index % zones.Count + zones.Count) % zones.Count;
            var zone = zones[ZoneIndex];
            if (lockOn != null) lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            Vector3 position = zone.spawn != null ? zone.spawn.position : Vector3.zero;
            float yaw = zone.spawn != null ? zone.spawn.eulerAngles.y : 0f;
            player.Teleport(position, yaw);
            if (playerCamera != null) playerCamera.SnapBehind(yaw);
            LastAction = $"Zone {ZoneIndex + 1}: {zone.name}";
        }

        LockOnTarget Current => lockOn != null ? lockOn.CurrentTarget : null;

        public void KillCurrent()
        {
            var t = Current;
            if (t == null) { LastAction = "Kill: no target"; return; }
            t.NotifyDefeated();
            t.gameObject.SetActive(false);
            LastAction = "Killed " + t.name;
        }

        public void DisableCurrent()
        {
            var t = Current;
            if (t == null) { LastAction = "Disable: no target"; return; }
            t.gameObject.SetActive(false);
            LastAction = "Disabled " + t.name;
        }

        public void DestroyCurrent()
        {
            var t = Current;
            if (t == null) { LastAction = "Destroy: no target"; return; }
            LastAction = "Destroyed " + t.name;
            Destroy(t.gameObject);
        }

        /// <summary>모든 대상을 시작 상태로 되돌린다. 파괴된 대상은 사본으로 다시 만든다.</summary>
        public void RestoreAll()
        {
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r.instance == null)
                {
                    var go = Instantiate(r.template, r.position, r.rotation, r.parent);
                    go.name = r.name;
                    go.SetActive(true);
                    r.instance = go.GetComponent<LockOnTarget>();
                    records[i] = r;
                }
                else
                {
                    r.instance.ResetState();
                    r.instance.transform.SetPositionAndRotation(r.position, r.rotation);
                    var mover = r.instance.GetComponent<DevLockOnTargetMover>();
                    if (mover != null) mover.ResetMotion();
                    r.instance.gameObject.SetActive(true);
                }
            }
            LastAction = "Restored all targets";
        }

        public void ToggleMovers()
        {
            var movers = FindObjectsByType<DevLockOnTargetMover>(FindObjectsSortMode.None);
            bool any = false;
            foreach (var m in movers) any |= m.Moving;
            foreach (var m in movers) m.Moving = !any;
            LastAction = any ? "Movers paused" : "Movers running";
        }

        public void ToggleCutscene()
        {
            if (lockOn == null) return;
            lockOn.SetLockOnBlocked(!lockOn.IsBlocked);
            LastAction = lockOn.IsBlocked ? "Cutscene started (lock-on blocked)" : "Cutscene ended";
        }
    }
}
