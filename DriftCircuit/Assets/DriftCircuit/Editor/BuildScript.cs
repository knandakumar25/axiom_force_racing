using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DriftCircuit.Editor
{
    /// <summary>Headless CI/Docker player build entry points invoked via -executeMethod.</summary>
    public static class BuildScript
    {
        public static void PerformBuild()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string output = GetArg("-buildOutput") ?? DefaultOutputFor(target);
            string directory = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();

            if (scenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes found in EditorBuildSettings.");

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Build failed for {target}: {summary.result} ({summary.totalErrors} errors).");

            Debug.Log($"Build succeeded for {target}: {summary.totalSize} bytes -> {output}");
        }

        private static string DefaultOutputFor(BuildTarget target) => target switch
        {
            BuildTarget.StandaloneLinux64 => "Builds/linux/AxiomForceRacing.x86_64",
            BuildTarget.StandaloneWindows64 => "Builds/windows/AxiomForceRacing.exe",
            BuildTarget.WebGL => "Builds/web/site",
            BuildTarget.Android => "Builds/android/AxiomForceRacing.aab",
            _ => $"Builds/{target}/AxiomForceRacing"
        };

        private static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.Ordinal))
                    return args[i + 1];
            }
            return null;
        }
    }
}
