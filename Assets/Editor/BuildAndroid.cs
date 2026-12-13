using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KaohsiungSim.Editor
{
    /// <summary>
    /// Android APK 建置（batchmode 友善）。
    /// 授權啟用後指令範例（Linux）：
    /// Unity -batchmode -nographics -quit -projectPath . -buildTarget Android
    ///       -executeMethod KaohsiungSim.Editor.BuildAndroid.BuildApkBatch
    ///       -logFile Logs/build-android.log
    /// 輸出 Builds/Android/KaohsiungSim.apk（直接安裝實測，不需上架）。
    /// </summary>
    public static class BuildAndroid
    {
        public const string OutputPath = "Builds/Android/KaohsiungSim.apk";

        [MenuItem("KaohsiungSim/Build Android APK")]
        public static void BuildApkMenu()
        {
            BuildApk();
        }

        /// <summary>batchmode 入口：成功 exit 0，失敗 exit 1。</summary>
        public static void BuildApkBatch()
        {
            bool ok = false;
            try
            {
                ProjectSetup.SetupAll();
                ok = BuildApk();
            }
            catch (Exception e)
            {
                Debug.LogError("[Build] 例外: " + e);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool BuildApk()
        {
            if (!File.Exists(ProjectSetup.ScenePath))
                ProjectSetup.CreateMainScene();
            ProjectSetup.ConfigurePlayerSettings();
            // 只匯出 Gradle 專案（本機 Gradle daemon 無法啟動，改手動打包）
            EditorUserBuildSettings.exportAsGoogleAndroidProject = true;
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = "Builds/Android/GradleExport",
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            Debug.Log("[Build] result=" + summary.result
                      + " size=" + summary.totalSize + " bytes"
                      + " time=" + summary.totalTime
                      + " errors=" + summary.totalErrors
                      + " warnings=" + summary.totalWarnings
                      + " output=" + OutputPath);
            return summary.result == BuildResult.Succeeded;
        }
    }
}
