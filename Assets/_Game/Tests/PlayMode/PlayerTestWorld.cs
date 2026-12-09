using System.Collections.Generic;
using AlicesLastHope.Player;
using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// PlayMode 테스트용 최소 월드. 실제 CharacterController와 PlayerController를 쓰고,
    /// Simulate(dt)를 고정 deltaTime으로 직접 호출한다(렌더링 FPS가 아닌 시뮬레이션 프레임률).
    /// </summary>
    public sealed class PlayerTestWorld
    {
        readonly List<Object> created = new();
        public PlayerController Player { get; private set; }
        public PlayerMovementTuning Tuning { get; private set; }

        public static PlayerTestWorld Create(Vector3 spawn, float yaw = 0f)
        {
            var world = new PlayerTestWorld();
            world.Box("Ground", new Vector3(0, -0.5f, 0), new Vector3(200, 1, 200));
            world.Tuning = ScriptableObject.CreateInstance<PlayerMovementTuning>();
            world.created.Add(world.Tuning);

            var go = new GameObject("TestPlayer") { tag = "Player" };
            world.created.Add(go);
            go.transform.SetPositionAndRotation(spawn, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<CharacterController>();
            world.Player = go.AddComponent<PlayerController>();
            world.Player.ManualSimulation = true;
            world.Player.SetTuning(world.Tuning);
            Physics.SyncTransforms();
            return world;
        }

        public GameObject Box(string name, Vector3 center, Vector3 size, Quaternion? rotation = null)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetPositionAndRotation(center, rotation ?? Quaternion.identity);
            box.transform.localScale = size;
            created.Add(box);
            Physics.SyncTransforms();
            return box;
        }

        public void Track(Object o) => created.Add(o);

        /// <summary>
        /// +Z 방향으로 내려가는 계단. 맨 위 발판은 z = -3 ~ 1, 높이 count × rise. 이후 단마다 rise씩 낮아지고 깊이 depth.
        /// 마지막 단 다음은 바닥(y = 0)이다. 반환값은 계단이 끝나는 z.
        /// </summary>
        public float StairsDown(float rise, int count, float depth, float x = 0f, float width = 3f)
        {
            float top = rise * count;
            Box("StairTop", new Vector3(x, top / 2f, -1f), new Vector3(width, top, 4f));
            for (int i = 1; i < count; i++)
            {
                float h = rise * (count - i);
                float z0 = 1f + (i - 1) * depth;
                Box($"Stair{i}", new Vector3(x, h / 2f, z0 + depth / 2f), new Vector3(width, h, depth));
            }
            return 1f + (count - 1) * depth;
        }

        /// <summary>
        /// +Z 방향으로 올라가는 경사판. 윗면이 z = startZ, y = 0에서 시작한다(두께 0.4m). 윗면 끝의 높이를 반환한다.
        /// </summary>
        public float Ramp(float angle, float length = 8f, float startZ = 1f, float width = 3f)
        {
            var rot = Quaternion.Euler(-angle, 0f, 0f);
            float a = angle * Mathf.Deg2Rad;
            Vector3 topCenter = new Vector3(0f, length * Mathf.Sin(a) / 2f, startZ + length * Mathf.Cos(a) / 2f);
            Box("Ramp", topCenter - rot * Vector3.up * 0.2f, new Vector3(width, 0.4f, length), rot);
            return length * Mathf.Sin(a);
        }

        /// <summary>명령을 유지한 채 seconds 동안 시뮬레이션한다. 점프 입력은 첫 단계에서만 전달된다.</summary>
        public void Run(PlayerCommand command, float seconds, float dt, System.Action<float> afterStep = null)
        {
            int steps = Mathf.RoundToInt(seconds / dt);
            for (int i = 0; i < steps; i++)
            {
                var c = command;
                c.jumpPressed = command.jumpPressed && i == 0;
                Player.SetCommand(c);
                Player.Simulate(dt);
                afterStep?.Invoke((i + 1) * dt);
            }
        }

        /// <summary>착지할 때까지 첫 바닥 접촉을 기다린다.</summary>
        public void Settle(float dt = 1f / 60f)
        {
            for (int i = 0; i < 120 && !Player.IsGrounded; i++)
            {
                Player.SetCommand(default);
                Player.Simulate(dt);
            }
            Player.SetCommand(default);
            for (int i = 0; i < 10; i++) Player.Simulate(dt);
        }

        public static PlayerCommand Move(Vector3 direction, bool sprint = false, bool jump = false)
            => new PlayerCommand { move = direction, sprint = sprint, jumpPressed = jump };

        public void Destroy()
        {
            foreach (var o in created)
                if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }
    }
}
