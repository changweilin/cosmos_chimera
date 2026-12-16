using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Cosmimera.EditorTools
{
    /// <summary>
    /// Release build entrypoints for Windows x64 Client and Dedicated Server targets (P7-05 / P7-12).
    /// Synchronizes canonical SemVer from <c>VERSION</c> / CLI arguments without dirtying committed ProjectSettings.
    /// </summary>
    /// <remarks>
    /// Pre: invoked from Unity Editor menu or batchmode <c>-executeMethod Cosmimera.EditorTools.ReleaseBuild.*</c>.
    /// Post: writes player executable and <c>build-manifest.json</c> under the target output directory, or exits 1 in batchmode.
    /// Side effects: writes build artifacts to disk; temporarily adjusts scripting backend / bundleVersion and restores them in finally.
    /// </remarks>
    public static class ReleaseBuild
    {
        private const string DefaultWindowsClientDir = "Builds/Release/Windows64";
        private const string DefaultLinuxServerDir = "Builds/Release/DedicatedServerLinux";
        private const string DefaultWindowsServerDir = "Builds/Release/DedicatedServerWin64";
        private const string FallbackScene = "Assets/_Project/Bootstrap/Demo.unity";

        [Serializable]
        private sealed class BuildManifest
        {
            public string product;
            public string version;
            public string platform;
            public string subtarget;
            public string backend;
            public string unityVersion;
            public string[] scenes;
            public string executable;
            public ulong totalSizeBytes;
            public int totalErrors;
            public string builtAtUtc;
        }

        /// <summary>Builds the Windows x64 release client (defaults to IL2CPP; supports CLI overrides).</summary>
        /// <remarks>
        /// Pre: Windows Build Support installed; optional CLI flags <c>-outputDir</c>, <c>-scriptingBackend</c>, <c>-releaseVersion</c>, <c>-buildBundles</c>.
        /// Post: writes <c>Cosmimera.exe</c> and <c>build-manifest.json</c>; exits 1 on failure in batchmode.
        /// Side effects: writes build artifacts; restores scripting backend and bundleVersion on exit.
        /// </remarks>
        [MenuItem("Cosmimera/Build/Release Client (Windows x64)")]
        public static void BuildWindowsClient()
        {
            string[] args = Environment.GetCommandLineArgs();
            string outputDir = GetArg(args, "-outputDir")
                               ?? GetArg(args, "-customBuildPath")
                               ?? DefaultWindowsClientDir;
            string backendArg = GetArg(args, "-scriptingBackend") ?? "IL2CPP";
            ScriptingImplementation backend = string.Equals(backendArg, "Mono2x", StringComparison.OrdinalIgnoreCase)
                ? ScriptingImplementation.Mono2x
                : ScriptingImplementation.IL2CPP;
            bool buildBundles = string.Equals(GetArg(args, "-buildBundles"), "true", StringComparison.OrdinalIgnoreCase);
            string version = ResolveVersion(args);

            RunClientBuild(outputDir, "Cosmimera.exe", BuildTarget.StandaloneWindows64, backend, version, buildBundles);
        }

        /// <summary>GameCI <c>unity-builder</c> entrypoint for Windows x64 client builds.</summary>
        /// <remarks>
        /// Pre: invoked by <c>game-ci/unity-builder</c> with <c>-customBuildPath</c> or default output directory.
        /// Post: writes Windows x64 executable and <c>build-manifest.json</c>; exits 1 on failure in batchmode.
        /// Side effects: same as <see cref="BuildWindowsClient"/>.
        /// </remarks>
        public static void BuildWindowsClientForCi()
        {
            BuildWindowsClient();
        }

        /// <summary>Builds the Linux x64 Dedicated Server release with versioned <c>build-manifest.json</c>.</summary>
        /// <remarks>
        /// Pre: Linux Dedicated Server Build Support installed; optional CLI flags <c>-outputDir</c>, <c>-releaseVersion</c>.
        /// Post: writes <c>CosmimeraServer.x86_64</c> and <c>build-manifest.json</c>; exits 1 on failure in batchmode.
        /// Side effects: writes server artifacts; restores bundleVersion on exit.
        /// </remarks>
        [MenuItem("Cosmimera/Build/Release Dedicated Server (Linux x64)")]
        public static void BuildDedicatedServerLinux()
        {
            string[] args = Environment.GetCommandLineArgs();
            string outputDir = GetArg(args, "-outputDir")
                               ?? GetArg(args, "-customBuildPath")
                               ?? DefaultLinuxServerDir;
            string version = ResolveVersion(args);
            RunServerBuild(outputDir, "CosmimeraServer.x86_64", BuildTarget.StandaloneLinux64, version);
        }

        /// <summary>Builds the Windows x64 Dedicated Server release with versioned <c>build-manifest.json</c>.</summary>
        /// <remarks>
        /// Pre: Windows Dedicated Server Build Support installed; optional CLI flags <c>-outputDir</c>, <c>-releaseVersion</c>.
        /// Post: writes <c>CosmimeraServer.exe</c> and <c>build-manifest.json</c>; exits 1 on failure in batchmode.
        /// Side effects: writes server artifacts; restores bundleVersion on exit.
        /// </remarks>
        [MenuItem("Cosmimera/Build/Release Dedicated Server (Windows x64)")]
        public static void BuildDedicatedServerWindows()
        {
            string[] args = Environment.GetCommandLineArgs();
            string outputDir = GetArg(args, "-outputDir")
                               ?? GetArg(args, "-customBuildPath")
                               ?? DefaultWindowsServerDir;
            string version = ResolveVersion(args);
            RunServerBuild(outputDir, "CosmimeraServer.exe", BuildTarget.StandaloneWindows64, version);
        }

        private static void RunClientBuild(
            string outputDir,
            string exeName,
            BuildTarget target,
            ScriptingImplementation backend,
            string version,
            bool buildBundles)
        {
            NamedBuildTarget namedTarget = NamedBuildTarget.Standalone;
            ScriptingImplementation prevBackend = PlayerSettings.GetScriptingBackend(namedTarget);
            string prevVersion = PlayerSettings.bundleVersion;
            int exitCode = 0;

            try
            {
                if (buildBundles)
                {
                    AssetBundleBuilder.BuildCoreShaderVariantCollection();
                    AssetBundleBuilder.BuildAll();
                }

                PlayerSettings.SetScriptingBackend(namedTarget, backend);
                PlayerSettings.bundleVersion = version;

                string resolvedDir = NormalizeOutputDir(outputDir, exeName);
                Directory.CreateDirectory(resolvedDir);
                string[] scenes = CollectEnabledScenes();

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = Path.Combine(resolvedDir, exeName),
                    target = target,
                    subtarget = (int)StandaloneBuildSubtarget.Player,
                    options = BuildOptions.None,
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    Debug.LogError($"[ReleaseBuild] Client ({target}/{backend}) failed: {report.summary.result} ({report.summary.totalErrors} errors)");
                    exitCode = 1;
                }
                else
                {
                    WriteManifest(resolvedDir, version, target.ToString(), "Player", backend.ToString(), scenes, exeName, report);
                    Debug.Log($"[ReleaseBuild] Client ({target}/{backend}) v{version} succeeded: {options.locationPathName} ({report.summary.totalSize} bytes)");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(namedTarget, prevBackend);
                PlayerSettings.bundleVersion = prevVersion;
            }

            if (exitCode != 0 && Application.isBatchMode)
            {
                EditorApplication.Exit(exitCode);
            }
        }

        private static void RunServerBuild(string outputDir, string exeName, BuildTarget target, string version)
        {
            string prevVersion = PlayerSettings.bundleVersion;
            int exitCode = 0;

            try
            {
                PlayerSettings.bundleVersion = version;
                string resolvedDir = NormalizeOutputDir(outputDir, exeName);
                BuildReport report = DedicatedServerBuild.BuildHeadlessTo(resolvedDir, exeName, target);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    Debug.LogError($"[ReleaseBuild] Server ({target}) failed: {report.summary.result} ({report.summary.totalErrors} errors)");
                    exitCode = 1;
                }
                else
                {
                    WriteManifest(resolvedDir, version, target.ToString(), "Server", "Server", new[] { FallbackScene }, exeName, report);
                    Debug.Log($"[ReleaseBuild] Server ({target}) v{version} succeeded: {Path.Combine(resolvedDir, exeName)} ({report.summary.totalSize} bytes)");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                exitCode = 1;
            }
            finally
            {
                PlayerSettings.bundleVersion = prevVersion;
            }

            if (exitCode != 0 && Application.isBatchMode)
            {
                EditorApplication.Exit(exitCode);
            }
        }

        private static void WriteManifest(
            string outputDir,
            string version,
            string platform,
            string subtarget,
            string backend,
            string[] scenes,
            string executable,
            BuildReport report)
        {
            var manifest = new BuildManifest
            {
                product = "COSMIMERA",
                version = version,
                platform = platform,
                subtarget = subtarget,
                backend = backend,
                unityVersion = Application.unityVersion,
                scenes = scenes,
                executable = executable,
                totalSizeBytes = report.summary.totalSize,
                totalErrors = report.summary.totalErrors,
                builtAtUtc = DateTime.UtcNow.ToString("O"),
            };

            string path = Path.Combine(outputDir, "build-manifest.json");
            File.WriteAllText(path, JsonUtility.ToJson(manifest, true) + "\n");
        }

        private static string[] CollectEnabledScenes()
        {
            var list = new List<string>();
            EditorBuildSettingsScene[] configured = EditorBuildSettings.scenes;
            for (int i = 0; i < configured.Length; i++)
            {
                if (configured[i].enabled && !string.IsNullOrEmpty(configured[i].path))
                {
                    list.Add(configured[i].path);
                }
            }

            if (list.Count == 0)
            {
                list.Add(FallbackScene);
            }

            return list.ToArray();
        }

        private static string NormalizeOutputDir(string outputDir, string exeName)
        {
            if (outputDir.EndsWith(exeName, StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(outputDir);
                return string.IsNullOrEmpty(parent) ? "." : parent;
            }

            return outputDir;
        }

        private static string ResolveVersion(string[] args)
        {
            string cli = GetArg(args, "-releaseVersion") ?? GetArg(args, "-buildVersion");
            if (!string.IsNullOrWhiteSpace(cli))
            {
                return cli.Trim().TrimStart('v', 'V');
            }

            string versionFile = Path.Combine(Directory.GetCurrentDirectory(), "VERSION");
            if (File.Exists(versionFile))
            {
                string text = File.ReadAllText(versionFile).Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }
            }

            return string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion) ? "0.1.0" : PlayerSettings.bundleVersion.Trim();
        }

        private static string GetArg(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
