using System;
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 8 정식 앨리스: 실제 Player 프리팹(앨리스 모델·PlayerLocomotion.controller)으로 이동 상태에 따른 Animator 상태,
    /// 점프 시각 이중 상승 방지, 낙하·착지·순간 이동 처리, 무기 숨김, 근접 반투명을 실제 런타임에서 확인한다.
    /// 시각적 자연스러움(발 미끄러짐·보폭)은 판정하지 않고 측정값만 남긴다(사용자 검수 항목).
    /// </summary>
    public sealed class AliceAnimationTests
    {
        GameObject player, ground;
        readonly List<GameObject> extras = new();
        PlayerController pc;
        Animator animator;
        Transform hips, toeL, toeR, head;

        static readonly string[] StateNames = { "Locomotion", "JumpStart", "JumpRun", "Airborne", "Land" };

        static void Measure(string message)
        {
            TestContext.WriteLine(message);
            Debug.Log("[Measure] " + message);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 프레임 시간을 1/60초로 고정한다: 물리(Simulate)와 Animator가 같은 시간으로 진행해 느린 PC·포커스 없는 에디터에서도 결과가 같다.
            Time.captureDeltaTime = 1f / 60f;
#if UNITY_EDITOR
            ground = Box("Ground", new Vector3(0, -0.5f, 0), new Vector3(100, 1, 100));
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Player/Player.prefab");
            player = UnityEngine.Object.Instantiate(prefab);
            pc = player.GetComponent<PlayerController>();
            player.GetComponent<PlayerInputReader>().enabled = false;
            pc.ManualSimulation = true;
            animator = player.GetComponentInChildren<PlayerAnimatorBridge>().Animator;
            var model = animator.transform;
            hips = model.Find("Alice/hips");
            head = model.Find("Alice/hips/spine/chest/upper_chest/neck/head");
            toeL = model.Find("Alice/hips/thigh.L/shin.L/foot.L/toe.L/toe.L_end");
            toeR = model.Find("Alice/hips/thigh.R/shin.R/foot.R/toe.R/toe.R_end");
            Physics.SyncTransforms();
#endif
            yield return null;
            for (int i = 0; i < 30; i++) { pc.SetCommand(default); pc.Simulate(1f / 60f); }
            yield return Drive(default, 0.5f);
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            foreach (var go in extras) if (go != null) UnityEngine.Object.Destroy(go);
            extras.Clear();
            UnityEngine.Object.Destroy(player);
            UnityEngine.Object.Destroy(ground);
        }

        GameObject Box(string name, Vector3 center, Vector3 size)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.transform.position = center;
            b.transform.localScale = size;
            if (ground != null) extras.Add(b);
            Physics.SyncTransforms();
            return b;
        }

        string State()
        {
            var info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            foreach (var n in StateNames) if (info.IsName(n)) return n;
            return "?";
        }

        float Speed => animator.GetFloat(PlayerAnimatorBridge.SpeedId);

        /// <summary>실제 프레임마다 명령을 넣고 시뮬레이션한다(Animator는 일반 Update 흐름). 점프는 첫 프레임에만 넣는다.</summary>
        IEnumerator Drive(PlayerCommand cmd, float seconds, Action eachFrame = null)
        {
            float end = Time.time + seconds;
            bool first = true;
            while (Time.time < end)
            {
                var c = cmd;
                c.jumpPressed = cmd.jumpPressed && first;
                first = false;
                pc.SetCommand(c);
                pc.Simulate(Time.deltaTime > 0f ? Mathf.Min(Time.deltaTime, 1f / 30f) : 1f / 60f);
                yield return null;
                eachFrame?.Invoke();
            }
        }

        static PlayerCommand Move(Vector3 dir, bool sprint = false, bool jump = false) => new PlayerCommand { move = dir, sprint = sprint, jumpPressed = jump };

        float ToeMinRel => Mathf.Min(toeL.position.y, toeR.position.y) - player.transform.position.y;

        // ------------------------------------------------------------------ 기본 이동

        [UnityTest]
        public IEnumerator Idle_Walk_Run_FollowActualSpeed_FeetOnGround()
        {
            Assert.That(State(), Is.EqualTo("Locomotion"));
            Assert.That(Speed, Is.LessThan(0.05f));
            float idleToe = ToeMinRel, idleHips = hips.position.y - player.transform.position.y;
            yield return Drive(Move(Vector3.forward), 0.8f);
            float walkSpeed = Speed;
            Assert.That(State(), Is.EqualTo("Locomotion"));
            yield return Drive(Move(Vector3.forward, sprint: true), 0.8f);
            float runSpeed = Speed;
            Assert.That(State(), Is.EqualTo("Locomotion"));
            yield return Drive(Move(Vector3.left, sprint: true), 0.4f); // 방향 전환
            Assert.That(State(), Is.EqualTo("Locomotion"));
            yield return Drive(default, 0.6f);
            Measure($"idle toe {idleToe:F3} m, idle hips {idleHips:F3} m, Speed walk {walkSpeed:F2} / run {runSpeed:F2} / stopped {Speed:F2}");
            Assert.That(walkSpeed, Is.EqualTo(1.6f).Within(0.1f));
            Assert.That(runSpeed, Is.EqualTo(6f).Within(0.1f));
            Assert.That(Speed, Is.LessThan(0.05f));
            Assert.That(State(), Is.EqualTo("Locomotion"));
            Assert.That(idleToe, Is.InRange(-0.03f, 0.08f), "idle feet on the ground, not sunk or floating");
        }

        [UnityTest]
        public IEnumerator WalkIntoWall_StaysIdle()
        {
            Box("Wall", new Vector3(0, 1f, 0.9f), new Vector3(4, 2, 0.4f));
            yield return Drive(Move(Vector3.forward), 1f);
            Measure($"walk into wall: Speed {Speed:F3}, actual {pc.ActualHorizontalSpeed:F3}");
            Assert.That(Speed, Is.LessThan(0.3f));
            Assert.That(State(), Is.EqualTo("Locomotion"));
        }

        // ------------------------------------------------------------------ 점프

        IEnumerator MeasureJump(PlayerCommand cmd, string expectedState, string label)
        {
            float startY = player.transform.position.y;
            float standHips = hips.position.y - startY, standHead = head.position.y - startY;
            float maxRoot = 0f, maxHipsRel = float.MinValue, maxHeadRel = float.MinValue, minToeRel = float.MaxValue;
            var seen = new List<string>();
            int jumpStateFrame = -1, frame = 0;
            bool landed = false;
            yield return Drive(cmd, 1.2f, () =>
            {
                frame++;
                string s = State();
                if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s);
                if (jumpStateFrame < 0 && s == expectedState) jumpStateFrame = frame;
                if (landed) return;
                if (frame > 3 && pc.IsGrounded) { landed = true; return; }
                float rootY = player.transform.position.y;
                maxRoot = Mathf.Max(maxRoot, rootY - startY);
                maxHipsRel = Mathf.Max(maxHipsRel, hips.position.y - rootY);
                maxHeadRel = Mathf.Max(maxHeadRel, head.position.y - rootY);
                minToeRel = Mathf.Min(minToeRel, ToeMinRel);
            });
            Measure($"{label}: root rise {maxRoot:F3} m, hips above root stand {standHips:F3} / air max {maxHipsRel:F3} (extra {maxHipsRel - standHips:F3}), head stand {standHead:F3} / air max {maxHeadRel:F3} (extra {maxHeadRel - standHead:F3}), min toe rel in air {minToeRel:F3}, state frame {jumpStateFrame}, states {string.Join(">", seen)}");
            Assert.That(maxRoot, Is.EqualTo(1f).Within(0.05f), "physics jump height unchanged (1 m)");
            Assert.That(jumpStateFrame, Is.InRange(1, 3), "jump clip starts right after Space");
            Assert.That(maxHeadRel - standHead, Is.LessThan(0.12f), "no visual double rise (clip height is not added to the physics jump)");
            Assert.That(seen, Does.Not.Contain(expectedState == "JumpStart" ? "JumpRun" : "JumpStart"), "clip chosen once at takeoff");
            Assert.That(seen[seen.Count - 1], Is.EqualTo("Locomotion").Or.EqualTo("Land"));
        }

        [UnityTest]
        public IEnumerator StandingJump_UsesJumpClip_NoDoubleRise()
        {
            yield return MeasureJump(Move(Vector3.zero, jump: true), "JumpStart", "standing jump");
        }

        [UnityTest]
        public IEnumerator RunningJump_UsesJumpRunClip_NoDoubleRise_ChosenOnceAtTakeoff()
        {
            yield return Drive(Move(Vector3.forward, sprint: true), 0.6f);
            yield return MeasureJump(Move(Vector3.forward, sprint: true, jump: true), "JumpRun", "running jump");
            // 도약 직후 입력을 놓아 공중 속도가 줄어도 제자리 점프 클립으로 바뀌지 않는다.
            yield return Drive(Move(Vector3.forward, sprint: true), 0.5f);
            yield return Drive(Move(Vector3.forward, sprint: true, jump: true), 0.05f);
            bool sawRun = false, switched = false;
            yield return Drive(default, 0.5f, () => { var st = State(); if (st == "JumpRun") sawRun = true; if (st == "JumpStart") switched = true; });
            Assert.That(sawRun, Is.True);
            Assert.That(switched, Is.False, "releasing input mid-air must not switch to the standing jump clip");
        }

        [UnityTest]
        public IEnumerator JumpWhilePushingIntoWall_UsesStandingJumpClip()
        {
            Box("Wall", new Vector3(0, 1f, 0.9f), new Vector3(4, 2, 0.4f));
            yield return Drive(Move(Vector3.forward, sprint: true), 0.6f);
            Assert.That(Speed, Is.LessThan(0.3f), "blocked by the wall");
            var seen = new List<string>();
            yield return Drive(Move(Vector3.forward, sprint: true, jump: true), 0.3f, () => { var st = State(); if (!seen.Contains(st)) seen.Add(st); });
            Measure("jump into wall states: " + string.Join(",", seen));
            Assert.That(seen, Does.Contain("JumpStart"), "standing still against the wall: standing jump clip");
            Assert.That(seen, Does.Not.Contain("JumpRun"));
        }

        [UnityTest]
        public IEnumerator ScriptedMove_WithBodyDisabled_ShowsStandingPose()
        {
            // 티컵 탑승과 같은 조건: 달리던 중 연출이 CharacterController를 끄고 Transform을 직접 옮긴다.
            yield return Drive(Move(Vector3.forward, sprint: true), 0.6f);
            Assert.That(Speed, Is.GreaterThan(5f));
            var body = player.GetComponent<CharacterController>();
            body.enabled = false;
            float maxSpeed = 0f;
            bool jumpOrFall = false;
            for (int i = 0; i < 60; i++)
            {
                player.transform.position += Vector3.forward * 4f / 60f;
                yield return null;
                if (i >= 1) maxSpeed = Mathf.Max(maxSpeed, Speed);
                var st = State();
                if (st != "Locomotion") jumpOrFall = true;
            }
            body.enabled = true;
            Measure($"scripted move with body off: max Speed {maxSpeed:F3}");
            Assert.That(maxSpeed, Is.LessThan(0.01f), "no running pose while a cutscene moves the body");
            Assert.That(jumpOrFall, Is.False);
        }

        [UnityTest]
        public IEnumerator WalkOffLedge_Falls_NoJumpClip_ThenLands_CoyoteJumpStillAnimates()
        {
            Box("Ledge", new Vector3(0, 1f, -1f), new Vector3(3, 2, 4));
            pc.Teleport(new Vector3(0, 2.02f, -1f), 0f);
            yield return Drive(default, 0.4f);
            var seen = new List<string>();
            yield return Drive(Move(Vector3.forward), 2f, () => { var s = State(); if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s); });
            Measure("walk off 2 m ledge states: " + string.Join(">", seen));
            Assert.That(seen, Does.Contain("Airborne"));
            Assert.That(seen, Does.Not.Contain("JumpStart").And.Not.Contain("JumpRun"), "no jump clip without a jump");
            Assert.That(State(), Is.EqualTo("Locomotion"));

            // 코요테 점프: 가장자리를 벗어난 직후 Space → 실제 점프와 점프 클립
            pc.Teleport(new Vector3(0, 2.02f, -1f), 0f);
            yield return Drive(default, 0.4f);
            bool jumped = false;
            pc.Jumped += OnJump;
            void OnJump() => jumped = true;
            float leftAt = -1f;
            yield return Drive(Move(Vector3.forward), 1.5f, () =>
            {
                if (leftAt < 0f && !pc.IsGrounded) leftAt = Time.time;
                if (leftAt > 0f && !jumped && Time.time - leftAt >= 0.04f)
                    pc.SetCommand(Move(Vector3.forward, jump: true));
                if (jumped && !seen.Contains("coyote")) { if (State() == "JumpRun" || State() == "JumpStart") seen.Add("coyote"); }
            });
            pc.Jumped -= OnJump;
            Assert.That(jumped, Is.True, "coyote jump happened");
            Assert.That(seen, Does.Contain("coyote"), "coyote jump plays a jump clip");
        }

        [UnityTest]
        public IEnumerator Land_ThenImmediateMove_AndImmediateRejump()
        {
            yield return Drive(Move(Vector3.zero, jump: true), 0.1f);
            while (!pc.IsGrounded) { pc.SetCommand(default); pc.Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); yield return null; }
            // 착지 직후 이동: 착지 동작이 이동을 막지 않는다(물리는 애니메이션과 무관하게 즉시 이동)
            float inputAt = Time.time, moveStateAt = -1f;
            yield return Drive(Move(Vector3.forward), 0.4f, () => { if (moveStateAt < 0f && State() == "Locomotion" && Speed > 0.5f) moveStateAt = Time.time; });
            Measure($"move after landing: Locomotion+moving after {moveStateAt - inputAt:F3} s, speed {pc.HorizontalSpeed:F2}");
            Assert.That(moveStateAt, Is.GreaterThan(0f), "Locomotion right after landing when moving");
            Assert.That(moveStateAt - inputAt, Is.LessThan(0.2f));
            Assert.That(pc.HorizontalSpeed, Is.EqualTo(1.6f).Within(0.1f));
            yield return Drive(default, 0.5f);

            // 착지 순간 재점프: 기존 물리 조건(접지)만으로 즉시 점프한다(점프 버퍼 없음)
            yield return Drive(Move(Vector3.zero, jump: true), 0.1f);
            bool rejumped = false;
            int jumps = 0;
            void J() => jumps++;
            pc.Jumped += J;
            while (!pc.IsGrounded) { pc.SetCommand(default); pc.Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); yield return null; }
            yield return Drive(Move(Vector3.zero, jump: true), 0.15f, () => { if (State() == "JumpStart") rejumped = true; });
            pc.Jumped -= J;
            Assert.That(jumps, Is.EqualTo(1), "re-jump on the landing frame");
            Assert.That(rejumped, Is.True, "jump clip restarts");
        }

        [UnityTest]
        public IEnumerator JumpPressedBeforeLanding_IsNotBuffered()
        {
            yield return Drive(Move(Vector3.zero, jump: true), 0.3f);
            int jumps = 0;
            void J() => jumps++;
            pc.Jumped += J;
            // 공중에서(착지 전) Space만 누르고 착지 후에는 누르지 않는다
            yield return Drive(Move(Vector3.zero, jump: true), 0.05f);
            yield return Drive(default, 1.2f);
            pc.Jumped -= J;
            Assert.That(jumps, Is.EqualTo(0), "no jump buffer (DD-008)");
            Assert.That(State(), Is.EqualTo("Locomotion").Or.EqualTo("Land"));
        }

        // ------------------------------------------------------------------ 순간 이동

        [UnityTest]
        public IEnumerator Teleport_MidJump_ResetsToLocomotion_NoStaleJump()
        {
            yield return Drive(Move(Vector3.forward, sprint: true), 0.5f);
            yield return Drive(Move(Vector3.forward, sprint: true, jump: true), 0.2f);
            Assert.That(State(), Is.EqualTo("JumpRun"));
            pc.Teleport(new Vector3(10f, 0.02f, 10f), 90f);
            yield return null;
            var seen = new List<string>();
            yield return Drive(default, 0.6f, () => { var s = State(); if (!seen.Contains(s)) seen.Add(s); });
            Measure("after teleport to ground: " + string.Join(",", seen));
            Assert.That(seen, Does.Not.Contain("JumpRun").And.Not.Contain("JumpStart"));
            Assert.That(State(), Is.EqualTo("Locomotion"));
            Assert.That(Speed, Is.LessThan(0.05f));

            // 공중에 놓이면 물리 상태대로 떨어지는 자세가 된다(Idle 강제 아님)
            pc.Teleport(new Vector3(10f, 4f, 10f), 90f);
            seen.Clear();
            yield return Drive(default, 1.5f, () => { var s = State(); if (!seen.Contains(s)) seen.Add(s); });
            Measure("after teleport into the air: " + string.Join(",", seen));
            Assert.That(seen, Does.Contain("Airborne"));
            Assert.That(seen, Does.Not.Contain("JumpStart").And.Not.Contain("JumpRun"));
        }

        // ------------------------------------------------------------------ 대표 캡처(측정 전용)

        /// <summary>
        /// 옆에서 본 대표 자세 캡처: 서기·걷기·달리기, 제자리/달리기 점프 정점, 착지. 정점 캡처에는 캡슐(물리) 바닥 높이를 막대로 표시해
        /// 발과 물리 바닥의 차이(시각 이중 상승 여부)를 볼 수 있게 한다. ALH_SHOT_DIR(없으면 temporaryCachePath/AliceShots)에 PNG로 저장.
        /// </summary>
        [UnityTest, Explicit("captures"), Category("Measurement")]
        public IEnumerator Capture_RepresentativePoses()
        {
            string dir = Environment.GetEnvironmentVariable("ALH_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = System.IO.Path.Combine(Application.temporaryCachePath, "AliceShots");
            System.IO.Directory.CreateDirectory(dir);
            var lightGo = new GameObject("CaptureLight");
            extras.Add(lightGo);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            lightGo.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
            var camGo = new GameObject("CaptureCamera");
            extras.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.62f, 0.7f);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            extras.Add(marker);
            UnityEngine.Object.Destroy(marker.GetComponent<Collider>());
            marker.transform.localScale = new Vector3(0.02f, 0.02f, 1.2f);
            marker.GetComponent<Renderer>().material.color = Color.red;
            marker.SetActive(false);

            void Shot(string name, bool showFloor)
            {
                Vector3 root = player.transform.position;
                camGo.transform.position = root + new Vector3(4.2f, 1.0f, 0f);
                camGo.transform.LookAt(root + new Vector3(0f, 0.9f, 0f));
                marker.SetActive(showFloor);
                marker.transform.position = root; // 캡슐 바닥(물리 루트) 높이
                var rt = new RenderTexture(900, 900, 24);
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                cam.targetTexture = null;
                string path = System.IO.Path.Combine(dir, name + ".png");
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                Measure($"saved {path}: root y {root.y:F3}, lowest toe rel {ToeMinRel:F3}, head rel {head.position.y - root.y:F3}, state {State()}");
            }

            yield return Drive(default, 0.5f);
            Shot("01_idle", true);
            yield return Drive(Move(Vector3.forward), 1.0f);
            Shot("02_walk_3.5", true);
            yield return Drive(Move(Vector3.forward, sprint: true), 1.0f);
            Shot("03_run_6", true);
            yield return Drive(default, 1.0f);

            // 제자리 점프 정점: 루트 상승이 최대인 프레임에서 찍는다(수직 속도 부호가 바뀌는 순간).
            yield return Drive(Move(Vector3.zero, jump: true), 0.02f);
            while (pc.VerticalVelocity > 0f) { pc.SetCommand(default); pc.Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); yield return null; }
            Shot("04_standing_jump_apex", true);
            yield return Drive(default, 1.2f);

            yield return Drive(Move(Vector3.forward, sprint: true), 0.8f);
            yield return Drive(Move(Vector3.forward, sprint: true, jump: true), 0.02f);
            while (pc.VerticalVelocity > 0f) { pc.SetCommand(Move(Vector3.forward, sprint: true)); pc.Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); yield return null; }
            Shot("05_running_jump_apex", true);
            while (!pc.IsGrounded) { pc.SetCommand(default); pc.Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); yield return null; }
            yield return Drive(default, 0.1f);
            Shot("06_land", true);
        }

        // ------------------------------------------------------------------ 무기·근접 반투명

        [UnityTest]
        public IEnumerator Weapon_AlwaysHidden_BeforeAndAfterOwningTeaspoon()
        {
            var weaponVisual = player.GetComponentInChildren<PlayerWeaponVisual>();
            Assert.That(weaponVisual, Is.Not.Null);
            Assert.That(weaponVisual.Renderers.Count, Is.EqualTo(1));
            var spoon = weaponVisual.Renderers[0];
            Assert.That(spoon.name, Is.EqualTo("Teaspoon"));
            Assert.That(weaponVisual.Visible, Is.False);
            Assert.That(weaponVisual.HasWeaponItem, Is.False);
            Assert.That(spoon.forceRenderingOff, Is.True);

            var inventory = player.AddComponent<PlayerInventory>();
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.id = "test_teaspoon";
            item.kind = ItemKind.Weapon;
            Assert.That(inventory.Add(item), Is.True);
            yield return Drive(Move(Vector3.forward, sprint: true), 0.4f);
            yield return Drive(Move(Vector3.forward, jump: true), 0.9f);
            Assert.That(weaponVisual.HasWeaponItem, Is.True, "weapon ownership is readable for Step 9");
            Assert.That(spoon.forceRenderingOff, Is.True, "still hidden after owning the teaspoon (Step 8 policy)");
            UnityEngine.Object.Destroy(item);
        }

        [UnityTest]
        public IEnumerator CameraClose_FadesAliceMaterials_ThenRestores()
        {
            var camGo = new GameObject("FadeTestCamera") { tag = "MainCamera" };
            extras.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            var pivot = player.transform.Find("CameraPivot");
            camGo.transform.position = pivot.position + new Vector3(0f, 0.1f, -0.3f);
            camGo.transform.LookAt(pivot);
            var body = Array.Find(player.GetComponentsInChildren<SkinnedMeshRenderer>(), r => r.name == "Hair");
            yield return Drive(default, 0.8f);
            string faded = body.sharedMaterial.name;
            float surface = body.sharedMaterial.GetFloat("_Surface");
            camGo.transform.position = pivot.position + new Vector3(0f, 1f, -4f);
            yield return Drive(default, 0.8f);
            Measure($"close camera: hair material '{faded}' surface {surface}; far: '{body.sharedMaterial.name}'");
            Assert.That(faded, Does.EndWith("(Fade)"));
            Assert.That(surface, Is.EqualTo(1f));
            Assert.That(body.sharedMaterial.name, Is.EqualTo("M_Hair"));
            _ = cam;
        }
    }
}
