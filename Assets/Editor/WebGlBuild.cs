using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PinballRoguelite.Editor
{
    public static class WebGlBuild
    {
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private const string OutputFolder = "Builds/WebGL";

        [MenuItem("Pinball Roguelite/Build WebGL For GitHub Pages")]
        public static void BuildGithubPages()
        {
            ValidateWebGlBuildSupport();

            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputFolder));
            if (Directory.Exists(outputPath) && Directory.GetFileSystemEntries(outputPath).Length > 0)
                throw new InvalidOperationException($"WebGL output already exists: {outputPath}. Clear only this publish folder before creating a fresh build.");

            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            BuildReport report;
            var target = NamedBuildTarget.WebGL;
            var previousGeneration = PlayerSettings.GetIl2CppCodeGeneration(target);
            var previousSplash = PlayerSettings.SplashScreen.show;
#if UNITY_WEBGL
            var previousOptimization = UnityEditor.WebGL.UserBuildSettings.codeOptimization;
#endif
            try
            {
                // Pages cannot set custom Content-Encoding headers for Unity's precompressed files.
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
                PlayerSettings.WebGL.decompressionFallback = true;
                PlayerSettings.WebGL.dataCaching = true;
                PlayerSettings.WebGL.nameFilesAsHashes = true;
                PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
#if UNITY_WEBGL
                UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;
#endif
                // The web template already shows loading progress. Enter Main immediately after it.
                PlayerSettings.SplashScreen.show = false;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { MainScenePath },
                    locationPathName = outputPath,
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None
                });
            }
            finally
            {
                PlayerSettings.SplashScreen.show = previousSplash;
                PlayerSettings.SetIl2CppCodeGeneration(target, previousGeneration);
#if UNITY_WEBGL
                UnityEditor.WebGL.UserBuildSettings.codeOptimization = previousOptimization;
#endif
            }
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"WebGL build failed: {report.summary.result}. Review the Unity build log for details.");

            // A build profile can silently override the compression settings.
            string build = Path.Combine(outputPath, "Build");
            foreach (string pattern in new[] { "*.data.unityweb", "*.wasm.unityweb" })
                if (Directory.GetFiles(build, pattern).Length != 1)
                    throw new BuildFailedException($"Expected compressed {pattern} in {build}. Check the active WebGL profile.");

            ConfigurePlayerCache(outputPath);
            File.WriteAllText(Path.Combine(outputPath, ".nojekyll"), string.Empty);
            Debug.Log($"PINBALL WEBGL BUILD PASS: {outputPath} ({report.summary.totalSize} bytes)");
        }

        // Only content-addressed player files are safe to reuse without a network check.
        private static void ConfigurePlayerCache(string outputPath)
        {
            string index = Path.Combine(outputPath, "index.html");
            string html = File.ReadAllText(index);
            const string marker = "var config = {";
            const string policy = @"cacheControl: (url) => /\/[a-f0-9]{32}\.(data|wasm|framework\.js)\.unityweb$/.test(url) ? ""immutable"" : ""must-revalidate"",";
            if (!html.Contains(marker) || html.Contains("cacheControl:"))
                throw new InvalidOperationException("WebGL template changed. Verify the Unity cache policy before publishing.");

            File.WriteAllText(index, html.Replace(marker, marker + "\n        " + policy));
        }

        public static void ValidateWebGlBuildSupport()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new BuildFailedException("Unity Web Build Support is not installed for this editor. In Unity Hub, add the WebGL Build Support module for Unity 6000.3.27f2, then run this build again.");
        }
    }
}
