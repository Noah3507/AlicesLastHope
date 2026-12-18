using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// 5단계 공통 상호작용을 최소 월드(실제 CharacterController 플레이어, 실제 카메라, 실제 Input Actions의 Player/Interact, InputTestFixture 가상 키보드·게임패드)로 검증한다.
    /// Cinemachine Brain이 없으므로 선택·표시는 LateUpdate 대체 경로로 갱신된다. 카메라 갱신이 Update보다 먼저 오는 경우는 FrameHook에서 Refresh를 직접 불러 재현한다.
    /// 씬 연결·챕터 상태·개발 도구는 Chapter0InteractionSceneTests가 실제 초원 씬으로 본다.
    /// </summary>
    public sealed class InteractionPlayModeTests
    {
        static readonly Vector3 CameraPos = new(0f, 2.2f, -3.5f);

        readonly InputTestFixture input = new();
        Keyboard keyboard;
        Gamepad gamepad;
        bool fixtureActive;
        readonly HashSet<Key> held = new();
        PlayerTestWorld world;
        readonly List<Object> created = new();

        GameObject player;
        GameplayInputGate gate;
        Camera cam;
        InteractPromptView view;
        InteractionTestContext context;
        PlayerInteractor interactor;

        [UnitySetUp]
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
                gamepad = InputSystem.AddDevice<Gamepad>();
                InputSystem.AddDevice<Mouse>();
                InputFixtureActions.Ensure();

                held.Clear();
                Assert.That(Interactable.Active.Count, Is.Zero, "no leftover targets from other tests");
                world = PlayerTestWorld.Create(Vector3.zero);
                player = world.Player.gameObject;
                gate = player.AddComponent<GameplayInputGate>();

                var camGo = new GameObject("InteractionTestCamera");
                created.Add(camGo);
                cam = camGo.AddComponent<Camera>();
                cam.transform.position = CameraPos;
                Aim(new Vector3(0f, 0.4f, 2f));

                var canvasGo = new GameObject("InteractionTestCanvas");
                created.Add(canvasGo);
                canvasGo.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var viewGo = new GameObject("Prompt", typeof(RectTransform));
                viewGo.transform.SetParent(canvasGo.transform, false);
                viewGo.AddComponent<CanvasGroup>();
                view = viewGo.AddComponent<InteractPromptView>();

                var ctxGo = new GameObject("InteractionTestContext");
                created.Add(ctxGo);
                context = ctxGo.AddComponent<InteractionTestContext>();

                interactor = player.AddComponent<PlayerInteractor>();
                interactor.Configure(gate, cam, view, context, true);
                Time.captureDeltaTime = 1f / 60f;
            }
            catch
            {
                CleanUp();
                throw;
            }
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            CleanUp();
            yield return null;
            Assert.That(Interactable.Active.Count, Is.Zero, "targets unregister when destroyed");
            Assert.That(InputFixtureActions.IsRestored(out string problem), Is.True, problem);
        }

        void CleanUp()
        {
            Time.captureDeltaTime = 0f;
            try
            {
                foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
                created.Clear();
                world?.Destroy();
                world = null;
            }
            finally
            {
                try
                {
                    if (fixtureActive) { fixtureActive = false; input.TearDown(); }
                }
                finally
                {
                    InputFixtureActions.Restore();
                }
            }
        }

        // ------------------------------------------------------------------ 도움

        void Aim(Vector3 point) => cam.transform.rotation = Quaternion.LookRotation(point - cam.transform.position, Vector3.up);

        /// <summary>지면 groundPos에 0.5m 상자 대상. 시선 기준점은 상자 안(자기 콜라이더 제외 확인), 접근 기준점은 지면.</summary>
        Interactable Target(string name, Vector3 groundPos, string prompt, bool singleUse = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            created.Add(box);
            box.transform.position = groundPos + Vector3.up * 0.25f;
            box.transform.localScale = Vector3.one * 0.5f;
            var center = new GameObject(name + "_Center").transform;
            center.SetParent(box.transform, true);
            center.position = groundPos;
            var look = new GameObject(name + "_Look").transform;
            look.SetParent(box.transform, true);
            look.position = groundPos + Vector3.up * 0.4f;
            var t = box.AddComponent<Interactable>();
            t.Configure(center, look);
            t.PromptText = prompt;
            t.SingleUse = singleUse;
            Physics.SyncTransforms();
            return t;
        }

        GameObject Wall(Vector3 center, Vector3 size, int layer = 0)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "Wall";
            w.layer = layer;
            created.Add(w);
            w.transform.position = center;
            w.transform.localScale = size;
            Physics.SyncTransforms();
            return w;
        }

        void Teleport(Vector3 p)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.position = p;
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        string Diag() =>
            $"shown={(view != null ? view.IsShown : false)} prompt='{(view != null ? view.ShownPrompt : "")}' tutorial='{(view != null ? view.ShownTutorial : "")}' " +
            $"displayed={Name(interactor.DisplayedTarget)} executable={Name(interactor.ExecutableTarget)} last='{interactor.LastResult}' " +
            $"guard={interactor.PressSuppressed} gate=[{gate.DescribeOwners()}] frame={Time.frameCount}";

        static string Name(Interactable t) => t != null ? t.name : "-";

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        void Press(params Key[] keys) { foreach (var k in keys) held.Add(k); QueueKeyboard(); }
        void Release(params Key[] keys) { foreach (var k in keys) held.Remove(k); QueueKeyboard(); }
        void QueueKeyboard()
        {
            var keys = new Key[held.Count];
            held.CopyTo(keys);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        IEnumerator TapNorth()
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.North));
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
        }

        void AssertShown(Interactable t, string because)
        {
            Assert.That(interactor.DisplayedTarget, Is.SameAs(t), because + ": " + Diag());
            Assert.That(view.IsShown, Is.True, because + ": " + Diag());
            Assert.That(view.ShownPrompt, Is.EqualTo(t.PromptText), because + ": " + Diag());
        }

        void AssertHidden(string because)
        {
            Assert.That(interactor.DisplayedTarget, Is.Null, because + ": " + Diag());
            Assert.That(view.IsShown, Is.False, because + ": " + Diag());
            Assert.That(view.Alpha, Is.Zero, because);
        }

        // ------------------------------------------------------------------ 1. 표시·숨김·문구

        [UnityTest]
        public IEnumerator Prompt_ShowsInRangeAndAimed_HidesWhenAwayOrLookingAway_TextPerTarget()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "물체 조사하기");
            yield return Frames(2);
            AssertShown(a, "in range and aimed");
            Assert.That(view.Alpha, Is.EqualTo(1f));
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "first-use tutorial with the prompt");

            Teleport(new Vector3(0f, 0f, -0.6f)); // 수평 2.6m > 2.5m
            yield return Frames(2);
            AssertHidden("out of the 2.5 m cylinder");
            Teleport(Vector3.zero);
            yield return Frames(2);
            AssertShown(a, "back in range");

            Aim(new Vector3(4f, 0.4f, 2f)); // 크게 옆을 봄
            yield return Frames(2);
            AssertHidden("looking away (> 20 deg)");
            Aim(new Vector3(0f, 0.4f, 2f));
            yield return Frames(2);
            AssertShown(a, "looking back");

            a.PromptText = "문 조사하기";
            yield return Frames(1);
            Assert.That(view.ShownPrompt, Is.EqualTo("문 조사하기"), "text follows the target");
            Aim(new Vector3(0f, 0.4f, -10f)); // 카메라 뒤
            yield return Frames(2);
            AssertHidden("behind the camera");
        }

        // ------------------------------------------------------------------ 2. 경쟁 대상 전환·유지

        [UnityTest]
        public IEnumerator Switching_SmallerAngleWins_CurrentKeptWithinMargin_InvalidReleasedImmediately()
        {
            var a = Target("A", new Vector3(-0.5f, 0f, 2f), "왼쪽 상자 조사하기");
            var b = Target("B", new Vector3(0.5f, 0f, 2f), "오른쪽 상자 조사하기");
            Aim(a.LookPoint);
            yield return Frames(2);
            AssertShown(a, "aimed at A");

            Aim(new Vector3(0.05f, 0.4f, 2f)); // B가 약간 더 가운데지만 여유각 4도 이내
            yield return Frames(2);
            var camT = cam.transform;
            float angA = InteractionMath.AimAngle(camT.position, camT.forward, a.LookPoint);
            float angB = InteractionMath.AimAngle(camT.position, camT.forward, b.LookPoint);
            Assert.That(angB, Is.LessThan(angA), "B is geometrically better");
            Assert.That(angA, Is.LessThanOrEqualTo(angB + 4f));
            AssertShown(a, "current kept within the switch margin (no flicker)");

            Aim(b.LookPoint);
            yield return Frames(2);
            AssertShown(b, "B clearly better: switch");

            b.gameObject.SetActive(false);
            yield return Frames(1);
            AssertShown(a, "invalid current is released at once, next best shown");
        }

        // ------------------------------------------------------------------ 3. 플레이어 뒤쪽·높이·점프

        [UnityTest]
        public IEnumerator BehindPlayer_Excluded_EvenWhenCentered_PitchAndHeightDoNotExcludeValidTargets()
        {
            var behind = Target("Behind", new Vector3(0.6f, 0f, -1.2f), "뒤 상자 조사하기");
            Aim(behind.LookPoint); // 카메라와 플레이어 사이: 화면 가운데지만 플레이어 뒤쪽
            yield return Frames(2);
            AssertHidden("between camera and player");

            behind.gameObject.SetActive(false);
            var low = Target("Low", new Vector3(0f, 0f, 1.8f), "낮은 상자 조사하기");
            Teleport(new Vector3(0f, 0.9f, 0f)); // 플레이어가 대상보다 0.9m 높은 곳(1.5m 이내)
            cam.transform.position = new Vector3(0f, 5.4f, -2.5f);
            Aim(low.LookPoint); // 가파르게 내려다봄
            yield return Frames(2);
            AssertShown(low, "steep downward pitch and a lower target stay valid");

            low.gameObject.SetActive(false);
            Teleport(Vector3.zero);
            var high = Target("High", new Vector3(0f, 0.9f, 2f), "높은 상자 조사하기"); // 대상이 0.9m 높음(1.0m 이내)
            cam.transform.position = new Vector3(0f, 0.9f, -3.5f);
            Aim(high.LookPoint); // 올려다봄
            yield return Frames(2);
            AssertShown(high, "upward pitch and a higher target (within 1.0 m) stay valid");

            Teleport(new Vector3(0f, 0.9f + 1.2f, 0f)); // 점프 중처럼 대상보다 1.2m 위
            cam.transform.position = new Vector3(0f, 4.3f, -3.5f);
            Aim(high.LookPoint);
            yield return Frames(2);
            AssertShown(high, "interaction allowed while airborne (feet 1.2 m above the center)");
            Teleport(new Vector3(0f, 0.9f + 1.6f, 0f));
            yield return Frames(2);
            AssertHidden("feet more than 1.5 m above the center");
        }

        // ------------------------------------------------------------------ 4. 가림(벽·지형), 자기 콜라이더 제외, 투명벽 한계

        [UnityTest]
        public IEnumerator LineOfSight_WallAndTerrainBlock_SelfAndTargetCollidersIgnored_IgnoreRaycastWallDoesNot()
        {
            var a = Target("A", new Vector3(0f, 0f, 2.2f), "물체 조사하기");
            // 플레이어 자신의 자식 콜라이더가 눈 앞을 지나도 가리지 않는다
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            child.name = "PlayerChildCollider";
            child.transform.SetParent(player.transform, false);
            child.transform.localPosition = new Vector3(0f, 1.1f, 0.4f);
            child.transform.localScale = Vector3.one * 0.3f;
            Physics.SyncTransforms();
            yield return Frames(2);
            AssertShown(a, "player's own child collider and the target's own collider are not obstacles");

            var wall = Wall(new Vector3(0f, 0.75f, 1.2f), new Vector3(2f, 1.5f, 0.2f));
            yield return Frames(2);
            AssertHidden("opaque Default-layer wall between eye and target");

            wall.layer = 2; // Ignore Raycast(초원 투명벽 레이어): 기본 레이어 질의에 걸리지 않는다(알려진 한계, DD-063)
            yield return Frames(2);
            AssertShown(a, "Ignore Raycast wall does not block (documented limitation)");
            Object.DestroyImmediate(wall);

            var hump = Wall(new Vector3(0f, 0f, 1.1f), new Vector3(3f, 1.8f, 0.6f)); // 지형 둔덕(윗면 0.9m)
            yield return Frames(2);
            AssertHidden("terrain hump between eye and target");
            Object.DestroyImmediate(hump);
            Physics.SyncTransforms();
            yield return Frames(2);
            AssertShown(a, "clear again");
        }

        // ------------------------------------------------------------------ 5. 입력: F 한 번, 누르고 있기, E, 게임패드

        [UnityTest]
        public IEnumerator Input_FOnce_HoldDoesNotRepeat_EIgnored_GamepadNorthWorks()
        {
            var door = Target("Door", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            AssertShown(door, "door shown");

            yield return Tap(Key.F);
            Assert.That(door.SuccessCount, Is.EqualTo(1), "F once: " + Diag());
            yield return Frames(1);
            AssertShown(door, "reusable target shown again");

            Press(Key.F);
            yield return Frames(40);
            Assert.That(door.SuccessCount, Is.EqualTo(2), "holding F executes once: " + Diag());
            Release(Key.F);
            yield return Frames(2);

            yield return Tap(Key.E);
            Assert.That(door.SuccessCount, Is.EqualTo(2), "E is no longer the interact key");

            yield return TapNorth();
            Assert.That(door.SuccessCount, Is.EqualTo(3), "gamepad north (Y/Triangle) kept: " + Diag());
            Assert.That(interactor.SuccessCount, Is.EqualTo(3));
            Assert.That(context.notifyCount, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator Input_FHeldWithNoTarget_ThenApproach_DoesNotFire_UntilRepressed()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "물체 조사하기");
            Aim(new Vector3(6f, 0.4f, 2f));
            yield return Frames(2);
            AssertHidden("looking away");
            Press(Key.F);
            yield return Frames(3);
            Assert.That(interactor.LastResult, Does.Contain("no displayed target"));
            Aim(a.LookPoint);
            yield return Frames(20);
            AssertShown(a, "target appears while F is held");
            Assert.That(a.SuccessCount, Is.Zero, "held F does not fire on approach");
            Release(Key.F);
            yield return Frames(1);
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.EqualTo(1), "re-press executes: " + Diag());
        }

        // ------------------------------------------------------------------ 6. 표시 = 실행 계약

        [UnityTest]
        public IEnumerator Contract_BetterCandidateInSameInputFrame_StillExecutesShownTarget()
        {
            var a = Target("A", new Vector3(-0.5f, 0f, 2f), "왼쪽 상자 조사하기");
            var b = Target("B", new Vector3(0.5f, 0f, 30f), "오른쪽 상자 조사하기"); // 처음엔 범위 밖
            Aim(a.LookPoint);
            yield return Frames(2);
            AssertShown(a, "A shown");

            Press(Key.F);
            int refreshFrame = -1;
            created.Add(FrameHook.Create(-300, () =>
            {
                // F가 처리되는 프레임, 입력 처리(Update -90)보다 먼저: 더 좋은 후보가 나타나고 카메라 갱신 이벤트가 먼저 온 상황(SmartUpdate)
                b.transform.position = new Vector3(0.5f, 0.25f, 2f);
                Physics.SyncTransforms();
                Aim(b.LookPoint);
                interactor.Refresh(cam);
                refreshFrame = Time.frameCount;
            }).gameObject);
            yield return null;
            Release(Key.F);
            Assert.That(refreshFrame, Is.EqualTo(Time.frameCount), "hook ran in the input frame");
            Assert.That(a.SuccessCount, Is.EqualTo(1), "the target that was on screen executes: " + Diag());
            Assert.That(b.SuccessCount, Is.Zero, "the new candidate (not yet rendered) does not");
            yield return Frames(2);
            AssertShown(b, "B shown from the next frame");
        }

        [UnityTest]
        public IEnumerator Contract_ShownTargetInvalidAtInput_ExecutesNothing_NotReplaced()
        {
            var a = Target("A", new Vector3(-0.4f, 0f, 2f), "왼쪽 상자 조사하기");
            var b = Target("B", new Vector3(0.4f, 0f, 2f), "오른쪽 상자 조사하기");
            Aim(a.LookPoint);
            yield return Frames(2);
            AssertShown(a, "A shown, B also valid");
            Press(Key.F);
            created.Add(FrameHook.Create(-300, () =>
            {
                a.transform.position = new Vector3(-0.4f, 0.25f, 40f); // 같은 프레임에 범위 밖으로
                Physics.SyncTransforms();
            }).gameObject);
            yield return null;
            Release(Key.F);
            Assert.That(a.SuccessCount, Is.Zero);
            Assert.That(b.SuccessCount, Is.Zero, "an invalid shown target is not replaced by another candidate");
            Assert.That(interactor.LastResult, Does.Contain("no longer valid"));
            yield return Frames(2);
            AssertShown(b, "B shown afterwards");
            yield return Tap(Key.F);
            Assert.That(b.SuccessCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Contract_DestroyedOrDisabledTarget_HidesAndExecutesNothing()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "물체 조사하기");
            yield return Frames(2);
            AssertShown(a, "A shown");
            Press(Key.F);
            created.Add(FrameHook.Create(-300, () => Object.DestroyImmediate(a.gameObject)).gameObject);
            yield return null;
            Release(Key.F);
            Assert.That(interactor.SuccessCount, Is.Zero, Diag());
            yield return Frames(1);
            AssertHidden("destroyed target");

            var c = Target("C", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            AssertShown(c, "C shown");
            c.enabled = false;
            yield return Frames(1);
            AssertHidden("disabled target");
            yield return Tap(Key.F);
            Assert.That(c.SuccessCount, Is.Zero);
            c.enabled = true;
            c.SetInteractable(false);
            yield return Frames(2);
            AssertHidden("non-interactable target");
        }

        // ------------------------------------------------------------------ 7. 입력 제한

        [UnityTest]
        public IEnumerator Block_HidesImmediately_IgnoresF_HeldThroughReleaseAndReleaseFrameIgnored_RepressWorks_Nested()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            AssertShown(a, "shown");
            var ownerA = new object();
            var ownerB = new object();
            gate.Block(ownerA);
            AssertHidden("hidden in the same call as the block starts");
            Assert.That(interactor.ExecutableTarget, Is.Null, "no executable snapshot during the block");
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.Zero, "F ignored while blocked (not queued)");

            gate.Block(ownerB);
            gate.Unblock(ownerA);
            yield return Frames(2);
            AssertHidden("still blocked by the second owner");

            Press(Key.F);
            yield return Frames(2);
            gate.Unblock(ownerB); // F를 누른 채 해제
            yield return Frames(5);
            AssertShown(a, "shown after release");
            Assert.That(a.SuccessCount, Is.Zero, "F held through the release does not fire");
            Release(Key.F);
            yield return Frames(2);

            // 해제 프레임에 눌린 F는 쓰지 않는다
            gate.Block(ownerA);
            yield return Frames(2);
            Press(Key.F);
            created.Add(FrameHook.Create(-300, () => gate.Unblock(ownerA)).gameObject);
            yield return null;
            Release(Key.F);
            Assert.That(gate.LastReleaseFrame, Is.EqualTo(Time.frameCount));
            Assert.That(a.SuccessCount, Is.Zero, "release-frame press ignored");
            yield return Frames(3);
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.EqualTo(1), "re-press after release works: " + Diag());
        }

        [UnityTest]
        public IEnumerator Block_OwnerDestroyed_PrunedRelease_RequiresRepress()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            var owner = new GameObject("TempOwner");
            created.Add(owner);
            gate.Block(owner);
            AssertHidden("blocked");
            Press(Key.F);
            yield return Frames(2);
            Object.Destroy(owner); // 파괴된 소유자 정리 중 Released가 재진입으로 날 수 있다
            yield return Frames(4);
            Assert.That(gate.IsBlocked, Is.False);
            AssertShown(a, "shown after the destroyed owner is pruned");
            Assert.That(a.SuccessCount, Is.Zero, "held F needs a re-press");
            Release(Key.F);
            yield return Frames(1);
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ 8. 일회성·재사용·거절·튜토리얼

        [UnityTest]
        public IEnumerator SingleUse_Disappears_Reusable_Repeats_Reject_KeepsStateAndTutorial()
        {
            var once = Target("Once", new Vector3(-0.4f, 0f, 2f), "물체 조사하기", singleUse: true);
            Aim(once.LookPoint);
            yield return Frames(2);
            AssertShown(once, "single-use shown");
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial));

            once.RequestHandler = _ => false; // 거절
            yield return Tap(Key.F);
            Assert.That(once.IsUsed, Is.False, "rejection keeps single-use state");
            Assert.That(once.RejectCount, Is.EqualTo(1));
            Assert.That(context.notifyCount, Is.Zero, "rejection does not complete the tutorial");
            Assert.That(interactor.LastResult, Does.Contain("rejected"));
            yield return Frames(1);
            AssertShown(once, "still shown after rejection");
            Assert.That(view.ShownTutorial, Is.EqualTo(InteractionTexts.FirstUseTutorial), "tutorial stays after a rejection");

            once.RequestHandler = null;
            yield return Tap(Key.F);
            Assert.That(once.IsUsed, Is.True);
            Assert.That(context.notifyCount, Is.EqualTo(1));
            yield return Frames(1);
            AssertHidden("used single-use target is gone");
            yield return Tap(Key.F);
            Assert.That(once.SuccessCount, Is.EqualTo(1), "never executes again");

            var door = Target("Door", new Vector3(0.4f, 0f, 2f), "문 조사하기");
            Aim(door.LookPoint);
            yield return Frames(2);
            AssertShown(door, "reusable shown");
            Assert.That(view.ShownTutorial, Is.Empty, "tutorial never shown again after the first success");
            for (int i = 0; i < 3; i++) yield return Tap(Key.F);
            Assert.That(door.SuccessCount, Is.EqualTo(3));
            yield return Frames(1);
            AssertShown(door, "reusable stays");
        }

        // ------------------------------------------------------------------ 9. 성공 콜백 중 변화

        [UnityTest]
        public IEnumerator Callback_BlockDestroyDisableAndViewDestroy_DoNotBreak()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "물체 조사하기");
            yield return Frames(2);
            var owner = new object();
            a.Interacted += t => { gate.Block(owner); Object.Destroy(t.gameObject); };
            yield return Tap(Key.F);
            Assert.That(a == null || a.SuccessCount == 1, Is.True);
            Assert.That(interactor.SuccessCount, Is.EqualTo(1), Diag());
            Assert.That(context.notifyCount, Is.EqualTo(1), "accepted success still notifies");
            Assert.That(gate.IsBlocked, Is.True, "interactor never unblocks or blocks the gate itself");
            AssertHidden("hidden after the callback blocked");
            gate.Unblock(owner);
            yield return Frames(3);
            AssertHidden("destroyed target gone");

            var b = Target("B", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            Action<Interactable> disable = _ => interactor.enabled = false;
            b.Interacted += disable;
            yield return Tap(Key.F);
            Assert.That(b.SuccessCount, Is.EqualTo(1));
            Assert.That(view.IsShown, Is.False, "interactor disabled during the callback hides the prompt");
            yield return Tap(Key.F);
            Assert.That(b.SuccessCount, Is.EqualTo(1), "disabled interactor does nothing");
            interactor.enabled = true;
            yield return Frames(3);
            AssertShown(b, "re-enabled");

            b.Interacted -= disable;
            b.Interacted += _ => Object.DestroyImmediate(view.gameObject);
            yield return Tap(Key.F);
            Assert.That(b.SuccessCount, Is.EqualTo(2), "view destroyed in the callback: success kept, no exception");
            yield return Frames(2);
            Assert.That(interactor.DisplayedTarget, Is.Null, "no view: unavailable (nothing can be shown)");
            yield return Tap(Key.F);
            Assert.That(b.SuccessCount, Is.EqualTo(2), "nothing executes without a visible prompt");
        }

        [UnityTest]
        public IEnumerator Callback_SubscriberException_Isolated_NotifyStillRuns()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            int after = 0;
            interactor.InteractionSucceeded += _ => throw new InvalidOperationException("interactor subscriber failure");
            interactor.InteractionSucceeded += _ => after++;
            a.Interacted += _ => throw new InvalidOperationException("target subscriber failure");
            LogAssert.Expect(LogType.Exception, new Regex("target subscriber failure"));
            LogAssert.Expect(LogType.Exception, new Regex("interactor subscriber failure"));
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.EqualTo(1));
            Assert.That(after, Is.EqualTo(1));
            Assert.That(context.notifyCount, Is.EqualTo(1));
            Assert.That(interactor.IsExecuting, Is.False);
        }

        // ------------------------------------------------------------------ 10. 공급자·켜고 끄기·게이트 교체

        [UnityTest]
        public IEnumerator Context_DisallowOrMissing_FailsClosed_EnableDisable_GateSwapResubscribes()
        {
            var a = Target("A", new Vector3(0f, 0f, 2f), "문 조사하기");
            yield return Frames(2);
            AssertShown(a, "shown");
            context.allow = false;
            yield return Frames(1);
            AssertHidden("context disallows (cutscene, fall recovery, restart ...)");
            yield return Tap(Key.F);
            Assert.That(a.SuccessCount, Is.Zero);
            context.allow = true;
            yield return Frames(2);
            AssertShown(a, "allowed again");

            context.enabled = false;
            yield return Frames(1);
            AssertHidden("disabled context with requireContext fails closed");
            context.enabled = true;
            Object.DestroyImmediate(context.gameObject);
            yield return Frames(1);
            AssertHidden("destroyed context fails closed");

            interactor.Configure(gate, cam, view, null, false);
            yield return Frames(2);
            AssertShown(a, "no context required");
            Assert.That(view.ShownTutorial, Is.Empty, "no context: no tutorial");

            interactor.enabled = false;
            Assert.That(view.IsShown, Is.False, "disable hides at once");
            gate.Block(this);
            gate.Unblock(this);
            interactor.enabled = true;
            yield return Frames(2);
            AssertShown(a, "enable shows again");

            var gate2 = new GameObject("Gate2").AddComponent<GameplayInputGate>();
            created.Add(gate2.gameObject);
            interactor.Configure(gate2, cam, view, null, false);
            yield return Frames(2);
            gate.Block(this);
            yield return Frames(1);
            AssertShown(a, "old gate no longer affects the interactor");
            gate.Unblock(this);
            gate2.Block(this);
            AssertHidden("new gate block hides at once");
            gate2.Unblock(this);
            yield return Frames(2);
            AssertShown(a, "after new gate release");
        }

        // ------------------------------------------------------------------ 11. 방향·가림 무관 대상(토끼굴 정책 검증용)

        [UnityTest]
        public IEnumerator DirectionAgnosticTarget_ShownRegardlessOfAimAndWalls_StillNeedsCylinder()
        {
            var special = Target("Special", new Vector3(0f, 0f, 1.5f), "방향 무관 대상 조사하기");
            special.RequireCameraAim = false;
            special.RequireLineOfSight = false;
            special.ApproachRadius = 3f;
            special.HeightBelow = 1.5f;
            special.HeightAbove = 1.5f;
            Wall(new Vector3(0f, 0.75f, 0.8f), new Vector3(2f, 1.5f, 0.2f));
            Aim(new Vector3(0f, 1f, -20f)); // 반대쪽(카메라 뒤 방향)을 봄
            yield return Frames(2);
            AssertShown(special, "no aim / no line of sight required");
            yield return Tap(Key.F);
            Assert.That(special.SuccessCount, Is.EqualTo(1));

            var normal = Target("Normal", new Vector3(0.8f, 0f, -1.2f), "물체 조사하기");
            Aim(normal.LookPoint);
            yield return Frames(2);
            Assert.That(interactor.DisplayedTarget, Is.SameAs(special), "normal target behind the player is excluded, special still valid: " + Diag());

            Teleport(new Vector3(0f, 0f, 1.5f + 3.2f));
            yield return Frames(2);
            AssertHidden("outside the 3 m cylinder");
        }
    }
}
