using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace StitchPunk.Editor.Diagnostics
{
    // Builds the benchmark player with no Editor window:
    // Unity.exe -batchmode -quit -projectPath <repo> -executeMethod StitchPunk.Editor.Diagnostics.BenchmarkPlayerBuild.BuildFromCommandLine -benchmarkBuildFolder <folder>
    // The result is written beside the folder as build_result_<folder name>.txt, because a batch build has no console to read.
    public static class BenchmarkPlayerBuild
    {
        private const string BuildFolderArgument = "-benchmarkBuildFolder";
        private const string BenchmarkScenePath = "Assets/Scenes/Sandbox/_BigWorld.unity";

        public static void BuildFromCommandLine()
        {
            string buildFolder = ReadCommandLineValue(BuildFolderArgument);
            if (string.IsNullOrEmpty(buildFolder))
            {
                Debug.LogError("[BenchmarkPlayerBuild] " + BuildFolderArgument + " <folder> is required.");
                EditorApplication.Exit(2);
                return;
            }

            string trimmedFolder = buildFolder.TrimEnd('\\', '/');
            string resultPath = Path.Combine(
                Path.GetDirectoryName(trimmedFolder), "build_result_" + Path.GetFileName(trimmedFolder) + ".txt");
            File.WriteAllText(resultPath, "started " + DateTime.Now.ToString("HH:mm:ss"));
            try
            {
                BuildPlayerOptions buildOptions = new BuildPlayerOptions();
                buildOptions.scenes = new string[] { BenchmarkScenePath };
                buildOptions.locationPathName = Path.Combine(trimmedFolder, "StitchPunk.exe");
                buildOptions.target = BuildTarget.StandaloneWindows64;
                buildOptions.options = BuildOptions.Development;
                BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
                File.WriteAllText(resultPath, "result " + report.summary.result + " errors " + report.summary.totalErrors
                    + " seconds " + report.summary.totalTime.TotalSeconds.ToString("F0") + " finished " + DateTime.Now.ToString("HH:mm:ss"));
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception buildException)
            {
                File.WriteAllText(resultPath, "exception " + buildException);
                EditorApplication.Exit(1);
            }
        }

        private static string ReadCommandLineValue(string argumentName)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            for (int argumentIndex = 0; argumentIndex < arguments.Length - 1; argumentIndex++)
            {
                if (arguments[argumentIndex] == argumentName)
                {
                    return arguments[argumentIndex + 1];
                }
            }
            return null;
        }
    }
}
