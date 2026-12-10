using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 락온 PlayMode 테스트 공통 준비: 실제 Player·PlayerCameraRig 프리팹(PlayerLockOn·LockOnMarker 포함)과 Cinemachine Brain.
    /// 플레이어는 원점에서 +Z를 보고, 카메라는 그 뒤에 있다. PlayerInputReader는 끄고 테스트가 직접 입력을 넣는다.
    /// </summary>
    public abstract class LockOnFixture
    {
        protected GameObject player, rig, ground;
        protected PlayerController pc;
        protected PlayerCameraController cam;
        protected PlayerLockOn lockOn;
        protected PlayerInputReader reader;
        protected LockOnMarker marker;
        protected Camera unityCamera;
        protected LockOnTargetProfile normalProfile, bossProfile;
        protected readonly List<Object> extras = new();

        protected static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        protected IEnumerator SetUpWorld()
        {
#if UNITY_EDITOR
            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0, -0.5f, 0);
            ground.transform.localScale = new Vector3(200, 1, 200);
            var playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player/Player.prefab");
            var rigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player/PlayerCameraRig.prefab");
            player = Object.Instantiate(playerPrefab);
            pc = player.GetComponent<PlayerController>();
            reader = player.GetComponent<PlayerInputReader>();
            reader.enabled = false;
            pc.ManualSimulation = true;
            lockOn = player.GetComponent<PlayerLockOn>();
            rig = Object.Instantiate(rigPrefab);
            cam = rig.GetComponentInChildren<PlayerCameraController>();
            cam.Bind(pc);
            unityCamera = rig.GetComponentInChildren<Camera>();
            lockOn.ViewCamera = unityCamera;
            marker = rig.GetComponentInChildren<LockOnMarker>();
            normalProfile = ScriptableObject.CreateInstance<LockOnTargetProfile>();
            bossProfile = ScriptableObject.CreateInstance<LockOnTargetProfile>();
            bossProfile.useInitialDistanceLimit = false;
            bossProfile.useDistanceRelease = false;
            bossProfile.requireOnScreenForInitialLock = false;
            bossProfile.cameraRadius = 6f;
            bossProfile.framingHeight = 3f;
            extras.Add(normalProfile);
            extras.Add(bossProfile);
            Physics.SyncTransforms();
#endif
            yield return null;
            yield return null;
            Settle();
            cam.SnapBehind(0f);
            yield return WaitSeconds(0.1f);
        }

        protected void TearDownWorld()
        {
            Time.captureDeltaTime = 0f;
            if (lockOn != null) lockOn.ReleaseLock(LockOnReleaseReason.Manual);
            foreach (var o in extras) if (o != null) Object.Destroy(o);
            extras.Clear();
            Object.Destroy(rig);
            Object.Destroy(player);
            Object.Destroy(ground);
        }

        protected void Settle()
        {
            for (int i = 0; i < 30; i++) { pc.SetCommand(default); pc.Simulate(1f / 60f); }
        }

        protected static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
            yield return null;
        }

        /// <summary>캡슐 몸(콜라이더)과 몸 중앙 기준점을 가진 일반 대상.</summary>
        protected LockOnTarget MakeTarget(string name, Vector3 foot, LockOnTargetProfile profile = null, float height = 2f, float diameter = 1f)
        {
            var root = new GameObject(name);
            root.transform.position = foot;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height / 2f, 0f);
            body.transform.localScale = new Vector3(diameter, height / 2f, diameter);
            var point = new GameObject("TargetPoint").transform;
            point.SetParent(root.transform, false);
            point.localPosition = new Vector3(0f, height / 2f, 0f);
            var target = root.AddComponent<LockOnTarget>();
            target.Configure(profile != null ? profile : normalProfile, point);
            extras.Add(root);
            Physics.SyncTransforms();
            return target;
        }

        /// <summary>큰 상자 콜라이더 몸을 가진 임시 보스.</summary>
        protected LockOnTarget MakeBoss(Vector3 foot)
        {
            var root = new GameObject("Boss");
            root.transform.position = foot;
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            body.transform.localScale = new Vector3(2.4f, 3.2f, 4.5f);
            var point = new GameObject("TargetPoint").transform;
            point.SetParent(root.transform, false);
            point.localPosition = new Vector3(0f, 1.6f, 0f);
            var target = root.AddComponent<LockOnTarget>();
            target.Configure(bossProfile, point);
            extras.Add(root);
            Physics.SyncTransforms();
            return target;
        }

        protected GameObject Wall(Vector3 center, Vector3 size)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "Wall";
            w.transform.position = center;
            w.transform.localScale = size;
            extras.Add(w);
            Physics.SyncTransforms();
            return w;
        }

        /// <summary>카메라가 대상 쪽을 보도록 맞추고 Brain이 실제 카메라를 갱신할 때까지 기다린다.</summary>
        protected IEnumerator Frames(int count = 2)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>카메라·앨리스·대상 수평 일직선 오차 deg.</summary>
        protected float CollinearError(LockOnTarget target)
        {
            Vector3 toTarget = target.TargetPosition - player.transform.position; toTarget.y = 0f;
            Vector3 camToPlayer = player.transform.position - unityCamera.transform.position; camToPlayer.y = 0f;
            return Vector3.Angle(camToPlayer, toTarget);
        }
    }
}
