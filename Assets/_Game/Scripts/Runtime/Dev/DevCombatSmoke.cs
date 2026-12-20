using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AlicesLastHope.Combat;
using AlicesLastHope.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// Step 9 전투 빌드 점검. Development Build를 <c>-alh-combat-smoke</c> 인자로 실행할 때만 동작한다(에디터·Release·인자 없음은 아무것도 만들지 않음).
    /// 개발 빌드에만 덧붙인 CombatTest 씬을 열고 실제 입력 이벤트(마우스 왼쪽·R)로 3타 콤보, 회피, 피격, 회복, 사망 뒤 재시작을 확인한 뒤
    /// 전투 중 프레임 시간을 측정해 <c>persistentDataPath/combat-smoke/combat-smoke.txt</c>와 화면 캡처를 남기고 종료한다.
    /// </summary>
    public sealed class DevCombatSmoke : MonoBehaviour
    {
        public const string Argument = "-alh-combat-smoke";
        const string ScenePath = "Assets/_Game/Scenes/Dev/CombatTest.unity";

        readonly StringBuilder report = new();
        string outDir;
        int shot;
        int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isEditor || !Debug.isDebugBuild) return;
            if (!System.Environment.GetCommandLineArgs().Contains(Argument)) return;
            var go = new GameObject("DevCombatSmoke");
            DontDestroyOnLoad(go);
            go.AddComponent<DevCombatSmoke>();
        }

        void Log(string line)
        {
            report.AppendLine(line);
            Debug.Log("[CombatSmoke] " + line);
        }

        void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Log((ok ? "PASS " : "FAIL ") + what);
        }

        IEnumerator Start()
        {
            outDir = Path.Combine(Application.persistentDataPath, "combat-smoke");
            Directory.CreateDirectory(outDir);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Log($"device: {SystemInfo.processorType} | GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) | RAM {SystemInfo.systemMemorySize}MB | screen {Screen.width}x{Screen.height}");
            yield return Run();
            Log($"result: {(failures == 0 ? "ALL PASS" : failures + " FAIL")}");
            File.WriteAllText(Path.Combine(outDir, "combat-smoke.txt"), report.ToString(), Encoding.UTF8);
            Debug.Log("[CombatSmoke] done: " + outDir);
            Application.Quit();
        }

        IEnumerator Until(System.Func<bool> cond, float cap, string what)
        {
            float t = Time.realtimeSinceStartup;
            while (!cond())
            {
                if (Time.realtimeSinceStartup - t > cap) { Log($"TIMEOUT {what} ({cap}s)"); failures++; yield break; }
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

        static IEnumerator Click()
        {
            var m = Mouse.current;
            if (m == null) yield break;
            InputSystem.QueueStateEvent(m, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(m, new MouseState());
            yield return null;
        }

        static IEnumerator Tap(Key key)
        {
            var kb = Keyboard.current;
            if (kb == null) yield break;
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        static IEnumerator Hold(Key key, float seconds)
        {
            var kb = Keyboard.current;
            if (kb == null) yield break;
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            yield return null;
        }

        /// <summary>초원(시작 씬)·거인의 방: 정책이 없어 실제 좌클릭·R이 아무 전투 행동도 만들지 않는지(요청서 18장).</summary>
        IEnumerator CheckStoryScene(string label)
        {
            yield return new WaitForSecondsRealtime(1.0f);
            var combat = FindAnyObjectByType<PlayerCombat>();
            if (combat == null) { Check(false, label + ": player combat component present"); yield break; }
            bool everActed = false;
            for (int i = 0; i < 3; i++)
            {
                yield return Click();
                everActed |= combat.State != CombatAction.None;
                yield return Tap(Key.R);
                everActed |= combat.State != CombatAction.None;
            }
            var weapon = combat.GetComponentInChildren<PlayerWeaponVisual>();
            Check(CombatScenePolicy.Current == null && !combat.CombatAllowed && !everActed && combat.State == CombatAction.None && (weapon == null || !weapon.Visible),
                $"{label}: combat disabled (policy {(CombatScenePolicy.Current != null)}, allowed {combat.CombatAllowed}, acted {everActed}, teaspoon shown {(weapon != null && weapon.Visible)})");
        }

        IEnumerator Run()
        {
            Log("first scene: " + SceneManager.GetActiveScene().path);
            yield return CheckStoryScene("Meadow");
            var gr = SceneManager.LoadSceneAsync("Assets/_Game/Scenes/Levels/Chapter0-2_GiantRoom.unity", LoadSceneMode.Single);
            if (gr == null) Check(false, "GiantRoom loadable");
            else { yield return gr; yield return CheckStoryScene("GiantRoom"); }

            float t0 = Time.realtimeSinceStartup;
            var op = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Single);
            if (op == null) { Check(false, "CombatTest is in the development build"); yield break; }
            yield return op;
            Log($"CombatTest loaded in {Time.realtimeSinceStartup - t0:F2}s");
            PlayerCombat combat = null;
            yield return Until(() => (combat = FindAnyObjectByType<PlayerCombat>()) != null, 10f, "player combat");
            if (combat == null) yield break;
            var tools = FindAnyObjectByType<DevCombatTestTools>();
            var pc = combat.GetComponent<PlayerController>();
            combat.RequireCursorLockForAttack = false; // 자동 점검 창은 포커스·커서 잠금을 보장할 수 없다(실제 플레이의 잠금 조건은 PlayMode 테스트가 검사)
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Until(() => pc.IsGrounded, 5f, "grounded at spawn");
            Check(combat.CombatAllowed && combat.HasWeapon, $"combat allowed {combat.CombatAllowed}, teaspoon {combat.HasWeapon}");
            var weapon = combat.GetComponentInChildren<PlayerWeaponVisual>();
            Check(weapon == null || !weapon.Visible, "teaspoon hidden while idle");

            // 1. 3타 콤보(정면 더미). 각 타의 연계 창 안에서 다시 클릭한다.
            var front = FindObjectsByType<DevCombatDummy>(FindObjectsSortMode.None).FirstOrDefault(d => d.name == "Dummy Front");
            int hitsBefore = combat.TotalHitsApplied;
            int frontBefore = front != null ? front.TotalDamageTaken : 0;
            yield return Click();
            Check(combat.State == CombatAction.Attack1, "click starts attack 1: " + combat.State + " / " + combat.LastRejectReason);
            yield return null;
            Check(weapon == null || weapon.Visible, "teaspoon visible during attack");
            for (int step = 0; step < 2; step++)
            {
                var expected = step == 0 ? CombatAction.Attack1 : CombatAction.Attack2;
                // 고fps에서는 앞 타의 연계 창 클릭 뒤에도 아직 앞 타일 수 있다: 이번 타가 시작된 뒤 그 창을 기다린다(창마다 첫 클릭만 유효).
                yield return Until(() => combat.State == expected, 2f, "attack " + (step + 1) + " active");
                yield return Until(() => combat.State != expected || combat.InComboWindow, 2f, "combo window " + (step + 1));
                yield return Click();
            }
            yield return Until(() => combat.State == CombatAction.Attack3, 2f, "attack 3");
            yield return Shot("attack3");
            yield return Until(() => combat.State == CombatAction.None, 3f, "combo end");
            int dealt = front != null ? front.TotalDamageTaken - frontBefore : -1;
            Check(dealt == 40, $"3-hit combo dealt {dealt} to Dummy Front (expected 40), player hits +{combat.TotalHitsApplied - hitsBefore}");
            yield return null;
            Check(weapon == null || !weapon.Visible, "teaspoon hidden after combo");

            // 2. 회피(입력 없음 → 뒤로) 거리.
            yield return new WaitForSecondsRealtime(0.3f);
            Vector3 before = pc.transform.position;
            yield return Tap(Key.R);
            Check(combat.State == CombatAction.Dodge, "R starts dodge: " + combat.State + " / " + combat.LastRejectReason);
            yield return Shot("dodge");
            yield return Until(() => combat.State == CombatAction.None, 3f, "dodge end");
            float moved = Vector3.ProjectOnPlane(pc.transform.position - before, Vector3.up).magnitude;
            Check(moved > 2.4f && moved < 3.2f, $"dodge moved {moved:F2} m (3 m requested, {pc.ForcedMotionActual:F2} m applied)");

            // 3. 피격 → 경직, 무적 중 중복 무시.
            tools.ResetAll();
            yield return new WaitForSecondsRealtime(0.5f);
            var r1 = tools.DealDamage(15);
            var r2 = tools.DealDamage(15);
            yield return null;
            Check(r1 == DamageResult.Applied && r2 == DamageResult.IgnoredInvulnerable && combat.Health.Current == 85, $"damage {r1}/{r2}, HP {combat.Health.Current}");
            Check(combat.State == CombatAction.HitStun, "hit stun: " + combat.State);
            yield return Shot("hit");
            yield return Until(() => combat.State == CombatAction.None, 2f, "hit stun end");

            // 4. 회복 시연 40(85 → 100 상한).
            yield return new WaitForSecondsRealtime(0.2f);
            Check(tools.StartHeal(), "heal demo starts");
            yield return Until(() => combat.State == CombatAction.None, 3f, "heal end");
            Check(combat.Health.Current == 100, "HP after heal " + combat.Health.Current);

            // 5. 사망 → 같은 씬 재시작 1회.
            int restarts = tools.RestartCount;
            tools.Kill();
            yield return null;
            Check(combat.IsDead, "dead after kill");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Shot("death");
            yield return Until(() => tools.RestartCount > restarts, 10f, "restart after death");
            Check(tools.RestartCount == restarts + 1 && combat.Health.Current == 100 && combat.State == CombatAction.None,
                $"restart count +{tools.RestartCount - restarts}, HP {combat.Health.Current}, state {combat.State}");

            // 5b. 기본 이동·점프 뒤 다시 전투(요청서 18장).
            yield return Hold(Key.W, 0.6f);
            yield return Until(() => pc.IsGrounded, 2f, "grounded after walk");
            yield return Tap(Key.Space);
            bool left = false;
            float jumpEnd = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < jumpEnd && !(left && pc.IsGrounded)) { left |= !pc.IsGrounded; yield return null; }
            Check(left && pc.IsGrounded, $"walk + jump + land (left ground {left})");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Click();
            Check(combat.State == CombatAction.Attack1, "attack after jump: " + combat.State + " / " + combat.LastRejectReason);
            yield return Until(() => combat.State == CombatAction.None, 2f, "attack end after jump");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Tap(Key.R);
            Check(combat.State == CombatAction.Dodge, "dodge after jump: " + combat.State + " / " + combat.LastRejectReason);
            yield return Until(() => combat.State == CombatAction.None, 2f, "dodge end after jump");

            // 6. 성능: 콤보·회피를 반복하며 프레임 시간.
            long monoBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int gcBefore = System.GC.CollectionCount(0);
            var frames = new List<float>();
            float until = Time.realtimeSinceStartup + 8f;
            int loop = 0;
            while (Time.realtimeSinceStartup < until)
            {
                if (combat.State == CombatAction.None) { if (loop++ % 3 == 2) yield return Tap(Key.R); else yield return Click(); }
                else if (combat.InComboWindow) yield return Click();
                frames.Add(Time.unscaledDeltaTime * 1000f);
                yield return null;
            }
            frames.Sort();
            Log($"combat frame ms: n {frames.Count}, avg {frames.Average():F2}, p50 {Pct(frames, 0.5f):F2}, p95 {Pct(frames, 0.95f):F2}, p99 {Pct(frames, 0.99f):F2}, max {frames[^1]:F2}");
            Log($"managed heap delta over the combat loop: {(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - monoBefore) / 1024} KB, gen0 collections {System.GC.CollectionCount(0) - gcBefore}");
            Log($"memory: total allocated {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)} MB, mono {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024)} MB");
            yield return Shot("end");
        }

        static float Pct(List<float> sorted, float p) => sorted.Count == 0 ? 0f : sorted[Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * p), 0, sorted.Count - 1)];
    }
}
