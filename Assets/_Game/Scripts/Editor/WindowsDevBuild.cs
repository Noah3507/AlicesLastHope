using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AlicesLastHope.Editor
{
    /// <summary>
    /// Windows 64비트 Development Build. Build Settings에 켜진 씬 목록을 그대로 써서 Editor·PlayMode 테스트와 같은 씬 경로를 쓴다(DD-042).
    /// 명령줄: unity build . --target StandaloneWindows64 --execute-method AlicesLastHope.Editor.WindowsDevBuild.BuildFromCommandLine -o &lt;폴더&gt;
    /// 산출물은 저장소 밖에 둔다. Unity가 빌드 중 다시 쓰는 ProjectSettings·URP 에셋 변경은 커밋하지 않는다(PlayerSystem.md).
    /// </summary>
    public static class WindowsDevBuild
    {
        const string ExeName = "AlicesLastHope.exe";

        public static void BuildFromCommandLine()
        {
            string output = ArgValue("-buildOutput");
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("-buildOutput <folder> is required");
            var report = Build(output);
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        public static BuildReport Build(string outputFolder)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("No enabled scenes in Build Settings");
            Directory.CreateDirectory(outputFolder);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(outputFolder, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[WindowsDevBuild] {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, " +
                      $"errors {report.summary.totalErrors}, warnings {report.summary.totalWarnings}, scenes: {string.Join(", ", scenes)}");
            return report;
        }

        static string ArgValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
