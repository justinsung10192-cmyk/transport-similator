using System;
using System.IO;
using System.Reflection;
using KaohsiungSim.App;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KaohsiungSim.Editor
{
    /// <summary>
    /// 專案自動設定（授權啟用後執行一次，batchmode 亦可）：
    /// 1. Active Input Handling = Both（InputSystem 鍵盤 + uGUI 觸控同時可用）
    /// 2. URP 資產建立與指定（反射呼叫，避免編譯期綁死 URP API 版本；
    ///    失敗時遊戲自動退回內建管線材質，不會洋紅）
    /// 3. 主場景自動組裝（只需 GameRoot，其餘全程式生成）並加入 Build Settings
    /// 4. Android PlayerSettings（IL2CPP/ARM64/最低 API 24）
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("KaohsiungSim/Setup Project (Input + URP + Scene)")]
        public static void SetupAll()
        {
            SetActiveInputHandlingNew();
            DisableUrpUseBuiltInRp();
            EnsureShaderMaterials();
            CreateMainScene();
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] 完成：Input=Both, URP 嘗試設定, 主場景 " + ScenePath);
        }

        /// <summary>batchmode 入口：-executeMethod KaohsiungSim.Editor.ProjectSetup.SetupAllBatch</summary>
        public static void SetupAllBatch()
        {
            try
            {
                SetupAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[Setup] 失敗: " + e);
                EditorApplication.Exit(1);
            }
        }

        static void SetActiveInputHandlingNew()
        {
            // ProjectSettings.asset 的 activeInputHandler: 0=Old, 1=New, 2=Both
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(
                "ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogWarning("[Setup] 找不到 ProjectSettings.asset，請手動設定 Active Input Handling=Both");
                return;
            }
            UnityEngine.Object projectSettings = assets[0];
            var serialized = new SerializedObject(projectSettings);
            SerializedProperty prop = serialized.FindProperty("activeInputHandler");
            if (prop != null)
            {
                prop.intValue = 1; // New only: Both is not supported on Android
                serialized.ApplyModifiedProperties();
                Debug.Log("[Setup] activeInputHandler=1 (New/InputSystem)");
            }
            else
            {
                Debug.LogWarning("[Setup] 找不到 activeInputHandler，請手動在 "
                    + "Project Settings > Player > Active Input Handling 選 Both");
            }
        }

        static void SetupUrp()
        {
            try
            {
                const string dir = "Assets/Settings";
                if (!AssetDatabase.IsValidFolder(dir))
                    AssetDatabase.CreateFolder("Assets", "Settings");
                string rendererPath = dir + "/UniversalRendererData.asset";
                string pipelinePath = dir + "/UniversalRenderPipelineAsset.asset";

                Type rendererDataType = FindType(
                    "UnityEngine.Rendering.Universal.UniversalRendererData");
                Type pipelineAssetType = FindType(
                    "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset");
                if (rendererDataType == null || pipelineAssetType == null)
                {
                    Debug.LogWarning("[Setup] 找不到 URP 型別（套件未匯入？），"
                        + "遊戲將以內建管線材質運行");
                    return;
                }

                ScriptableObject rendererData =
                    AssetDatabase.LoadAssetAtPath(rendererPath, rendererDataType)
                        as ScriptableObject;
                if (rendererData == null)
                {
                    rendererData = ScriptableObject.CreateInstance(rendererDataType);
                    AssetDatabase.CreateAsset(rendererData, rendererPath);
                }

                ScriptableObject pipelineAsset =
                    AssetDatabase.LoadAssetAtPath(pipelinePath, pipelineAssetType)
                        as ScriptableObject;
                if (pipelineAsset == null)
                {
                    // UniversalRenderPipelineAsset.Create(UniversalRendererData)（URP 官方工廠方法）
                    MethodInfo create = pipelineAssetType.GetMethod("Create",
                        BindingFlags.Public | BindingFlags.Static,
                        null, new[] { rendererDataType }, null);
                    if (create != null)
                    {
                        pipelineAsset = create.Invoke(null, new object[] { rendererData })
                            as ScriptableObject;
                    }
                    if (pipelineAsset == null)
                    {
                        pipelineAsset = ScriptableObject.CreateInstance(pipelineAssetType);
                        var so = new SerializedObject(pipelineAsset);
                        SerializedProperty list = so.FindProperty("m_RendererDataList");
                        if (list != null && list.isArray)
                        {
                            list.arraySize = 1;
                            list.GetArrayElementAtIndex(0).objectReferenceValue = rendererData;
                            so.ApplyModifiedPropertiesWithoutUndo();
                        }
                    }
                    AssetDatabase.CreateAsset(pipelineAsset, pipelinePath);
                }

                // GraphicsSettings.defaultRenderPipeline（舊版名 renderPipelineAsset，反射相容）
                Type graphicsSettings = typeof(UnityEngine.Rendering.GraphicsSettings);
                PropertyInfo prop = graphicsSettings.GetProperty("defaultRenderPipeline")
                    ?? graphicsSettings.GetProperty("renderPipelineAsset");
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(null, pipelineAsset, null);
                    Debug.Log("[Setup] URP 已指定為預設管線: " + pipelinePath);
                }
                else
                {
                    Debug.LogWarning("[Setup] 無法以反射指定 URP，請手動在 "
                        + "Project Settings > Graphics 指定 " + pipelinePath);
                }
                EditorUtility.SetDirty(pipelineAsset);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Setup] URP 設定失敗（遊戲退回內建管線）: " + e.Message);
            }
        }

        /// <summary>v8 降級：關閉 URP 改用內建 RP，保證安卓/模擬器啟動
        /// （URP shader variant 與 GameActivity/AppCompat 皆為啟動失敗嫌疑）。</summary>
        static void DisableUrpUseBuiltInRp()
        {
            try
            {
                Type graphicsSettings = typeof(UnityEngine.Rendering.GraphicsSettings);
                PropertyInfo prop = graphicsSettings.GetProperty("defaultRenderPipeline")
                    ?? graphicsSettings.GetProperty("renderPipelineAsset");
                if (prop != null && prop.CanWrite)
                {
                    prop.SetValue(null, null, null);
                    Debug.Log("[Setup] Built-in RP (URP disabled for Android compatibility)");
                }
            }
            catch (Exception e) { Debug.LogWarning("[Setup] disable URP failed: " + e.Message); }
        }

        /// <summary>
        /// 建立 Resources/SimLit、SimUnlit 材質資產引用 URP shader，
        /// 並加入 Always Included Shaders，避免 stripEngineCode 剝離後
        /// Shader.Find 回 null（曾造成啟動例外、畫面空白）。
        /// </summary>
        static void EnsureShaderMaterials()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            // v8: 不再建立 URP 材質（無 URP 管線時 Lit 變體爆炸 36GB）
            EnsureMaterial("Assets/Resources/SimStandard.mat", "Standard", "Standard");
            EnsureMaterial("Assets/Resources/SimUnlitColor.mat", "Unlit/Color", "Unlit/Color");
            // 不加 Always Included Shaders：URP Lit 全變體編譯成本極高，
            // Resources 材質引用已足以保留 shader 不被剝離。
            Debug.Log("[Setup] shader 材質已確保");
        }

        static void EnsureMaterial(string path, string shaderName, string fallback)
        {
            Shader shader = Shader.Find(shaderName) ?? Shader.Find(fallback);
            if (shader == null)
            {
                Debug.LogWarning("[Setup] 找不到 shader " + shaderName);
                return;
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }
        }

        static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null) return type;
            }
            return null;
        }

        [MenuItem("KaohsiungSim/Create Main Scene")]
        public static void CreateMainScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Scene scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("GameRoot");
            root.AddComponent<GameRoot>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
            };
            Debug.Log("[Setup] 主場景已建立並加入 Build Settings: " + ScenePath);
        }

        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "KaohsiungSim";
            PlayerSettings.productName = "高雄交通模擬器";
            // 套件名為雛形佔位，正式上架前需改為自有網域反寫
            PlayerSettings.SetApplicationIdentifier(
                BuildTargetGroup.Android, "com.kaohsiungsim.app");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            // target 34：相容雷電模擬器 Android 9/12/14（36 過新）
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.SetScriptingBackend(
                BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            // v66 瘦身正式包只出 arm64（手機實機）；未設環境變數時維持
            // universal（真機 arm64 + 雷電等模擬器 x86_64）供本機相容測試。
            bool arm64Only = Environment.GetEnvironmentVariable(
                "KSIM_ANDROID_ARM64_ONLY") == "1";
            PlayerSettings.Android.targetArchitectures = arm64Only
                ? AndroidArchitecture.ARM64
                : AndroidArchitecture.ARM64 | AndroidArchitecture.X86_64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            // 強制 OpenGLES3：Vulkan 在雷電等模擬器與部分手機驅動易黑畫面/閃退
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            // v8 最大相容：UnityPlayerActivity（非 GameActivity/AppCompat/AndroidX）、
            // 關 Swappy、關剝離。手動打包漏 AGP 生成的 R 類別曾使 GameActivity 版啟動即崩。
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.optimizedFramePacing = false;
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.SetManagedStrippingLevel(
                BuildTargetGroup.Android, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.buildAppBundle = false; // 直接安裝 APK
        }
    }
}
