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
        private const string OutputDir = "Builds/DedicatedServer";
        private const string ScenePath = "Assets/_Project/Bootstrap/Demo/Demo.unity";

        /// <summary>Builds a Windows x64 headless dedicated server player.</summary>
        /// <remarks>Pre: Demo.unity exists. Post: throws on build failure in batchmode. Side effects: writes executable to Builds/DedicatedServer.</remarks>
        [MenuItem("Cosmimera/Build/Dedicated Server (Windows Headless)")]
        public static void BuildWindowsHeadless()
        {
            Directory.CreateDirectory(OutputDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(OutputDir, "CosmimeraServer.exe"),
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[DedicatedServerBuild] Failed: {report.summary.result} ({report.summary.totalErrors} errors)");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }

                return;
            }

            Debug.Log($"[DedicatedServerBuild] Succeeded: {options.locationPathName} ({report.summary.totalSize} bytes)");
        }
    }
}
