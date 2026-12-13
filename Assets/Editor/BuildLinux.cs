using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KaohsiungSim.Editor
{
    /// <summary>
    /// Linux standalone player（本機 Xvfb 軟體渲染自測用，Mono 後端免 IL2CPP 編譯）。
    /// Unity -batchmode -nographics -quit -projectPath . -buildTarget StandaloneLinux64
    ///       -executeMethod KaohsiungSim.Editor.BuildLinux.BuildBatch
    /// </summary>
    public static class BuildLinux
    {
        public static void BuildBatch()
        {
            bool ok = false;
            try
            {
                ProjectSetup.SetupAll();
                if (Environment.GetEnvironmentVariable("KSIM_BUILTIN") == "1")
                {
                    // 本機 llvmpipe 軟體渲染跑 URP 首幀極慢/卡住，自測改內建管線驗證邏輯與畫面
                    UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = null;
                    // URP 材質會拉入 Lit 全變體編譯，內建管線自測先移除
                    AssetDatabase.DeleteAsset("Assets/Resources/SimLit.mat");
                    AssetDatabase.DeleteAsset("Assets/Resources/SimUnlit.mat");
                    Debug.Log("[BuildLinux] KSIM_BUILTIN=1 內建管線自測");
                }
                PlayerSettings.SetScriptingBackend(
                    BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
                Directory.CreateDirectory("Builds/Linux");
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ProjectSetup.ScenePath },
                    locationPathName = "Builds/Linux/KaohsiungSim.x86_64",
                    target = BuildTarget.StandaloneLinux64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                Debug.Log("[BuildLinux] result=" + report.summary.result
                          + " size=" + report.summary.totalSize
                          + " errors=" + report.summary.totalErrors);
                ok = report.summary.result == BuildResult.Succeeded;
            }
            catch (Exception e)
            {
                Debug.LogError("[BuildLinux] 例外: " + e);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
