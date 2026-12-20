using System.Collections;
using System.Collections.Generic;
using AlicesLastHope.Combat;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Inventory;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 9 전투 PlayMode 공통 준비: 실제 Player·PlayerCameraRig 프리팹(PlayerCombat·PlayerHealth·앨리스 Animator)과 가상 키보드·마우스(InputTestFixture).
    /// 플레이어는 실시간 Update로 움직이고(ManualSimulation 꺼짐) 프레임 시간은 Time.captureDeltaTime으로 고정한다(렌더링 FPS 측정 아님).
    /// 씬 전투 정책(로컬 해금)·입력 제한 게이트·티스푼 인벤토리를 붙인다. 커서 잠금 조건은 배치 모드에서 재현되지 않아 기본으로 끄고 전용 테스트에서 켠다.
    /// </summary>
    public abstract class CombatFixture : LockOnFixture
    {
        protected const float Dt = 1f / 60f;
        readonly InputTestFixture input = new();
        protected Keyboard keyboard;
        protected Mouse mouse;
        protected GameplayInputGate gate;
        protected PlayerCombat combat;
        protected PlayerHealth health;
        protected PlayerInventory inventory;
        protected CombatScenePolicy policy;
        protected PlayerWeaponVisual weapon;
        protected PlayerAnimatorBridge bridge;
        protected ItemDefinition teaspoon;
        bool fixtureActive, worldCreated;
        readonly HashSet<Key> held = new();

        [UnityEngine.TestTools.UnitySetUp]
        public IEnumerator SetUp()
        {
            InputFixtureActions.Remember();
            try
            {
                input.Setup();
                fixtureActive = true;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();
            }
            catch
            {
                CleanUp();
                throw;
            }
            worldCreated = true;
            GameSessionState.ResetForTests();
            var routine = SetUpWorld();
            while (true)
            {
                object current;
                try
                {
                    if (!routine.MoveNext()) break;
                    current = routine.Current;
                }
                catch
                {
                    CleanUp();
                    throw;
                }
                yield return current;
            }
            try
            {
                gate = player.AddComponent<GameplayInputGate>();
                reader.Gate = gate;
                reader.InputAllowedOverride = true;
                reader.enabled = true;
                pc.ManualSimulation = false;
                combat = player.GetComponent<PlayerCombat>();
                health = player.GetComponent<PlayerHealth>();
                Assert.That(combat, Is.Not.Null, "Player prefab has PlayerCombat");
                Assert.That(health, Is.Not.Null, "Player prefab has PlayerHealth");
                combat.Gate = gate;
                combat.CameraTransform = unityCamera.transform;
                combat.RequireCursorLockForAttack = false;
                inventory = player.AddComponent<PlayerInventory>();
#if UNITY_EDITOR
                teaspoon = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/_Game/Data/Items/Item_Teaspoon.asset");
#endif
                inventory.Add(teaspoon);
                var policyGo = new GameObject("CombatPolicy");
                extras.Add(policyGo);
                policy = policyGo.AddComponent<CombatScenePolicy>();
                policy.Configure(true, true, true, lockOn);
                weapon = player.GetComponentInChildren<PlayerWeaponVisual>();
                bridge = player.GetComponentInChildren<PlayerAnimatorBridge>();
                held.Clear();
                Time.captureDeltaTime = Dt;
            }
            catch
            {
                CleanUp();
                throw;
            }
            yield return Frames(3);
        }

        [UnityEngine.TestTools.UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                CleanUpWorld();
                yield return null;
            }
            finally
            {
                CleanUpInput();
                GameSessionState.ResetForTests();
            }
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, "Input System global state restored after the test: " + problem);
        }

        void CleanUp()
        {
            try { CleanUpWorld(); }
            finally { CleanUpInput(); }
        }

        void CleanUpWorld()
        {
            Time.captureDeltaTime = 0f;
            if (!worldCreated) return;
            worldCreated = false;
            if (reader != null) { reader.enabled = false; reader.InputAllowedOverride = null; }
            TearDownWorld();
        }

        void CleanUpInput()
        {
            try
            {
                if (fixtureActive)
                {
                    fixtureActive = false;
                    input.TearDown();
                }
            }
            finally
            {
                InputFixtureActions.Restore();
            }
        }

        // ---------------------------------------------------------------- input

        protected void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        protected void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        protected void ReleaseAll() { held.Clear(); QueueKeyboard(); InputSystem.QueueStateEvent(mouse, new MouseState()); }

        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        protected void MouseDown() => InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
        protected void MouseUp() => InputSystem.QueueStateEvent(mouse, new MouseState());

        /// <summary>왼쪽 클릭: 누름이 처리되는 프레임을 지나고 다음 프레임에 뗀다. 끝나면 누름 프레임 다음 프레임이다.</summary>
        protected IEnumerator Click()
        {
            MouseDown();
            yield return null;
            MouseUp();
            yield return null;
        }

        protected IEnumerator Tap(params Key[] keys)
        {
            Press(keys);
            yield return null;
            Release(keys);
            yield return null;
        }

        protected IEnumerator Until(System.Func<bool> condition, float maxSeconds, string what)
        {
            float t = 0f;
            while (!condition())
            {
                t += Time.deltaTime > 0f ? Time.deltaTime : Dt;
                if (t > maxSeconds) Assert.Fail("timed out waiting for " + what + $" (state {combat.State}, t {combat.ActionElapsed:F3}, reject {combat.LastRejectReason})");
                yield return null;
            }
        }

        protected IEnumerator UntilIdle(float maxSeconds = 3f) => Until(() => combat.State == CombatAction.None, maxSeconds, "combat idle");

        // ---------------------------------------------------------------- world

        protected EnemyHealth Dummy(string name, Vector3 feet, float radius = 0.4f, float height = 1.6f, int hp = 40, bool multi = false)
        {
            var root = new GameObject(name);
            root.transform.position = feet;
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            if (multi)
            {
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, height * 0.8f, -0.1f);
                head.transform.localScale = Vector3.one * 0.5f;
                var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arm.transform.SetParent(root.transform, false);
                arm.transform.localPosition = new Vector3(0.45f, height * 0.6f, -0.1f);
                arm.transform.localScale = new Vector3(0.5f, 0.15f, 0.15f);
            }
            var h = root.AddComponent<EnemyHealth>();
            h.Configure(hp);
            extras.Add(root);
            Physics.SyncTransforms();
            return h;
        }

        protected float PlanarDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

        protected string AnimatorState()
        {
            var a = bridge.Animator;
            var info = a.IsInTransition(0) ? a.GetNextAnimatorStateInfo(0) : a.GetCurrentAnimatorStateInfo(0);
            foreach (var s in CombatStates.All) if (info.IsName(s)) return s;
            foreach (var s in new[] { "Locomotion", "JumpStart", "JumpRun", "Airborne", "Land" }) if (info.IsName(s)) return s;
            return "?";
        }
    }
}
