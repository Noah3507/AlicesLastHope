#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlicesLastHope.GameFlow;
using AlicesLastHope.LockOn;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 챕터 0-1 초원 게임 씬(Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity)을 실제 Player·PlayerCameraRig로 검증한다.
    /// 이동 경로는 고정 dt 시뮬레이션(ManualSimulation)이고, 카메라 측정은 실제 프레임(Cinemachine LateUpdate)을 쓴다.
    /// 맵 좌표(토끼굴 중심, 회랑 벽)는 아트 원본 씬 기준이며 맵이 바뀌면 다시 확인한다.
    /// </summary>
    public sealed class Chapter01MeadowSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";
        const float Dt = 1f / 60f;
        static readonly Vector3 RabbitHoleCenter = new(-33.88f, 0f, -7.44f);

        PlayerController player;
        PlayerCameraController cam;

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 오프닝을 검증하지 않는 테스트: 오프닝을 이미 본 세션으로 시작한다(Direct 시작, 3단계).
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            player = Object.FindFirstObjectByType<PlayerController>();
            cam = Object.FindFirstObjectByType<PlayerCameraController>();
            Assert.That(player, Is.Not.Null);
            Assert.That(cam, Is.Not.Null);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            GameSessionState.ResetForTests();
            // 맵 씬을 남기면 다음 테스트 클래스의 임시 월드(원점 바닥)와 겹친다. 빈 씬으로 바꾸고 내린다.
            var meadow = SceneManager.GetSceneByPath(ScenePath);
            var empty = SceneManager.CreateScene("Chapter01TestEmpty_" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            if (meadow.IsValid() && meadow.isLoaded) yield return SceneManager.UnloadSceneAsync(meadow);
            yield return null;
        }

        static bool IsBoundary(Collider c, string group)
        {
            var p = c.transform.parent;
            return p != null && p.name == group;
        }

        static float GroundY(float x, float z)
        {
            foreach (var h in Physics.RaycastAll(new Vector3(x, 30f, z), Vector3.down, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (!IsBoundary(h.collider, "Road_InvisibleWalls") && !IsBoundary(h.collider, "RabbitHole_Wall") && h.collider.GetComponentInParent<PlayerController>() == null)
                    return h.point.y;
            return float.NaN;
        }

        /// <summary>투명벽 찾기용 마스크. 게임 씬의 투명벽은 Ignore Raycast(2)라 기본 마스크에 걸리지 않는다.</summary>
        const int WallQueryMask = Physics.DefaultRaycastLayers | (1 << 2);

        static float WallDistance(Vector3 origin, Vector3 dir)
        {
            foreach (var h in Physics.RaycastAll(origin, dir, 40f, WallQueryMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (IsBoundary(h.collider, "Road_InvisibleWalls")) return h.distance;
            return float.NaN;
        }

        /// <summary>x 위치에서 z = -2를 기준으로 양쪽 투명벽을 찾아 회랑 중앙 z와 +z 벽 z를 구한다.</summary>
        static bool Corridor(float x, out float centerZ, out float plusWallZ, out float minusWallZ)
        {
            var probe = new Vector3(x, GroundY(x, -2f) + 1f, -2f);
            float dp = WallDistance(probe, Vector3.forward), dn = WallDistance(probe, Vector3.back);
            plusWallZ = -2f + dp; minusWallZ = -2f - dn;
            centerZ = (plusWallZ + minusWallZ) * 0.5f;
            return !float.IsNaN(dp) && !float.IsNaN(dn);
        }

        static Vector3 OnGround(float x, float z) => new(x, GroundY(x, z), z);

        void Drive(Vector3 worldMove, bool sprint, float seconds, System.Action afterStep = null)
        {
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                player.SetCommand(new PlayerCommand { move = worldMove, sprint = sprint });
                player.Simulate(Dt);
                afterStep?.Invoke();
            }
        }

        // ------------------------------------------------------------- Scene setup

        [UnityTest]
        public IEnumerator Scene_SingleCameraStack_NoTempPlayer_SpawnGrounded()
        {
            int Count<T>() where T : Behaviour => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Count(b => b.isActiveAndEnabled);
            Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled && c.CompareTag("MainCamera")), Is.EqualTo(1));
            Assert.That(Count<Camera>(), Is.EqualTo(1));
            Assert.That(Count<CinemachineBrain>(), Is.EqualTo(1));
            Assert.That(Count<AudioListener>(), Is.EqualTo(1));
            Assert.That(Count<UnityEngine.EventSystems.EventSystem>(), Is.LessThanOrEqualTo(1));
            Assert.That(Count<UnityEngine.InputSystem.PlayerInput>(), Is.EqualTo(0), "Starter Assets PlayerInput must be gone");
            Assert.That(Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<LockOnTarget>(FindObjectsSortMode.None).Length, Is.EqualTo(0), "No test enemies in the game scene");
            Assert.That(GameObject.Find("TEMP_ThirdPersonPlayer"), Is.Null);
            Assert.That(Camera.main, Is.SameAs(Object.FindFirstObjectByType<CinemachineBrain>().GetComponent<Camera>()));

            // 투명벽만 Ignore Raycast(Q-031, DD-027). 지형·나무·토끼굴 흙/샤프트 등은 Default로 남아 카메라·락온에 계속 걸린다.
            int walls = 0;
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                bool wall = IsBoundary(c, "Road_InvisibleWalls") || IsBoundary(c, "RabbitHole_Wall");
                if (wall) { walls++; Assert.That(c.gameObject.layer, Is.EqualTo(2), c.name); }
                else if (!c.isTrigger && c.GetComponentInParent<PlayerController>() == null)
                    Assert.That(c.gameObject.layer, Is.Not.EqualTo(2), $"Only invisible walls may be on Ignore Raycast: {c.name}");
            }
            Assert.That(walls, Is.EqualTo(182));
            Assert.That(Physics.GetIgnoreLayerCollision(0, 2), Is.False, "Layer matrix must keep Default vs Ignore Raycast collisions");

            Vector3 spawn = player.transform.position;
            float t = 0f;
            while (!player.IsGrounded && t < 1f) { t += Time.deltaTime; yield return null; }
            Measure($"spawn {spawn:F2} grounded after {t:F2}s, yaw {player.FacingYaw:F1}");
            Assert.That(player.IsGrounded, Is.True, "Player should be grounded within 1s of spawn");
            Assert.That(Vector3.Distance(player.transform.position, spawn), Is.LessThan(0.1f));
        }

        // ------------------------------------------------------------- Route

        [UnityTest]
        public IEnumerator Route_SpawnToRabbitHole_ReachesAndIsBlockedAtHole()
        {
            player.ManualSimulation = true;
            yield return null;
            var waypoints = new List<Vector3>();
            foreach (float x in new[] { 30f, 20f, 10f, 0f, -10f, -20f, -28f })
                if (Corridor(x, out float zc, out _, out _)) waypoints.Add(new Vector3(x, 0f, zc));
            waypoints.Add(new Vector3(-33.0f, 0f, -5.0f));

            float time = 0f, minY = float.MaxValue; int airborneFrames = 0; int stuck = 0;
            foreach (var wp in waypoints)
            {
                for (int i = 0; i < 60 * 20; i++)
                {
                    Vector3 d = wp - player.transform.position; d.y = 0f;
                    if (d.magnitude < 0.6f) break;
                    Vector3 before = player.transform.position;
                    Drive(d.normalized, true, Dt);
                    time += Dt;
                    minY = Mathf.Min(minY, player.transform.position.y);
                    if (!player.IsGrounded) airborneFrames++;
                    if ((player.transform.position - before).sqrMagnitude < 1e-6f) stuck++;
                    Assert.That(stuck, Is.LessThan(30), $"Stuck before waypoint {wp} at {player.transform.position}");
                }
            }
            Measure($"route: {time:F1}s to rabbit hole front {player.transform.position:F2}, airborne frames {airborneFrames}, min y {minY:F2}");
            Assert.That(Vector3.Distance(new Vector3(player.transform.position.x, 0f, player.transform.position.z), new Vector3(-33.0f, 0f, -5.0f)), Is.LessThan(1f));

            // 토끼굴 중심으로 계속 밀어도 들어가거나 떨어지지 않고, 막혀 있는 동안 Idle이다.
            float y0 = player.transform.position.y, maxLoco = 0f, minDist = float.MaxValue;
            for (int i = 0; i < 240; i++)
            {
                Vector3 d = RabbitHoleCenter - player.transform.position; d.y = 0f;
                Drive(d.normalized, true, Dt);
                if (i > 60) maxLoco = Mathf.Max(maxLoco, player.LocomotionSpeed);
                Vector3 off = player.transform.position - RabbitHoleCenter; off.y = 0f;
                minDist = Mathf.Min(minDist, off.magnitude);
            }
            Measure($"rabbit hole push: min distance to center {minDist:F2}, y {y0:F2}->{player.transform.position.y:F2}, locomotion max {maxLoco:F3}");
            Assert.That(player.transform.position.y, Is.GreaterThan(y0 - 0.2f), "Player must not fall into the rabbit hole");
            Assert.That(minDist, Is.GreaterThan(1.0f));
            Assert.That(player.IsGrounded, Is.True);
            Assert.That(maxLoco, Is.LessThan(IdleThreshold), "Blocked at the hole wall should play Idle, not run in place");
        }

        const float IdleThreshold = 0.5f;

        [UnityTest]
        public IEnumerator RoadInvisibleWall_RunInPlaceIsIdle_SlideKeepsSpeed()
        {
            player.ManualSimulation = true;
            yield return null;
            Assert.That(Corridor(10f, out float zc, out float zp, out _), Is.True);
            player.Teleport(OnGround(10f, zc) + Vector3.up * 0.05f, 0f);
            Drive(Vector3.zero, false, 0.5f);
            // 벽 면의 실제 법선 방향으로 민다(회랑 벽은 z축과 비스듬하다).
            Vector3 origin = player.transform.position + Vector3.up * 1f;
            RaycastHit wallHit = default;
            foreach (var h in Physics.RaycastAll(origin, Vector3.forward, 40f, WallQueryMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (IsBoundary(h.collider, "Road_InvisibleWalls")) { wallHit = h; break; }
            Assert.That(wallHit.collider, Is.Not.Null);
            Vector3 into = -wallHit.normal; into.y = 0f; into.Normalize();
            Drive(into, true, 3f); // 벽까지 달린다
            float maxLoco = 0f;
            Vector3 p0 = player.transform.position;
            Drive(into, true, 1f, () => maxLoco = Mathf.Max(maxLoco, player.LocomotionSpeed));
            float wallGap = Vector3.Dot(wallHit.point - player.transform.position, into);
            Measure($"road wall head-on ({wallHit.collider.name}): gap to wall {wallGap:F2}m, moved {(player.transform.position - p0).magnitude:F3}m in 1s, locomotion max {maxLoco:F3}, commanded {player.HorizontalSpeed:F2}");
            Assert.That(wallGap, Is.LessThan(0.5f), "Player should be against the wall");
            Assert.That(maxLoco, Is.LessThan(0.05f));

            float minLoco = float.MaxValue;
            Vector3 diag = (into + Vector3.Cross(Vector3.up, into)).normalized;
            Drive(diag, true, 0.5f);
            Drive(diag, true, 1f, () => minLoco = Mathf.Min(minLoco, player.LocomotionSpeed));
            Measure($"road wall slide: locomotion min {minLoco:F2}");
            Assert.That(minLoco, Is.GreaterThan(IdleThreshold));
        }

        // ------------------------------------------------------------- Rabbit hole roots (compound collision)

        /// <summary>사용자 재현 위치: 토끼굴 동남쪽, `TreeRoots_Ancient`의 71° 면과 `RabbitHole_Wall` 사이 틈(2026-12-11 직접 플레이).</summary>
        static readonly Vector3 RootCreaseApproachStart = new(-31.2f, 0f, -9f);

        void Rest(float seconds = 0.5f) => Drive(Vector3.zero, false, seconds);

        /// <summary>현재 위치에서 8방향 입력을 각각 1초 줘서 가장 멀리 간 거리. 매번 같은 위치에서 다시 시작한다.</summary>
        float BestEscape(Vector3 from, float dt, out float bestYaw)
        {
            float best = 0f; bestYaw = -1f;
            for (int a = 0; a < 360; a += 45)
            {
                player.Teleport(from, 0f);
                var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                int steps = Mathf.RoundToInt(1f / dt);
                for (int i = 0; i < steps; i++) { player.SetCommand(new PlayerCommand { move = dir }); player.Simulate(dt); }
                float moved = (player.transform.position - from).magnitude;
                if (moved > best) { best = moved; bestYaw = a; }
            }
            return best;
        }

        static float DistanceToHole(Vector3 p) { p.y = 0f; return Vector3.Distance(p, RabbitHoleCenter); }

        [UnityTest]
        public IEnumerator RootCrease_UserRepro_RestsSupported_AndEscapes()
        {
            player.ManualSimulation = true;
            yield return null;
            player.Teleport(OnGround(RootCreaseApproachStart.x, RootCreaseApproachStart.z), 270f);
            Rest();
            float minVy = 0f;
            Drive(Vector3.left, false, 3f, () => minVy = Mathf.Min(minVy, player.VerticalVelocity));
            Vector3 p0 = player.transform.position;
            float maxLoco = 0f; bool alwaysSupported = true;
            Drive(Vector3.left, false, 1f, () => { maxLoco = Mathf.Max(maxLoco, player.LocomotionSpeed); alwaysSupported &= player.HasSupport; });
            Vector3 rest = player.transform.position;
            Measure($"root crease: rest {rest:F2} grounded {player.IsGrounded} support {player.HasSupport} vy {player.VerticalVelocity:F2} (min {minVy:F2}), moved {(rest - p0).magnitude:F3}, locomotion max {maxLoco:F3}, hole distance {DistanceToHole(rest):F2}");
            // 수정 전: 공중 판정, 낙하 속도 -30 고정, 어느 방향으로도 0m.
            Assert.That(player.VerticalVelocity, Is.GreaterThan(-1f), "Fall speed must not build up while the fall is blocked");
            Assert.That(alwaysSupported, Is.True, "Resting in the crease must not show the airborne pose");
            Assert.That(maxLoco, Is.LessThan(IdleThreshold), "Pushing into the crease plays Idle");
            Assert.That(DistanceToHole(rest), Is.GreaterThan(1.0f));

            float best = BestEscape(rest, Dt, out float yaw);
            Measure($"root crease escape: best {best:F2}m toward yaw {yaw}");
            Assert.That(best, Is.GreaterThan(1.5f), "Moving away from the crease must get the player out");
        }

        [UnityTest]
        public IEnumerator RootCrease_FrameTimes_NoHoverOrPermanentStuck([Values(1f / 30f, 1f / 144f, 0.1f)] float dt)
        {
            player.ManualSimulation = true;
            yield return null;
            int runs = 0, rests = 0, failures = 0;
            var report = new System.Text.StringBuilder();
            var starts = new[] { new Vector2(-31.2f, -9f), new Vector2(-32.2f, -10f), new Vector2(-31.2f, -12f), new Vector2(-30.2f, -9f), new Vector2(-32.2f, -12f) };
            foreach (var st in starts)
                foreach (int yaw in new[] { 225, 270, 315 })
                    foreach (int mode in new[] { 0, 1, 2 }) // 걷기, 달리기, 점프하며 접근
                    {
                        runs++;
                        player.Teleport(OnGround(st.x, st.y) + Vector3.up * 0.02f, yaw);
                        for (int i = 0; i < Mathf.RoundToInt(0.5f / dt); i++) { player.SetCommand(default); player.Simulate(dt); }
                        var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                        int steps = Mathf.RoundToInt(3f / dt);
                        float minHoleDist = float.MaxValue, minY = float.MaxValue;
                        int tail = Mathf.RoundToInt(0.5f / dt), unsupportedTail = 0;
                        Vector3 tailStart = Vector3.zero;
                        for (int i = 0; i < steps; i++)
                        {
                            bool jump = mode == 2 && i % Mathf.Max(1, Mathf.RoundToInt(0.8f / dt)) == 0;
                            player.SetCommand(new PlayerCommand { move = dir, sprint = mode >= 1, jumpPressed = jump });
                            player.Simulate(dt);
                            minHoleDist = Mathf.Min(minHoleDist, DistanceToHole(player.transform.position));
                            minY = Mathf.Min(minY, player.transform.position.y);
                            if (i == steps - tail) tailStart = player.transform.position;
                            if (i > steps - tail && !player.IsGrounded && !player.HasSupport) unsupportedTail++;
                        }
                        Vector3 end = player.transform.position;
                        // 공중 정지: 마지막 0.5초 내내 받쳐지지 않은(공중 자세) 상태인데 위치가 거의 변하지 않음. 점프 중 순간적인 공중 프레임은 제외된다.
                        bool hovering = unsupportedTail >= tail - 1 && (end - tailStart).magnitude < 0.05f;
                        bool entered = minHoleDist < 1.0f || minY < -0.5f;
                        float best = 99f;
                        if (!player.IsGrounded) { rests++; best = BestEscape(end, dt, out _); }
                        if (hovering || entered || best < 0.5f)
                        {
                            failures++;
                            report.AppendLine($"  start {st} yaw {yaw} mode {mode}: end {end:F2} hover {hovering} entered {entered} escape {best:F2}");
                        }
                    }
            Measure($"root approach dt {dt:F4}: runs {runs}, ended off-ground {rests}, failures {failures}\n{report}");
            Assert.That(failures, Is.EqualTo(0), report.ToString());
        }

        [UnityTest]
        public IEnumerator RabbitHolePerimeter_BothDirections_NeverEntersOrSticks([Values(false, true)] bool clockwise, [Values(false, true)] bool sprint)
        {
            player.ManualSimulation = true;
            yield return null;
            const float radius = 2.3f;
            Vector3 Ring(float deg) { var p = RabbitHoleCenter + Quaternion.Euler(0f, deg, 0f) * Vector3.forward * radius; return OnGround(p.x, p.z); }
            player.Teleport(Ring(45f) + Vector3.up * 0.02f, 0f);
            Rest();
            float minHoleDist = float.MaxValue, minY = float.MaxValue;
            int windows = 0, blockedWindows = 0, stuckWindows = 0;
            Vector3 windowStart = player.transform.position;
            var report = new System.Text.StringBuilder();
            int steps = Mathf.RoundToInt(16f / Dt), window = Mathf.RoundToInt(1f / Dt);
            for (int i = 1; i <= steps; i++)
            {
                Vector3 off = player.transform.position - RabbitHoleCenter; off.y = 0f;
                Vector3 tangent = Vector3.Cross(Vector3.up, off.normalized) * (clockwise ? -1f : 1f);
                Vector3 radial = off.normalized * Mathf.Clamp(radius - off.magnitude, -1f, 1f);
                player.SetCommand(new PlayerCommand { move = (tangent + radial).normalized, sprint = sprint });
                player.Simulate(Dt);
                minHoleDist = Mathf.Min(minHoleDist, DistanceToHole(player.transform.position));
                minY = Mathf.Min(minY, player.transform.position.y);
                if (i % window == 0)
                {
                    windows++;
                    Vector3 now = player.transform.position;
                    if ((now - windowStart).magnitude < 0.1f)
                    {
                        blockedWindows++;
                        // 뿌리에 막힌 것은 정상이다. 다른 방향으로는 빠져나올 수 있어야 한다.
                        float best = BestEscape(now, Dt, out _);
                        if (best < 0.5f) { stuckWindows++; report.AppendLine($"  stuck at {now:F2} escape {best:F2}"); }
                        player.Teleport(now, 0f);
                        // 막힌 쪽을 돌아 반대 방향으로 계속 돈다.
                        clockwise = !clockwise;
                    }
                    windowStart = player.transform.position;
                }
            }
            Measure($"perimeter cw {clockwise} sprint {sprint}: windows {windows}, blocked {blockedWindows}, stuck {stuckWindows}, min hole distance {minHoleDist:F2}, min y {minY:F2}\n{report}");
            Assert.That(minHoleDist, Is.GreaterThan(1.0f), "Must not get past the rabbit hole walls");
            Assert.That(minY, Is.GreaterThan(-0.5f), "Must not fall into the rabbit hole");
            Assert.That(stuckWindows, Is.EqualTo(0), report.ToString());
        }

        // ------------------------------------------------------------- Camera and lock-on vs invisible walls

        [UnityTest]
        public IEnumerator RoadInvisibleWall_JumpIntoWall_StaysInsideAndLandsIdle()
        {
            player.ManualSimulation = true;
            yield return null;
            Assert.That(Corridor(10f, out float zc, out _, out _), Is.True);
            player.Teleport(OnGround(10f, zc) + Vector3.up * 0.05f, 0f);
            Drive(Vector3.zero, false, 0.5f);
            Vector3 origin = player.transform.position + Vector3.up;
            RaycastHit wallHit = default;
            foreach (var h in Physics.RaycastAll(origin, Vector3.forward, 40f, WallQueryMask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (IsBoundary(h.collider, "Road_InvisibleWalls")) { wallHit = h; break; }
            Assert.That(wallHit.collider, Is.Not.Null);
            Vector3 into = -wallHit.normal; into.y = 0f; into.Normalize();
            Drive(into, true, 3f);
            bool airborne = false;
            for (int i = 0; i < 90; i++)
            {
                player.SetCommand(new PlayerCommand { move = into, sprint = true, jumpPressed = i == 0 });
                player.Simulate(Dt);
                airborne |= !player.IsGrounded;
            }
            float maxLoco = 0f;
            Drive(into, true, 0.5f, () => maxLoco = Mathf.Max(maxLoco, player.LocomotionSpeed));
            float gap = Vector3.Dot(wallHit.point - player.transform.position, into);
            Measure($"jump into road wall: airborne {airborne}, gap {gap:F2}m, grounded {player.IsGrounded}, locomotion max {maxLoco:F3}");
            Assert.That(airborne, Is.True);
            Assert.That(player.IsGrounded, Is.True);
            Assert.That(gap, Is.GreaterThan(0f), "Player must stay inside the road wall");
            Assert.That(gap, Is.LessThan(0.5f));
            Assert.That(maxLoco, Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator LockOn_SeesAcrossInvisibleWall_ButNotThroughTree()
        {
            player.ManualSimulation = true;
            yield return null;
            var lockOn = player.GetComponent<PlayerLockOn>();
            var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<LockOnTargetProfile>("Assets/_Game/Data/LockOn/LockOnProfile_NormalEnemy.asset");
            var go = new GameObject("TEMP_TestTarget");
            var point = new GameObject("Point").transform;
            point.SetParent(go.transform, false);
            point.localPosition = Vector3.up;
            var target = go.AddComponent<LockOnTarget>();
            target.Configure(profile, point);
            try
            {
                Assert.That(Corridor(15f, out float zc, out float zp, out _), Is.True);
                player.Teleport(OnGround(15f, zp - 0.6f), 0f);
                go.transform.position = OnGround(15f, zp + 4f);
                Physics.SyncTransforms();
                Assert.That(lockOn.IsVisible(lockOn.EyePosition, target), Is.True, "Invisible wall must not block lock-on line of sight");

                // 실제 나무 줄기(Default)는 계속 가린다. 양쪽에 지면이 있고 앨리스가 설 수 있으며 줄기가 가시선을 막는 나무를 고른다.
                bool found = false;
                foreach (var trunk in Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None).Where(c => c.transform.root.name == "Trees_Temp"))
                {
                    Vector3 c0 = trunk.bounds.center; c0.y = 0f;
                    foreach (var side in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                    {
                        Vector3 a = OnGround(c0.x - 3f * side.x, c0.z - 3f * side.z), b = OnGround(c0.x + 3f * side.x, c0.z + 3f * side.z);
                        if (float.IsNaN(a.y) || float.IsNaN(b.y)) continue;
                        if (Physics.CheckCapsule(a + Vector3.up * 0.3f, a + Vector3.up * 1.2f, 0.25f, Physics.DefaultRaycastLayers | (1 << 2), QueryTriggerInteraction.Ignore)) continue;
                        Vector3 eye = a + Vector3.up * lockOn.Tuning.eyeHeight, tp = b + Vector3.up;
                        if (!Physics.Raycast(eye, (tp - eye).normalized, out var first, Vector3.Distance(eye, tp), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || first.collider != trunk) continue;
                        player.Teleport(a, 0f);
                        go.transform.position = b;
                        Physics.SyncTransforms();
                        Assert.That(trunk.gameObject.layer, Is.EqualTo(0));
                        Assert.That(lockOn.IsVisible(lockOn.EyePosition, target), Is.False, $"Tree trunk {trunk.name} must still block lock-on");
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                Assert.That(found, Is.True, "No suitable tree found for the occlusion check");
            }
            finally { Object.Destroy(go); }
        }

        [UnityTest]
        public IEnumerator Camera_NotPulledInByInvisibleWalls()
        {
            player.ManualSimulation = true;
            var brainTf = Object.FindFirstObjectByType<CinemachineBrain>().transform;
            Assert.That(Corridor(15f, out _, out float zp, out _), Is.True);
            // 원본(Default)에서는 이 위치·방향에서 카메라가 0.5~0.6m까지 당겨졌다(2026-12-11 측정).
            var cases = new[]
            {
                (OnGround(15f, zp - 0.6f), 150f),
                (OnGround(15f, zp - 0.6f), 180f),
                (OnGround(-33.56f, -5.72f), 0f), // 토끼굴 앞
            };
            foreach (var (pos, yaw) in cases)
            {
                player.Teleport(pos + Vector3.up * 0.02f, yaw);
                cam.SnapBehind(yaw);
                for (int f = 0; f < 30; f++) yield return null;
                float d = Vector3.Distance(brainTf.position, cam.Pivot.position);
                Measure($"camera at {pos:F1} yaw {yaw}: distance {d:F2} (radius {cam.Radius:F2})");
                Assert.That(d, Is.GreaterThan(2.5f), $"Camera pulled in by an invisible wall at {pos} yaw {yaw}");
            }
        }


        /// <summary>
        /// 투명벽 근처에서 카메라를 한 바퀴 돌리며 카메라-피벗 거리를 Default(원본)/벽 없음/Ignore Raycast(현재 게임 씬) 세 조건으로 비교한다(측정 전용, 런타임에만 바꾸고 저장하지 않음).
        /// 실제 프레임을 기다리므로 느리다(Explicit).
        /// </summary>
        [UnityTest, Explicit("Measurement: slow real-frame camera sweep")]
        public IEnumerator Measure_CameraPullInNearInvisibleWalls()
        {
            player.ManualSimulation = true;
            var brainTf = Object.FindFirstObjectByType<CinemachineBrain>().transform;
            var road = GameObject.Find("Road_InvisibleWalls").GetComponentsInChildren<BoxCollider>(true);
            var hole = GameObject.Find("RabbitHole_Wall").GetComponentsInChildren<BoxCollider>(true);
            void Mode(BoxCollider[] cols, int m) { foreach (var c in cols) { c.enabled = m != 1; c.gameObject.layer = m == 2 ? 2 : 0; } Physics.SyncTransforms(); }
            string[] names = { "Default (original)", "walls off", "Ignore Raycast (current)" };
            Time.timeScale = 4f;

            var spots = new List<(string label, Vector3 pos)>();
            foreach (float x in new[] { 35f, 15f, -5f, -25f })
                if (Corridor(x, out float zc, out float zp, out float zn))
                {
                    spots.Add(($"x{x} center", OnGround(x, zc)));
                    spots.Add(($"x{x} +wall0.6", OnGround(x, zp - 0.6f)));
                    spots.Add(($"x{x} -wall0.6", OnGround(x, zn + 0.6f)));
                }
            var holeSpot = OnGround(-33.56f, -5.72f);

            float[] yaws = Enumerable.Range(0, 12).Select(i => i * 30f).ToArray();
            IEnumerator Sample(Vector3 pos, float yaw, float[] outArr, int idx)
            {
                player.Teleport(pos + Vector3.up * 0.02f, yaw);
                cam.SnapBehind(yaw);
                for (int f = 0; f < 12; f++) yield return null; // timeScale 4 → 약 0.8s 게임 시간
                outArr[idx] = Vector3.Distance(brainTf.position, cam.Pivot.position);
            }

            var dist = new float[3][];
            var summary = new System.Text.StringBuilder();
            int[] pulledCount = new int[3]; int total = 0; float[] maxPull = new float[3];
            foreach (var (label, pos) in spots)
            {
                for (int m = 0; m < 3; m++)
                {
                    Mode(road, m);
                    dist[m] = new float[yaws.Length];
                    for (int i = 0; i < yaws.Length; i++) yield return Sample(pos, yaws[i], dist[m], i);
                }
                Mode(road, 2);
                var line = new System.Text.StringBuilder($"{label}:");
                for (int i = 0; i < yaws.Length; i++)
                {
                    total++;
                    for (int m = 0; m < 3; m++)
                    {
                        float pull = dist[1][i] - dist[m][i];
                        if (pull > 0.3f) pulledCount[m]++;
                        maxPull[m] = Mathf.Max(maxPull[m], pull);
                    }
                    if (dist[1][i] - dist[0][i] > 0.3f) line.Append($" yaw{yaws[i]:0}={dist[0][i]:F1}/{dist[1][i]:F1}");
                }
                summary.AppendLine(line.ToString());
            }
            for (int m = 0; m < 3; m++)
                Measure($"road walls {names[m]}: pulled-in >0.3m (vs walls off) {pulledCount[m]}/{total}, max pull {maxPull[m]:F2}m");
            Measure("pulled samples (as-is/off distance):\n" + summary);

            var hd = new float[3][];
            for (int m = 0; m < 3; m++)
            {
                Mode(hole, m);
                hd[m] = new float[yaws.Length];
                for (int i = 0; i < yaws.Length; i++) yield return Sample(holeSpot, yaws[i], hd[m], i);
            }
            Mode(hole, 2);
            for (int m = 0; m < 3; m++)
            {
                int n = 0; float mp = 0f;
                for (int i = 0; i < yaws.Length; i++) { float p = hd[1][i] - hd[m][i]; if (p > 0.3f) n++; mp = Mathf.Max(mp, p); }
                Measure($"rabbit hole walls {names[m]}: pulled-in {n}/{yaws.Length}, max pull {mp:F2}m, distances {string.Join(",", hd[m].Select(v => v.ToString("F1")))}");
            }
            Time.timeScale = 1f;
        }
    }
}
#endif
