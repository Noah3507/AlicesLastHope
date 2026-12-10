using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 락온 이동(DD-023): 대상 기준 방향, A/D 원형 보정, 전환 연속성, 몸 방향, 공중·계단·충돌.
    /// 실제 CharacterController를 고정 dt로 직접 시뮬레이션한다(렌더링 FPS가 아닌 시뮬레이션 프레임률). 튜닝은 D 프리셋 값을 복사해 쓴다.
    /// </summary>
    public sealed class LockOnMovementTests
    {
        PlayerTestWorld world;
        PlayerController Player => world.Player;

        static readonly Vector3 TargetPoint = new Vector3(0f, 1f, 0f);
        const float RadiusTolerance = 0.02f; // 요청서 목표

        [TearDown]
        public void TearDown() => world?.Destroy();

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        static PlayerCommand Lock(Vector2 input, bool sprint = false, bool jump = false, Vector3? target = null) => new PlayerCommand
        {
            lockOn = true, lockInput = input, lockTargetPosition = target ?? TargetPoint, sprint = sprint, jumpPressed = jump,
            lockStabilizeDistance = 0.3f,
        };

        float Radius(Vector3? target = null)
        {
            Vector3 o = Player.transform.position - (target ?? TargetPoint);
            o.y = 0f;
            return o.magnitude;
        }

        void CreateAt(float radius) => Create(new Vector3(0f, 0f, -radius));

        /// <summary>개발 기준 D 프리셋 값으로 테스트 월드를 만든다.</summary>
        void Create(Vector3 spawn, float yaw = 0f)
        {
            world = PlayerTestWorld.Create(spawn, yaw);
#if UNITY_EDITOR
            var d = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerMovementTuning>("Assets/_Game/Data/Player/Presets/PlayerMovementTuning_CandidateD.asset");
            Assert.That(d, Is.Not.Null);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(d), world.Tuning);
            Player.SetTuning(world.Tuning);
#endif
            world.Settle();
        }

        // ---------------------------------------------------------------- orbit radius

        [Test]
        public void Orbit_StationaryTarget_RadiusHeld_WalkRun_FrameRates([Values(3f, 5f)] float radius, [Values(false, true)] bool sprint,
            [Values(30, 60, 144)] int fps)
        {
            CreateAt(radius);
            float r0 = Radius();
            float dt = 1f / fps, maxError = 0f, maxSpeed = 0f;
            float transitionError = 0f;
            world.Run(Lock(new Vector2(1f, 0f), sprint), 10f, dt, t =>
            {
                float e = Mathf.Abs(Radius() - r0);
                if (t < 0.5f) transitionError = Mathf.Max(transitionError, e); else maxError = Mathf.Max(maxError, e);
                maxSpeed = Mathf.Max(maxSpeed, Player.HorizontalSpeed);
            });
            float expectedSpeed = sprint ? world.Tuning.runSpeed : world.Tuning.walkSpeed;
            Measure($"orbit D r={radius} sprint={sprint} {fps}fps: start-0.5s err {transitionError:F4} m, steady err {maxError:F4} m, speed {maxSpeed:F2}");
            Assert.That(transitionError, Is.LessThanOrEqualTo(RadiusTolerance), "acceleration phase");
            Assert.That(maxError, Is.LessThanOrEqualTo(RadiusTolerance), "10 s steady orbit");
            Assert.That(maxSpeed, Is.EqualTo(expectedSpeed).Within(0.01f));
        }

        [Test]
        public void Orbit_A_And_Hitches_RadiusHeld([Values(0.1f, 0.2f)] float hitch)
        {
            CreateAt(3f);
            float r0 = Radius(), maxError = 0f;
            System.Action<float> track = _ => maxError = Mathf.Max(maxError, Mathf.Abs(Radius() - r0));
            world.Run(Lock(new Vector2(-1f, 0f)), 2f, 1f / 60f, track);
            Player.SetCommand(Lock(new Vector2(-1f, 0f)));
            Player.Simulate(hitch);
            track(0f);
            int substeps = Player.LastSubStepCount;
            world.Run(Lock(new Vector2(-1f, 0f)), 2f, 1f / 60f, track);
            Measure($"orbit A r=3 with {hitch}s hitch ({substeps} substeps): max err {maxError:F4} m");
            Assert.That(maxError, Is.LessThanOrEqualTo(RadiusTolerance));
        }

        [Test]
        public void Orbit_StopAfterSprint_DecelerationFollowsCircle()
        {
            CreateAt(3f);
            float r0 = Radius(), maxError = 0f;
            world.Run(Lock(new Vector2(1f, 0f), sprint: true), 2f, 1f / 60f);
            world.Run(Lock(Vector2.zero), 1f, 1f / 60f, _ => maxError = Mathf.Max(maxError, Mathf.Abs(Radius() - r0)));
            Measure($"orbit sprint D then release keys (still locked): max radius error during deceleration {maxError:F4} m");
            Assert.That(maxError, Is.LessThanOrEqualTo(RadiusTolerance));
            Assert.That(Player.HorizontalSpeed, Is.LessThan(0.01f));
        }

        [Test]
        public void Orbit_D_MovesClockwiseAroundTarget_A_Counter()
        {
            CreateAt(4f);
            world.Run(Lock(new Vector2(1f, 0f)), 0.5f, 1f / 60f);
            Assert.That(Player.transform.position.x, Is.GreaterThan(0.5f), "D from south of target moves to +X (right)");
            world.Destroy();
            CreateAt(4f);
            world.Run(Lock(new Vector2(-1f, 0f)), 0.5f, 1f / 60f);
            Assert.That(Player.transform.position.x, Is.LessThan(-0.5f));
        }

        [Test]
        public void Diagonal_KeepsRadialComponent_AndUnitSpeed()
        {
            CreateAt(5f);
            float maxSpeed = 0f;
            world.Run(Lock(new Vector2(1f, 1f)), 1f, 1f / 60f, _ => maxSpeed = Mathf.Max(maxSpeed, Player.HorizontalSpeed));
            float r = Radius();
            Measure($"diagonal W+D 1s: radius 5 -> {r:F3}, speed {maxSpeed:F2}");
            Assert.That(r, Is.LessThan(5f - 1.5f), "approaches the target");
            Assert.That(maxSpeed, Is.EqualTo(world.Tuning.walkSpeed).Within(0.01f), "diagonal is normalized");
        }

        [Test]
        public void W_ApproachesUntilCollider_NoMinimumDistanceForcing()
        {
            CreateAt(5f);
            var body = world.Box("TargetBody", new Vector3(0f, 1f, 0f), new Vector3(1f, 2f, 1f));
            world.Run(Lock(new Vector2(0f, 1f)), 3f, 1f / 60f);
            float z = Player.transform.position.z;
            float capsule = Player.GetComponent<CharacterController>().radius;
            Measure($"W into target collider: stopped at z={z:F3} (body face -0.5, capsule r {capsule:F2})");
            Assert.That(z, Is.LessThan(-0.5f).And.GreaterThan(-0.5f - capsule - 0.1f), "stops at the collider");
            Assert.That(float.IsNaN(Player.transform.position.x), Is.False);
            Assert.That(body.transform.position, Is.EqualTo(new Vector3(0f, 1f, 0f)));
        }

        [Test]
        public void NearTarget_UnderStabilizeDistance_StaysStable()
        {
            Create(Vector3.zero);
            Vector3 overhead = new Vector3(0.1f, 3f, 0.05f); // 머리 위 0.11m: 기준 방향은 직전 값
            Vector3 prev = Player.transform.position;
            float maxJump = 0f;
            world.Run(Lock(new Vector2(1f, 0f), target: overhead), 1f, 1f / 60f, _ =>
            {
                maxJump = Mathf.Max(maxJump, Vector3.Distance(prev, Player.transform.position));
                prev = Player.transform.position;
            });
            Assert.That(float.IsNaN(Player.transform.position.x), Is.False);
            Assert.That(maxJump, Is.LessThan(world.Tuning.walkSpeed / 60f + 0.01f), "no teleport-like jumps");
        }

        // ---------------------------------------------------------------- continuity

        [Test]
        public void LockEntry_DuringRun_NoSpeedJump()
        {
            CreateAt(6f);
            world.Run(PlayerTestWorld.Move(Vector3.right, sprint: true), 1f, 1f / 60f);
            float before = Player.HorizontalSpeed, maxDelta = 0f, prev = before;
            world.Run(Lock(new Vector2(1f, 0f), sprint: true), 0.5f, 1f / 60f, _ =>
            {
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(Player.HorizontalSpeed - prev));
                prev = Player.HorizontalSpeed;
            });
            Measure($"lock entry while running: speed {before:F2}, max per-step change {maxDelta:F3}");
            Assert.That(maxDelta, Is.LessThan(0.05f));
        }

        [Test]
        public void SwitchBetweenWSAndAD_NoSpeedJump_AndReversalKeepsSpeedRule()
        {
            CreateAt(5f);
            world.Run(Lock(new Vector2(0f, 1f)), 0.6f, 1f / 60f);
            float prev = Player.HorizontalSpeed, maxDelta = 0f;
            System.Action<float> track = _ => { maxDelta = Mathf.Max(maxDelta, Mathf.Abs(Player.HorizontalSpeed - prev)); prev = Player.HorizontalSpeed; };
            world.Run(Lock(new Vector2(1f, 0f)), 0.6f, 1f / 60f, track);
            world.Run(Lock(new Vector2(-1f, 0f)), 0.6f, 1f / 60f, track);
            world.Run(Lock(new Vector2(0f, -1f)), 0.6f, 1f / 60f, track);
            Measure($"W->D->A->S switches: max per-step speed change {maxDelta:F3} m/s");
            Assert.That(maxDelta, Is.LessThan(0.05f), "direction changes instantly at constant ground speed (same as free movement rule)");
        }

        [Test]
        public void Release_DeceleratesNormally()
        {
            CreateAt(5f);
            world.Run(Lock(new Vector2(1f, 0f)), 1f, 1f / 60f);
            float speed = Player.HorizontalSpeed;
            Player.SetCommand(default);
            Player.Simulate(1f / 60f);
            Assert.That(Player.HorizontalSpeed, Is.GreaterThan(speed * 0.5f), "no instant stop on release");
            world.Run(default, world.Tuning.walkDecelTime + 0.05f, 1f / 60f);
            Assert.That(Player.HorizontalSpeed, Is.LessThan(0.01f));
        }

        // ---------------------------------------------------------------- facing

        static float FacingErrorToTarget(PlayerController p, Vector3 target)
        {
            Vector3 to = target - p.transform.position; to.y = 0f;
            return Mathf.Abs(Mathf.DeltaAngle(p.FacingYaw, LocomotionMath.YawOf(to)));
        }

        [Test]
        public void Facing_IdleAndWalk_FaceTarget_SprintFacesMove()
        {
            Create(new Vector3(0f, 0f, -4f), 180f);
            world.Run(Lock(Vector2.zero), 0.5f, 1f / 60f);
            Assert.That(FacingErrorToTarget(Player, TargetPoint), Is.LessThan(1f), "idle faces target");
            world.Run(Lock(new Vector2(1f, 0f)), 1f, 1f / 60f);
            Assert.That(FacingErrorToTarget(Player, TargetPoint), Is.LessThan(3f), "walking D faces target");
            world.Run(Lock(new Vector2(1f, 0f), sprint: true), 1f, 1f / 60f);
            float err = FacingErrorToTarget(Player, TargetPoint);
            Measure($"sprint D facing vs target: {err:F1} deg");
            Assert.That(err, Is.EqualTo(90f).Within(8f), "sprinting faces the move (tangent) direction");
            world.Run(Lock(Vector2.zero, sprint: true), 0.6f, 1f / 60f);
            Assert.That(FacingErrorToTarget(Player, TargetPoint), Is.LessThan(2f), "sprint key without input faces target");
        }

        [Test]
        public void Air_FacesTarget_KeepsTakeoffSpeed_AndLands()
        {
            CreateAt(4f);
            world.Run(Lock(new Vector2(1f, 0f), sprint: true), 1f, 1f / 60f);
            float takeoff = Player.HorizontalSpeed;
            Player.SetCommand(Lock(new Vector2(1f, 0f), sprint: true, jump: true));
            Player.Simulate(1f / 60f);
            Assert.That(Player.IsGrounded, Is.False);
            Assert.That(Player.HorizontalSpeed, Is.EqualTo(takeoff).Within(0.05f), "jump keeps ground speed");
            float maxErr = 0f;
            int steps = 0;
            while (!Player.IsGrounded && steps++ < 120)
            {
                Player.SetCommand(Lock(new Vector2(1f, 0f), sprint: true));
                Player.Simulate(1f / 60f);
                if (steps > 20 && !Player.IsGrounded) maxErr = Mathf.Max(maxErr, FacingErrorToTarget(Player, TargetPoint));
            }
            Measure($"lock jump: takeoff {takeoff:F2} m/s, air facing error after 0.33s {maxErr:F1} deg, landed after {steps} steps, radius {Radius():F2}");
            Assert.That(Player.IsGrounded, Is.True);
            Assert.That(maxErr, Is.LessThan(5f), "in the air Alice faces the target");
        }

        [Test]
        public void W_ClimbsStairsTowardTarget()
        {
            Create(new Vector3(0f, 0f, 5f), 180f);
            world.StairsDown(0.2f, 5, 0.4f);
            world.Settle();
            Vector3 target = new Vector3(0f, 2f, -2f);
            world.Run(Lock(new Vector2(0f, 1f), target: target), 4f, 1f / 60f);
            Measure($"W up stairs toward target: y={Player.transform.position.y:F2} z={Player.transform.position.z:F2}");
            Assert.That(Player.transform.position.y, Is.EqualTo(1f).Within(0.05f), "reaches the top platform");
        }

        [Test]
        public void Unlocked_PathUnchanged()
        {
            // 락온 필드 기본값(false)이면 기존 경로: 카메라 기준 이동 그대로
            CreateAt(5f);
            world.Run(PlayerTestWorld.Move(Vector3.right), 1f, 1f / 60f);
            Assert.That(Player.transform.position.x, Is.EqualTo(world.Tuning.walkSpeed * 1f).Within(0.3f));
            Assert.That(Player.transform.position.z, Is.EqualTo(-5f).Within(0.01f));
        }
    }
}
