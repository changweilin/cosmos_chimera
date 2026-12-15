using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Cosmimera.EditorTools
{
    /// <summary>Builds the headless dedicated server executable from the same project scenes (P6-02, multiplayer.md).</summary>
    /// <remarks>
    /// Pre: invoked from Unity Editor menu or <c>-executeMethod Cosmimera.EditorTools.DedicatedServerBuild.BuildWindowsHeadless</c>.
    /// Post: produces a Windows64 Server subtarget executable under <c>Builds/DedicatedServer/</c>.
    /// Side effects: invokes BuildPipeline.BuildPlayer and writes build artifacts to disk.
    /// </remarks>
    public static class DedicatedServerBuild
    {
        private const string WindowsOutputDir = "Builds/DedicatedServer";
        private const string LinuxOutputDir = "Builds/DedicatedServerLinux";
        private const string ScenePath = "Assets/_Project/Bootstrap/Demo/Demo.unity";

        /// <summary>Builds a Windows x64 headless dedicated server player.</summary>
        /// <remarks>Pre: Demo.unity exists. Post: exits 1 on build failure in batchmode. Side effects: writes executable to Builds/DedicatedServer.</remarks>
        [MenuItem("Cosmimera/Build/Dedicated Server (Windows Headless)")]
        public static void BuildWindowsHeadless()
        {
            BuildHeadless(WindowsOutputDir, "CosmimeraServer.exe", BuildTarget.StandaloneWindows64);
        }

        /// <summary>Builds a Linux x64 headless dedicated server player (P6-08).</summary>
        /// <remarks>Pre: Demo.unity exists and Linux Dedicated Server Build Support module is installed. Post: exits 1 on build failure in batchmode. Side effects: writes executable to Builds/DedicatedServerLinux.</remarks>
        [MenuItem("Cosmimera/Build/Dedicated Server (Linux Headless)")]
        public static void BuildLinuxHeadless()
        {
            BuildHeadless(LinuxOutputDir, "CosmimeraServer.x86_64", BuildTarget.StandaloneLinux64);
        }

        private static void BuildHeadless(string outputDir, string exeName, BuildTarget target)
        {
            Directory.CreateDirectory(outputDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outputDir, exeName),
                target = target,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[DedicatedServerBuild] ({target}) Failed: {report.summary.result} ({report.summary.totalErrors} errors)");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }

                return;
            }

            Debug.Log($"[DedicatedServerBuild] ({target}) Succeeded: {options.locationPathName} ({report.summary.totalSize} bytes)");
        }
    }
}
