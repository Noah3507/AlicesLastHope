#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AlicesLastHope.GameFlow;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>
    /// Step 13-1 초원 흰토끼(DD-124)를 실제 초원 씬으로 검증한다. 경로 데이터(26홉)는 아트 패키지 그대로이며,
    /// 여기서는 시작 시점(오프닝 뒤 한 번), 늦은 활성화, 완료 뒤 숨김, 진행 상태 불변, 재시작 복구, 렌더·충돌 설정을 본다.
    /// 추격 14.8초는 Time.timeScale로 줄인다(경로는 Time.deltaTime 기준). 토끼굴 F·거인의 방 전환은 기존 Chapter0RabbitHoleSceneTests가 맡는다.
    /// </summary>
    public sealed class WhiteRabbitSceneTests
    {
        const string ScenePath = "Assets/_Game/Scenes/Levels/Chapter0-1_Meadow.unity";

        Chapter0Director director;
        Chapter0RabbitChaseStarter starter;
        RabbitChasePath chase;
        PlayerController player;
        Action<Scene> onLoaded;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            GameSessionState.StartNewGame();
            SceneManager.sceneLoaded += OnSceneLoaded;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            onLoaded = null;
            try
            {
                var empty = SceneManager.CreateScene("WhiteRabbitTestEmpty_" + Time.frameCount);
                SceneManager.SetActiveScene(empty);
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s);
                }
                yield return null;
            }
            finally
            {
                GameSessionState.ResetForTests();
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            director = InScene<Chapter0Director>(scene);
            starter = InScene<Chapter0RabbitChaseStarter>(scene);
            chase = InScene<RabbitChasePath>(scene);
            player = InScene<PlayerController>(scene);
            var reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
            if (reader != null) reader.InputAllowedOverride = true;
            onLoaded?.Invoke(scene);
        }

        static T InScene<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var c = root.GetComponentInChildren<T>(true);
                if (c != null) return c;
            }
            return null;
        }

        IEnumerator Load(bool openingSeen)
        {
            if (openingSeen) GameSessionState.MarkOpeningSeen();
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            float start = Time.realtimeSinceStartup;
            while (!op.isDone)
            {
                if (Time.realtimeSinceStartup - start > 30f) Assert.Fail("meadow did not load within 30 s");
                yield return null;
            }
            Assert.That(director, Is.Not.Null);
            Assert.That(starter, Is.Not.Null, "Chapter0RabbitChaseStarter in the meadow");
            Assert.That(chase, Is.Not.Null, "RabbitChasePath in the meadow");
        }

        string Diag() => $"started={director?.HasGameplayStarted} starter={starter?.Started}/{starter?.BeginCalls} waiting={chase?.IsWaiting} done={chase?.IsDone} " +
                         $"rabbit={(chase != null && chase.rabbit != null ? chase.rabbit.position.ToString("F2") + " active " + chase.rabbit.gameObject.activeSelf : "-")} frame={Time.frameCount}";

        IEnumerator WaitUntil(Func<bool> done, float realCap, string what)
        {
            float start = Time.realtimeSinceStartup;
            while (!done())
            {
                if (Time.realtimeSinceStartup - start > realCap) Assert.Fail($"{what} not reached within {realCap} s: {Diag()}");
                yield return null;
            }
        }

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Meadow_Rabbit_Setup_Single_NoColliders_ShadersSupported_AutoStartOffOnInstance()
        {
            yield return Load(openingSeen: true);
            var scene = SceneManager.GetActiveScene();
            Assert.That(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<RabbitChasePath>(true)).Count(), Is.EqualTo(1), "one chase path");
            Assert.That(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Chapter0RabbitChaseStarter>(true)).Count(), Is.EqualTo(1), "one starter");
            Assert.That(chase.playOnStart, Is.False, "instance waits for the game (prefab default stays on)");
            Assert.That(chase.legs.Count, Is.EqualTo(1));
            Assert.That(chase.legs[0].hops.Count, Is.EqualTo(26), "26 hops from the art package");
            Assert.That(chase.player, Is.EqualTo(player.transform));
            Assert.That(chase.GetComponentsInChildren<Collider>(true), Is.Empty, "visual only: no colliders");
            Assert.That(chase.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
            var anim = chase.rabbit.GetComponentInChildren<Animator>(true);
            Assert.That(anim, Is.Not.Null);
            Assert.That(anim.runtimeAnimatorController, Is.Not.Null);
            Assert.That(anim.applyRootMotion, Is.False);
            var renderers = chase.rabbit.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers, Is.Not.Empty);
            foreach (var r in renderers)
                foreach (var m in r.sharedMaterials)
                {
                    Assert.That(m, Is.Not.Null, r.name + " material");
                    Assert.That(m.shader.isSupported, Is.True, $"{r.name}/{m.name} shader {m.shader.name} renders in URP");
                    Assert.That(m.shader.name, Does.Not.Contain("InternalErrorShader"));
                }
            Assert.That(renderers.Any(r => r.sharedMaterials.Any(m => m.shader.name == "RBT/Fur")), Is.True, "fur shader in use");
        }

        [UnityTest]
        public IEnumerator Meadow_Rabbit_WaitsDuringOpening_NoMoveBeforeGameplay()
        {
            yield return Load(openingSeen: false);
            Vector3 start = chase.legs[0].start;
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                Assert.That(director.HasGameplayStarted, Is.False, "still in the opening");
                Assert.That(starter.Started, Is.False, "no chase during the opening: " + Diag());
                Assert.That(chase.IsDone, Is.False);
                Assert.That(chase.rabbit.gameObject.activeSelf, Is.True, "rabbit visible and waiting");
                Assert.That(Flat(chase.rabbit.position, start), Is.LessThan(0.01f), "stays at the first point");
            }
        }

        [UnityTest]
        public IEnumerator Meadow_Rabbit_StartsOnceAfterGameplay_InView_Lands_Finishes_ProgressUnchanged_RestartRestores()
        {
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => director.HasGameplayStarted, 15f, "gameplay start");
            yield return WaitUntil(() => starter.Started, 2f, "chase start");
            Assert.That(starter.BeginCalls, Is.EqualTo(1));

            // 시작 시 시야: 메인 카메라 뷰포트 안(앞쪽)
            var cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Vector3 vp = cam.WorldToViewportPoint(chase.rabbit.position + Vector3.up * 0.3f);
            Assert.That(vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f, Is.True, $"rabbit in view at the chase start (viewport {vp:F2})");

            // 다시 부르기·외부 Begin은 재시작하지 않는다
            yield return WaitUntil(() => Flat(chase.rabbit.position, chase.legs[0].start) > 0.3f, 3f, "rabbit left the first point");
            Vector3 before = chase.rabbit.position;
            starter.Begin();
            chase.Begin();
            yield return Frames(2);
            Assert.That(starter.BeginCalls, Is.EqualTo(1), "starter calls Begin once");
            Assert.That(chase.IsWaiting, Is.False, "extra Begin does not reset to waiting");
            Assert.That(Flat(chase.rabbit.position, chase.legs[0].start), Is.GreaterThanOrEqualTo(Flat(before, chase.legs[0].start) - 0.5f), "no snap back to the start");

            // 진행: 착지점마다 지면 근처, 마지막 홉에서 굴로 들어가 사라짐
            Time.timeScale = 2f;
            var leg = chase.legs[0];
            // 착지점 자체와 지면(프레임 속도와 무관한 정적 확인, 마지막 굴 홉 제외)
            for (int i = 0; i < leg.hops.Count - 1; i++)
            {
                var to = leg.hops[i].to;
                Assert.That(Physics.Raycast(to + Vector3.up * 2f, Vector3.down, out var sg, 6f, Physics.DefaultRaycastLayers & ~(1 << 2), QueryTriggerInteraction.Ignore), Is.True, $"ground under hop {i + 1}");
                Assert.That(Mathf.Abs(to.y - sg.point.y), Is.LessThan(0.15f), $"hop {i + 1} lands on the ground");
            }
            float worst = 0f;
            int samples = 0;
            float cap = Time.realtimeSinceStartup + 20f;
            while (!chase.IsDone)
            {
                if (Time.realtimeSinceStartup > cap) Assert.Fail("chase did not finish: " + Diag());
                yield return null;
                if (chase.IsDone) break;
                var p = chase.rabbit.position;
                // 웅크림(지면) 구간만: 착지점과 같은 위치일 때 지면과 비교(마지막 굴 홉 제외)
                for (int i = 0; i < leg.hops.Count - 1; i++)
                {
                    if ((p - leg.hops[i].to).sqrMagnitude > 1e-6f) continue;
                    if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var g, 6f, Physics.DefaultRaycastLayers & ~(1 << 2), QueryTriggerInteraction.Ignore))
                    {
                        worst = Mathf.Max(worst, Mathf.Abs(p.y - g.point.y));
                        samples++;
                    }
                }
            }
            Time.timeScale = 1f;
            Assert.That(samples, Is.GreaterThan(0), "sampled at least one crouch on the ground during the run");
            Assert.That(worst, Is.LessThan(0.15f), "landings sit on the ground (no sinking or floating)");
            Assert.That(chase.rabbit.gameObject.activeSelf, Is.False, "rabbit gone after the last hop (into the hole)");
            Assert.That(director.Progress.RabbitHoleEntered, Is.False, "chase does not change progress");
            Assert.That(director.IsLoadRequested || director.IsRestarting, Is.False, "no scene change from the chase");
            var entry = Object.FindFirstObjectByType<Chapter0RabbitHoleEntry>();
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Target != null && entry.Target.isActiveAndEnabled, Is.True, "rabbit hole F target still there");
            yield return Frames(5);
            Assert.That(starter.BeginCalls, Is.EqualTo(1), "no restart after finish");

            // 재시작: 새 씬에서 토끼가 다시 대기 → 한 번 출발
            var oldDirector = director;
            Assert.That(director.RequestRestart(), Is.True);
            yield return WaitUntil(() => oldDirector == null && director != null, 30f, "restarted scene");
            Assert.That(chase.rabbit.gameObject.activeSelf, Is.True, "rabbit back after restart");
            Assert.That(chase.IsDone, Is.False);
            yield return WaitUntil(() => director.HasGameplayStarted && starter.Started, 15f, "chase again after restart");
            Assert.That(starter.BeginCalls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Meadow_Rabbit_LateActivation_StarterAndPath_StillStartOnce()
        {
            GameObject pathGo = null;
            onLoaded = scene =>
            {
                // 로드 직후(Start 전) 경로를 끄고 시작기도 꺼 둔다: 게임플레이 시작 이벤트를 놓친 상황
                pathGo = InScene<RabbitChasePath>(scene).gameObject;
                pathGo.SetActive(false);
                InScene<Chapter0RabbitChaseStarter>(scene).enabled = false;
            };
            yield return Load(openingSeen: true);
            yield return WaitUntil(() => director.HasGameplayStarted, 15f, "gameplay start");
            yield return Frames(5);
            Assert.That(starter.Started, Is.False, "nothing while disabled");

            starter.enabled = true; // 이벤트는 이미 지나감 → HasGameplayStarted로 판단
            yield return Frames(3);
            Assert.That(starter.Started, Is.False, "path not active yet: wait, do not lose the start");
            pathGo.SetActive(true); // 경로 Start(대기 자세)가 끝난 뒤 출발해야 한다
            yield return WaitUntil(() => starter.Started, 2f, "late start");
            Vector3 start = chase.legs[0].start;
            yield return WaitUntil(() => Flat(chase.rabbit.position, start) > 0.3f, 3f, "rabbit actually moves");
            Assert.That(starter.BeginCalls, Is.EqualTo(1));
            Assert.That(chase.IsWaiting, Is.False);
        }
    }
}
#endif
