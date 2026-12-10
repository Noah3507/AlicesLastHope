using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AlicesLastHope.Player;
using AlicesLastHope.PlayerCamera;
using UnityEngine;

namespace AlicesLastHope.Dev
{
    /// <summary>
    /// 개발용 성능 측정. 실행 인자에 <c>-alh-perfbench</c>가 있을 때만 동작하고, 없으면 아무것도 하지 않는다.
    /// 지정한 지점마다 앨리스를 옮기고 카메라를 한 바퀴 천천히 돌리며 프레임 시간을 기록한 뒤
    /// <c>Application.persistentDataPath/perfbench.txt</c>에 쓰고 종료한다. VSync와 프레임 제한은 실행 중에만 끈다(프로젝트 설정 변경 없음).
    /// </summary>
    public sealed class DevPerfBenchmark : MonoBehaviour
    {
        public const string Argument = "-alh-perfbench";

        [System.Serializable]
        public struct Spot
        {
            public string name;
            public Vector3 position;
            public float yaw;
        }

        [SerializeField] PlayerController player;
        [SerializeField] PlayerCameraController playerCamera;
        [SerializeField] List<Spot> spots = new();
        [SerializeField] float warmupSeconds = 3f;
        [SerializeField] float sampleSeconds = 15f;

        public IReadOnlyList<Spot> Spots => spots;

        void Start()
        {
            if (!HasArgument()) { enabled = false; return; }
            StartCoroutine(Run());
        }

        static bool HasArgument()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == Argument) return true;
            return false;
        }

        IEnumerator Run()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var cursor = GetComponent<DevCursorLock>();
            if (cursor != null) cursor.enabled = false;
            player.ManualSimulation = true;
            yield return new WaitForSeconds(2f); // 첫 로드 직후 셰이더·텍스처 준비

            var sb = new StringBuilder();
            sb.AppendLine("AlicesLastHope perfbench");
            sb.AppendLine($"device: {SystemInfo.deviceModel} | CPU {SystemInfo.processorType} ({SystemInfo.processorCount} threads) | GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) | RAM {SystemInfo.systemMemorySize}MB");
            sb.AppendLine($"resolution: {Screen.width}x{Screen.height} fullscreen={Screen.fullScreenMode} | quality: {QualitySettings.names[QualitySettings.GetQualityLevel()]} | vSync 0, targetFrameRate -1 | development={Debug.isDebugBuild}");
            sb.AppendLine($"per spot: warmup {warmupSeconds}s, sample {sampleSeconds}s while the camera turns 360 deg at default pitch");
            sb.AppendLine("spot\tframes\tavg_ms\tavg_fps\tp95_ms\tp99_ms\tmax_ms\t1%low_fps");

            var times = new List<float>(4096);
            foreach (var spot in spots)
            {
                player.Teleport(spot.position, spot.yaw);
                playerCamera.SnapBehind(spot.yaw);
                for (float t = 0f; t < warmupSeconds; t += Time.unscaledDeltaTime) yield return null;

                times.Clear();
                float elapsed = 0f;
                while (elapsed < sampleSeconds)
                {
                    yield return null;
                    float dt = Time.unscaledDeltaTime;
                    elapsed += dt;
                    times.Add(dt * 1000f);
                    playerCamera.SnapBehind(spot.yaw + 360f * Mathf.Clamp01(elapsed / sampleSeconds));
                }
                sb.AppendLine(Summarize(spot.name, times));
            }

            string path = Path.Combine(Application.persistentDataPath, "perfbench.txt");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[DevPerfBenchmark]\n" + sb + "\nwritten " + path);
            Application.Quit();
        }

        static string Summarize(string name, List<float> ms)
        {
            var sorted = new List<float>(ms);
            sorted.Sort();
            float total = 0f;
            foreach (var v in ms) total += v;
            float avg = total / ms.Count;
            float P(float q) => sorted[Mathf.Clamp(Mathf.CeilToInt(q * sorted.Count) - 1, 0, sorted.Count - 1)];
            int worst = Mathf.Max(1, sorted.Count / 100);
            float worstSum = 0f;
            for (int i = sorted.Count - worst; i < sorted.Count; i++) worstSum += sorted[i];
            float low1 = 1000f / (worstSum / worst);
            return $"{name}\t{ms.Count}\t{avg:F2}\t{1000f / avg:F1}\t{P(0.95f):F2}\t{P(0.99f):F2}\t{sorted[sorted.Count - 1]:F2}\t{low1:F1}";
        }
    }
}
