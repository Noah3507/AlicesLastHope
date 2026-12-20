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
    /// 이 메서드는 Unity 명령줄 인자 <c>-buildOutput &lt;폴더&gt;</c>만 읽는다. 두 가지 실행 방법이 같은 인자로 이어진다.
    /// <list type="bullet">
    /// <item>Unity CLI: <c>unity build . --target StandaloneWindows64 --execute-method AlicesLastHope.Editor.WindowsDevBuild.BuildFromCommandLine -o &lt;폴더&gt;</c>
    /// (CLI의 <c>-o</c>/<c>--output</c>은 <c>--execute-method</c>와 함께 쓰면 Unity에 <c>-buildOutput &lt;폴더&gt;</c>로 전달된다. CLI에 <c>-buildOutput</c>을 직접 주면 인자 오류가 난다.)</item>
    /// <item>Unity.exe 직접: <c>Unity.exe -batchmode -quit -projectPath &lt;프로젝트&gt; -buildTarget StandaloneWindows64 -executeMethod AlicesLastHope.Editor.WindowsDevBuild.BuildFromCommandLine -buildOutput &lt;폴더&gt;</c></item>
    /// </list>
    /// 정확한 명령과 확인 방법은 Docs/Systems/GameFlow.md "Windows Development Build" 절에 있다. 산출물은 저장소 밖에 둔다. Unity가 빌드 중 다시 쓰는 ProjectSettings·URP 에셋 변경은 커밋하지 않는다(PlayerSystem.md).
    /// </summary>
    public static class WindowsDevBuild
    {
        const string ExeName = "AlicesLastHope.exe";

        public static void BuildFromCommandLine()
        {
            string output = ArgValue("-buildOutput");
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("-buildOutput <folder> is required (unity build ... -o <folder> passes it)");
            var report = Build(output);
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        public static BuildReport Build(string outputFolder)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("No enabled scenes in Build Settings");
            // Step 9: 개발 빌드에만 CombatTest를 덧붙인다(-alh-combat-smoke 점검용). Build Settings(배포 씬 목록)는 바꾸지 않는다.
            if (File.Exists(CombatTestBuilder.ScenePath) && !scenes.Contains(CombatTestBuilder.ScenePath))
                scenes = scenes.Append(CombatTestBuilder.ScenePath).ToArray();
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
