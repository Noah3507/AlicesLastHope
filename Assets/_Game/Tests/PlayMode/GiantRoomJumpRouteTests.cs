#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Dev;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 거인의 방 필수 점프 회귀(Step 16-0). 7-1 등산 측정에서 실제로 통과한 경로(Docs/Levels/Chapter0-2_GiantRoom.md)의 점프를 하나씩
    /// 실제 씬·실제 Player(CharacterController, 프리팹 이동 튜닝)로 재생한다. 이동 속도·가속을 바꾸면 이 테스트가 진행 막힘을 먼저 잡는다.
    /// 점프마다 출발 지점에 세우고 목표를 향한 입력만 준다(도움닫기는 기록된 거리만).
    /// </summary>
    public sealed class GiantRoomJumpRouteTests
    {
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";
        const float Dt = 1f / 60f;

        readonly struct Jump
        {
            public readonly string name;
            public readonly Vector3 from, to;
            public readonly float runUp;
            public Jump(string name, Vector3 from, Vector3 to, float runUp = 0f) { this.name = name; this.from = from; this.to = to; this.runUp = runUp; }
        }

        static readonly Jump[] Desk =
        {
            new("desk 1 FabricPile_68 > 141", new(-2.38f, -13.79f, 16.38f), new(-1.63f, -12.84f, 14.63f)),
            new("desk 2 FabricPile_141 > 123", new(-0.88f, -12.13f, 13.38f), new(-0.13f, -11.22f, 12.88f)),
            new("desk 3 FabricPile_123 > 126", new(-0.38f, -10.71f, 11.63f), new(-0.38f, -9.77f, 10.88f)),
            new("desk 4 FabricPile_126 > 090", new(-0.63f, -9.47f, 10.63f), new(-1.13f, -8.48f, 9.13f)),
            new("desk 5 FabricPile_090 > 121", new(-1.13f, -8.48f, 9.13f), new(-1.38f, -7.56f, 8.38f)),
        };

        static readonly Jump[] Table =
        {
            new("table 1 floor > Book_Blue", new(-29.88f, -14.00f, 25.38f), new(-30.38f, -13.43f, 25.13f)),
            new("table 2 Book_Blue > Heap7_02", new(-30.38f, -13.43f, 25.13f), new(-32.13f, -12.72f, 23.87f)),
            new("table 3 Heap7_02 > Heap5_04", new(-32.13f, -12.72f, 23.87f), new(-33.63f, -11.73f, 23.13f)),
            new("table 4 Heap5_04 > Heap6_05", new(-33.63f, -11.73f, 23.13f), new(-36.38f, -11.09f, 24.13f)),
            new("table 5 Heap6_05 > Sofa", new(-36.88f, -11.09f, 24.38f), new(-39.63f, -10.46f, 25.62f)),
            new("table 6 Sofa > Book_Sofa_Blue", new(-41.63f, -10.38f, 27.37f), new(-42.88f, -9.83f, 26.63f)),
            new("table 7 Book_Sofa_Blue > Cushion", new(-42.88f, -9.83f, 26.63f), new(-43.38f, -9.27f, 27.38f)),
            new("table 8 Cushion > Cushion top", new(-43.38f, -9.27f, 27.38f), new(-43.88f, -8.30f, 28.13f)),
            new("table 9 Cushion > Sofa back", new(-43.88f, -8.07f, 28.88f), new(-44.63f, -7.09f, 30.13f)),
            new("table 10 Sofa back > DiningChair_01", new(-44.63f, -7.09f, 30.13f), new(-46.63f, -6.63f, 30.88f)),
            new("table 11 DiningChair_01 > Kitchen", new(-47.63f, -6.62f, 31.38f), new(-49.13f, -6.42f, 33.37f)),
            new("table 12 Kitchen > DiningChair_02 (bridge seat, 5.51 m)", new(-49.13f, -6.43f, 38.87f), new(-44.87f, -8.80f, 42.37f), 0.75f),
        };

        PlayerController pc;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var empty = SceneManager.CreateScene("GiantRoomJumpEmpty_" + Time.frameCount);
            SceneManager.SetActiveScene(empty);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
            }
            GameSessionState.ResetForTests();
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator RequiredJumps_PassWithTheGameTuning()
        {
            GameSessionState.StartNewGame();
            GameSessionState.MarkOpeningSeen();
            GameSessionState.MarkGiantRoomArrivalSeen();
            var op = SceneManager.LoadSceneAsync(GiantRoomPath, LoadSceneMode.Single);
            while (!op.isDone) yield return null;
            for (int i = 0; i < 10; i++) yield return null;
            pc = Object.FindFirstObjectByType<PlayerController>();
            Object.FindFirstObjectByType<DevGiantRoomTools>().SetDoorPathOpen(true); // 두 문 조사 뒤 열리는 구간
            Physics.SyncTransforms();
            pc.ManualSimulation = true;

            var t = pc.Tuning;
            var log = new List<string> { $"tuning {t.name}: walk {t.walkSpeed} run {t.runSpeed} accel {t.walkAccelTime} walk>run {t.walkToRunTime}" };
            var failed = new List<string>();
            foreach (var route in new[] { Desk, Table })
                foreach (var j in route)
                {
                    bool ok = Try(j, out string result);
                    log.Add((ok ? "OK   " : "FAIL ") + j.name + ": " + result);
                    if (!ok) failed.Add(j.name + ": " + result);
                }
            TestContext.WriteLine(string.Join("\n", log));
            Debug.Log("[GiantRoomJumps]\n" + string.Join("\n", log));
            Assert.That(failed, Is.Empty, "required giant room jumps");
        }

        /// <summary>사람이 하는 것처럼 달리기 입력으로 뛰고, 착지할 때까지 목표를 향해 조향한다. 목표 높이 ±0.3m, 수평 0.6m 안에 서야 통과다.</summary>
        bool Try(Jump j, out string result)
        {
            Vector3 dir = j.to - j.from;
            dir.y = 0f;
            dir.Normalize();
            Vector3 start = j.from - dir * j.runUp;
            pc.Teleport(start + Vector3.up * 0.05f, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
            for (int i = 0; i < 20; i++) Step(Vector3.zero, false);
            float time = 0f;
            while (Vector3.Dot(pc.transform.position - start, dir) < j.runUp && time < 2f) { Step(dir, false); time += Dt; }
            float takeoff = pc.HorizontalSpeed;
            Step(dir, true);
            float air = Dt;
            bool left = !pc.IsGrounded;
            while ((!pc.IsGrounded || !left) && air < 4f)
            {
                Vector3 to = j.to - pc.transform.position;
                to.y = 0f;
                Step(to.magnitude > 0.15f ? to.normalized : Vector3.zero, false);
                air += Dt;
                left |= !pc.IsGrounded;
            }
            Vector3 landed = pc.transform.position;
            for (int i = 0; i < 40; i++)
            {
                Vector3 to = j.to - pc.transform.position;
                to.y = 0f;
                if (to.magnitude < 0.15f) break;
                Step(to.normalized, false, false);
            }
            for (int i = 0; i < 40; i++) Step(Vector3.zero, false); // 입력을 놓고 완전히 멈춘 뒤에도 그 자리에 서 있어야 한다
            Vector3 p = pc.transform.position;
            float horizontal = new Vector2(p.x - j.to.x, p.z - j.to.z).magnitude;
            result = $"takeoff {takeoff:F2} m/s, air {air:F2}s, landed {landed.ToString("F2")}, end dy {p.y - j.to.y:+0.00;-0.00} horiz {horizontal:F2} grounded {pc.IsGrounded}";
            return pc.IsGrounded && Mathf.Abs(p.y - j.to.y) < 0.3f && horizontal < 0.6f;
        }

        void Step(Vector3 move, bool jump, bool sprint = true)
        {
            pc.SetCommand(new PlayerCommand { move = move, sprint = sprint && move != Vector3.zero, jumpPressed = jump });
            pc.Simulate(Dt);
        }
    }
}
#endif
