using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AlicesLastHope.Dialogue;
using AlicesLastHope.GameFlow;
using AlicesLastHope.GiantRoom;
using AlicesLastHope.Interaction;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using AlicesLastHope.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 빌드 점검(7-3). Development Build를 <c>-alh-smoke</c> 인자로 실행할 때만 동작하고, 그 밖에는(에디터·Release·인자 없음) 아무것도 만들지 않는다.
    /// 초원에서 실제 로드 API(<see cref="Chapter0Director.RequestLoad"/>)로 거인의 방을 불러오고, 측정 지점 성능, 쿠키 첫 실행·침수 전환 프레임,
    /// 티컵 탈출·완료 화면·Enter 새 게임을 차례로 확인한 뒤 <c>persistentDataPath/smoke.txt</c>와 화면 캡처를 남기고 종료한다.
    /// 진행 단계는 개발용 상태 설정(<see cref="GiantRoomFlow.DevAdvanceTo"/>)과 대상 직접 요청으로 옮긴다: 실제 입력 완주를 대체하지 않는다.
    /// </summary>
    public sealed class DevBuildSmoke : MonoBehaviour
    {
        public const string Argument = "-alh-smoke";
        const string GiantRoomPath = "Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity";

        readonly StringBuilder report = new();
        string outDir;
        int shot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isEditor || !Debug.isDebugBuild) return;
            if (!System.Environment.GetCommandLineArgs().Contains(Argument)) return;
            var go = new GameObject("DevBuildSmoke");
            DontDestroyOnLoad(go);
            go.AddComponent<DevBuildSmoke>();
        }

        void Log(string line)
        {
            report.AppendLine(line);
            Debug.Log("[Smoke] " + line);
        }

        IEnumerator Start()
        {
            outDir = Path.Combine(Application.persistentDataPath, "smoke");
            Directory.CreateDirectory(outDir);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Log($"device: {SystemInfo.processorType} | GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) | RAM {SystemInfo.systemMemorySize}MB | screen {Screen.width}x{Screen.height}");
            yield return Run();
            File.WriteAllText(Path.Combine(outDir, "smoke.txt"), report.ToString(), Encoding.UTF8);
            Debug.Log("[Smoke] done: " + outDir);
            Application.Quit();
        }

        IEnumerator Until(System.Func<bool> cond, float cap, string what)
        {
            float t = Time.realtimeSinceStartup;
            while (!cond())
            {
                if (Time.realtimeSinceStartup - t > cap) { Log($"TIMEOUT {what} ({cap}s)"); yield break; }
                yield return null;
            }
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string p = Path.Combine(outDir, $"{++shot:00}_{name}.png");
            ScreenCapture.CaptureScreenshot(p);
            Log("screenshot " + Path.GetFileName(p));
            yield return null;
        }

        static IEnumerator Tap(Key key)
        {
            var kb = Keyboard.current;
            if (kb == null) yield break;
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        static T Find<T>() where T : Object => FindAnyObjectByType<T>();

        IEnumerator Run()
        {
            // 0. 타이틀에서 새 게임(Step 18-2)
            yield return Until(() => Find<OfficialTitleScreen>() != null, 60f, "title");
            var title = Find<OfficialTitleScreen>();
            if (title != null) Log($"title new game = {title.StartNewGame()}");
            // 1. 초원 → 거인의 방(실제 로드 API, 토끼굴 연출은 생략)
            yield return Until(() => Find<Chapter0Director>() != null, 60f, "meadow director");
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("meadow");
            var director = Find<Chapter0Director>();
            float t0 = Time.realtimeSinceStartup;
            Log($"RequestLoad(GiantRoom) = {director.RequestLoad(GiantRoomPath)}");
            GiantRoomFlow flow = null;
            yield return Until(() => (flow = Find<GiantRoomFlow>()) != null, 120f, "giant room scene");
            Log($"giant room scene active after {Time.realtimeSinceStartup - t0:F2}s (includes the director's leave fade)");
            var runner = Find<DialogueRunner>();
            bool dialogueShot = false;
            float tDialog = -1f;
            float t1 = Time.realtimeSinceStartup;
            while (flow != null && !(flow.Director != null && flow.Director.HasGameplayStarted) && Time.realtimeSinceStartup - t1 < 120f)
            {
                if (!dialogueShot && runner != null && runner.IsPlaying && Time.realtimeSinceStartup - (tDialog < 0 ? tDialog = Time.realtimeSinceStartup : tDialog) > 1.2f)
                {
                    dialogueShot = true;
                    yield return Shot("arrival_dialogue");
                }
                yield return null;
            }
            Log($"control after {Time.realtimeSinceStartup - t0:F2}s from RequestLoad; scene {SceneManager.GetActiveScene().name}; objective {flow.Director.Progress?.CurrentObjectiveId}");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("gr_control_objective");

            var player = Find<PlayerController>();
            var cam = Find<PlayerCameraController>();
            var bench = Find<DevPerfBenchmark>();

            // 2. 침수 전 측정 지점
            var spots = new List<(string, Vector3, float)>();
            if (bench != null) spots.AddRange(bench.Spots.Select(s => (s.name, s.position, s.yaw)));
            if (flow.FloodSafeSpot != null) spots.Add(("round_table_top", flow.FloodSafeSpot.position, 90f));
            Log("-- dry room (spot | fps avg | ms median / p95 / max | cpu main / gpu ms | draw calls | tris | mem MB)");
            foreach (var s in spots) yield return Measure(s.Item1, s.Item2, s.Item3, player, cam);
            yield return MirrorCompare(player, cam, spots.FirstOrDefault(s => s.Item1.Contains("mirror")));
            if (spots.Count > 0) yield return AliceCompare(player, cam, spots[0]);
            yield return AliceJump(player, cam, spots.Count > 0 ? spots[0] : default);

            // 3. 쿠키 첫 실행(세션 첫 쿠키 대사)
            Log($"DevAdvanceTo(Cookie) = {flow.DevAdvanceTo(GiantRoomFlow.DevStage.Cookie)}");
            yield return null;
            var t = flow.InteractionTargets;
            // 대조: 접근 원기둥 중심(바닥이 아닐 수 있음)에 바로 세웠을 때. 1차 점검에서 이 자리가 CPU 338ms였다.
            LogOverlaps("cookie approach center", t.cookie.ApproachCenter, player);
            yield return Measure("cookie_center_idle (fixed view, control)", t.cookie.ApproachCenter, 0f, player, cam, 4f, rotate: false);
            yield return StandNear(t.cookie, player, cam);
            yield return Measure("cookie_floor_idle (fixed view, test placement)", player.transform.position, player.FacingYaw, player, cam, 4f, rotate: false);
            yield return Interact(flow, t.cookie, "cookie", 8f, runner, flow.Dialogues.cookie, "cookie_dialogue");

            // 4. 침수 전환
            yield return StandNear(t.potion, player, cam);
            yield return new WaitForSecondsRealtime(1f);
            yield return Interact(flow, t.potion, "potion+flood", 45f, runner, flow.Dialogues.floodB, "flood_dialogue");
            Log($"flooded={flow.Progress.Flooded} objective={flow.Director.Progress?.CurrentObjectiveId}");
            Log("-- flooded room");
            if (flow.FloodSafeSpot != null)
            {
                yield return Measure("flooded_table_top", flow.FloodSafeSpot.position, 90f, player, cam);
                yield return Measure("flooded_view_to_door", flow.FloodSafeSpot.position, flow.MainDoor != null ? Yaw(flow.FloodSafeSpot.position, flow.MainDoor.position) : 0f, player, cam);
            }

            // 5. 티스푼 → 티컵 탈출 → 완료 화면 → Enter 새 게임
            yield return StandNear(t.teaspoon, player, cam);
            yield return Interact(flow, t.teaspoon, "teaspoon", 8f, runner, null, "teaspoon_notice");
            Log($"teaspoon held={flow.PlayerInventory.Has(flow.TeaspoonItem)}");
            LogWeapon("after teaspoon pickup");
            yield return StandNear(t.teacup, player, cam);
            yield return new WaitForSecondsRealtime(1f);
            yield return Interact(flow, t.teacup, "teacup ride", 60f, runner, flow.Dialogues.escape, "escape_dialogue", () => flow.TeacupRideCompleted);
            Log($"teacup ride completed={flow.TeacupRideCompleted} distance={flow.TeacupRideDistance:F1}m");
            LogWeapon("after teacup ride");
            for (int i = 0; i < 20 && !flow.WaitingForNewGame; i++)
            {
                yield return Tap(Key.Space);
                yield return new WaitForSecondsRealtime(1.2f);
            }
            Log($"completion screen waiting={flow.WaitingForNewGame} visible={flow.Completion != null && flow.Completion.CompletionVisible} (escape dialogue advanced by injected Space)");
            if (!flow.WaitingForNewGame) yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("completion");
            var grScene = flow.gameObject.scene;
            yield return Tap(Key.Enter);
            yield return Until(() => Find<GiantRoomFlow>() == null && Find<Chapter0Director>() != null && SceneManager.GetActiveScene() != grScene, 90f, "meadow after Enter");
            Log($"after Enter: active scene {SceneManager.GetActiveScene().name}, opening seen={GameSessionState.OpeningSeen}, giant room completed={GameSessionState.GiantRoomCompleted}");
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("meadow_new_game");
            LogWeapon("meadow after new game");
        }

        // ---------------------------------------------------------------- Step 8 앨리스

        void LogWeapon(string when)
        {
            var w = Find<PlayerWeaponVisual>();
            if (w == null) { Log($"weapon {when}: PlayerWeaponVisual missing"); return; }
            bool shown = w.Renderers.Any(r => r != null && !r.forceRenderingOff && r.enabled);
            Log($"weapon {when}: visible={shown} hasWeaponItem={w.HasWeaponItem}");
        }

        /// <summary>앨리스 모델 비용: 같은 지점에서 앨리스 렌더러를 끈 측정과 비교한다(Step 8 성능 비교).</summary>
        IEnumerator AliceCompare(PlayerController player, PlayerCameraController cam, (string, Vector3, float) spot)
        {
            var renderers = player.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToList();
            // 빌드에서는 메시 읽기가 꺼져 있어 triangles 배열을 읽을 수 없다: 서브메시 인덱스 수로 센다.
            long tris = renderers.Where(r => !r.forceRenderingOff && r.sharedMesh != null)
                .Sum(r => Enumerable.Range(0, r.sharedMesh.subMeshCount).Sum(i => (long)r.sharedMesh.GetIndexCount(i)) / 3);
            Log($"-- Alice model cost at {spot.Item1}: {renderers.Count} skinned renderers, {tris} visible triangles");
            foreach (var r in renderers) r.enabled = false;
            yield return Measure(spot.Item1 + " (Alice hidden)", spot.Item2, spot.Item3, player, cam);
            foreach (var r in renderers) r.enabled = true;
            yield return Measure(spot.Item1 + " (Alice shown, again)", spot.Item2, spot.Item3, player, cam);
        }

        /// <summary>실제 입력(Space)으로 제자리 점프 1회: 프레임 시간, 지나간 Animator 상태, 물리 상승.</summary>
        IEnumerator AliceJump(PlayerController player, PlayerCameraController cam, (string, Vector3, float) spot)
        {
            if (spot.Item1 != null) yield return Teleport(player, cam, spot.Item2, spot.Item3);
            yield return new WaitForSecondsRealtime(1.5f);
            var animator = player.GetComponentInChildren<PlayerAnimatorBridge>()?.Animator;
            string[] names = { "Locomotion", "JumpStart", "JumpRun", "Airborne", "Land" };
            var seen = new List<string>();
            var ms = new List<float>();
            float y0 = player.transform.position.y, rise = 0f;
            int jumps = 0;
            void OnJump() => jumps++;
            player.Jumped += OnJump;
            Keyboard kb = Keyboard.current;
            if (kb != null) InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Space));
            float start = Time.realtimeSinceStartup;
            bool released = false;
            while (Time.realtimeSinceStartup - start < 1.6f)
            {
                yield return null;
                if (!released && kb != null && ms.Count >= 1) { InputSystem.QueueStateEvent(kb, new KeyboardState()); released = true; } // Tap과 같이 2프레임 누름
                ms.Add(Time.unscaledDeltaTime * 1000f);
                rise = Mathf.Max(rise, player.transform.position.y - y0);
                if (animator != null)
                {
                    var info = animator.GetCurrentAnimatorStateInfo(0);
                    foreach (var n in names) if (info.IsName(n) && (seen.Count == 0 || seen[^1] != n)) seen.Add(n);
                }
            }
            player.Jumped -= OnJump;
            Log($"Alice jump (injected Space): jumps={jumps} rise={rise:F2}m states={string.Join(">", seen)} frames={ms.Count} median {Pct(ms.OrderBy(x => x).ToList(), 0.5f):F1}ms max {(ms.Count > 0 ? ms.Max() : 0):F1}ms");
        }

        void LogOverlaps(string what, Vector3 feet, PlayerController player)
        {
            var cc = player.GetComponent<CharacterController>();
            float r = cc != null ? cc.radius : 0.3f, h = cc != null ? cc.height : 1.6f;
            var hits = Physics.OverlapCapsule(feet + Vector3.up * r, feet + Vector3.up * (h - r), r, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(c => !c.transform.IsChildOf(player.transform))
                .Select(c => $"{c.name}({c.GetType().Name}{(c is MeshCollider mc && mc.sharedMesh != null ? $" mesh {mc.sharedMesh.name} {mc.sharedMesh.vertexCount} verts, convex {mc.convex}" : "")})");
            Log($"{what} {feet}: capsule overlaps [{string.Join(", ", hits)}]");
        }

        /// <summary>PlayMode 테스트의 StandAt과 같은 방식: 접근 원기둥 안 링에서 아래로 쏴 실제 바닥을 찾아 그 위에 대상을 보며 선다.</summary>
        IEnumerator StandNear(Interactable target, PlayerController player, PlayerCameraController cam)
        {
            Physics.SyncTransforms();
            Vector3 c = target.ApproachCenter;
            for (float r = 0.5f; r <= target.ApproachRadius * 0.85f; r += 0.3f)
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                Vector3 top = c + new Vector3(Mathf.Sin(a) * r, target.HeightAbove + 0.6f, Mathf.Cos(a) * r);
                if (!Physics.Raycast(top, Vector3.down, out var hit, target.HeightAbove + target.HeightBelow + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (hit.collider.transform.IsChildOf(player.transform)) continue;
                float dy = hit.point.y - c.y;
                if (dy < -target.HeightBelow + 0.05f || dy > target.HeightAbove - 0.05f) continue;
                yield return Teleport(player, cam, hit.point, Yaw(hit.point, target.LookPoint));
                Log($"stand near {target.name}: {hit.point} on {hit.collider.name}");
                yield break;
            }
            Log($"stand near {target.name}: no floor found, using the approach center");
            yield return Teleport(player, cam, c, 0f);
        }

        static float Yaw(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        static IEnumerator Teleport(PlayerController player, PlayerCameraController cam, Vector3 feet, float yaw)
        {
            player.Teleport(feet + Vector3.up * 0.02f, yaw);
            if (cam != null) cam.SnapBehind(yaw);
            yield return null;
        }

        IEnumerator Interact(GiantRoomFlow flow, Interactable target, string what, float cap, DialogueRunner runner, DialogueSequence shotOn, string shotName, System.Func<bool> extraDone = null)
        {
            var frames = new List<float>();
            bool accepted = target.TryInteract();
            Log($"{what}: TryInteract = {accepted}");
            if (!accepted) yield break;
            float start = Time.realtimeSinceStartup;
            bool shotTaken = false;
            while (Time.realtimeSinceStartup - start < cap)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                if (!shotTaken && shotOn != null && runner != null && runner.CurrentSequence == shotOn && Time.realtimeSinceStartup - start > 1f)
                {
                    shotTaken = true;
                    yield return new WaitForSecondsRealtime(0.8f);
                    yield return Shot(shotName);
                }
                bool done = extraDone != null ? extraDone() : !flow.Cutscenes.IsRunning && (runner == null || !runner.IsPlaying);
                if (done && Time.realtimeSinceStartup - start > 1f) break;
            }
            if (shotOn == null) yield return Shot(shotName);
            var sorted = frames.OrderBy(x => x).ToList();
            string top = string.Join(", ", frames.Select((ms, i) => (ms, i)).OrderByDescending(x => x.ms).Take(5).Select(x => $"#{x.i}:{x.ms:F1}"));
            Log($"{what}: {frames.Count} frames in {Time.realtimeSinceStartup - start:F1}s, median {Pct(sorted, 0.5f):F1}ms, max {(sorted.Count > 0 ? sorted[^1] : 0):F1}ms, >50ms {frames.Count(x => x > 50f)}, >33ms {frames.Count(x => x > 33.4f)}; top {top}");
        }

        static float Pct(List<float> sorted, float p) => sorted.Count == 0 ? 0f : sorted[Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * p), 0, sorted.Count - 1)];

        IEnumerator Measure(string name, Vector3 pos, float yaw, PlayerController player, PlayerCameraController cam, float sample = 8f, bool rotate = true)
        {
            yield return Teleport(player, cam, pos, yaw);
            yield return new WaitForSecondsRealtime(2f);
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            var ms = new List<float>();
            double cpu = 0, gpu = 0; int timings = 0;
            long drawSum = 0, triSum = 0; int recFrames = 0;
            var ft = new FrameTiming[1];
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < sample)
            {
                if (cam != null && rotate) cam.SnapBehind(yaw + 360f * Mathf.Clamp01((Time.realtimeSinceStartup - start) / sample));
                yield return null;
                ms.Add(Time.unscaledDeltaTime * 1000f);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { cpu += ft[0].cpuMainThreadFrameTime; gpu += ft[0].gpuFrameTime; timings++; }
                if (draws.Valid && draws.LastValue > 0) { drawSum += draws.LastValue; triSum += tris.LastValue; recFrames++; }
            }
            var sorted = ms.OrderBy(x => x).ToList();
            float avgMs = ms.Count > 0 ? ms.Average() : 0f;
            Log($"{name} | {(avgMs > 0 ? 1000f / avgMs : 0):F0} fps | {Pct(sorted, 0.5f):F1} / {Pct(sorted, 0.95f):F1} / {(sorted.Count > 0 ? sorted[^1] : 0):F1} | " +
                $"{(timings > 0 ? cpu / timings : 0):F1} / {(timings > 0 ? gpu / timings : 0):F1} | {(recFrames > 0 ? drawSum / recFrames : 0)} | {(recFrames > 0 ? triSum / recFrames / 1000 : 0)}k | {mem.LastValue / (1024 * 1024)}");
        }

        IEnumerator MirrorCompare(PlayerController player, PlayerCameraController cam, (string, Vector3, float) spot)
        {
            if (spot.Item1 == null) yield break;
            var mirrors = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(m => m.GetType().Name == "AlicePlanarMirror" && m.enabled).ToList();
            Log($"-- reflection compare at {spot.Item1}: {mirrors.Count} AlicePlanarMirror enabled");
            if (mirrors.Count == 0) yield break;
            foreach (var m in mirrors) m.enabled = false;
            yield return Measure(spot.Item1 + " (reflection off)", spot.Item2, spot.Item3, player, cam);
            foreach (var m in mirrors) m.enabled = true;
        }
    }
}
