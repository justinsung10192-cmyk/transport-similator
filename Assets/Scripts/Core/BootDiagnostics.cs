using System.Collections.Generic;
using UnityEngine;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 啟動診斷畫面：在場景載入前就掛上（RuntimeInitializeOnLoadMethod），
    /// 攔截所有 Error/Exception 並以 OnGUI 大字顯示啟動步驟與錯誤，
    /// 使用者進不去時可直接截圖回報，不必抓 logcat。
    /// 正常進主選單後自動隱藏（有錯誤則保留顯示）。
    /// </summary>
    public class BootDiagnostics : MonoBehaviour
    {
        static BootDiagnostics instance;
        static readonly List<string> Lines = new List<string>();
        static bool hasError;
        static bool ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (instance != null) return;
            var go = new GameObject("BootDiagnostics");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<BootDiagnostics>();
            Application.logMessageReceived += OnLog;
            Step("boot: platform=" + Application.platform
                 + " gpu=" + SystemInfo.graphicsDeviceType
                 + " " + SystemInfo.graphicsDeviceName
                 + " mem=" + SystemInfo.systemMemorySize + "MB"
                 + " unity=" + Application.unityVersion);
        }

        public static void Step(string message)
        {
            Lines.Add(message);
            if (Lines.Count > 14) Lines.RemoveAt(0);
            Debug.Log("[Boot] " + message);
        }

        public static void MarkReady()
        {
            if (ready) return;
            ready = true;
            Step("ready: main menu");
        }

        /// <summary>主選單已可見（含瘦身版等待地圖包、離線／失敗重試狀態）：
        /// 診斷遮罩退場，讓閘門訊息與重試鈕完整可見；真錯誤仍保留顯示。</summary>
        public static void MarkMenuVisible()
        {
            if (ready) return;
            ready = true;
            Step("ready: main menu visible");
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception
                && type != LogType.Assert) return;
            hasError = true;
            string line = "ERROR: " + condition;
            if (line.Length > 300) line = line.Substring(0, 300);
            Lines.Add(line);
            if (!string.IsNullOrEmpty(stackTrace))
            {
                string first = stackTrace.Split('\n')[0];
                if (first.Length > 200) first = first.Substring(0, 200);
                Lines.Add("  at " + first);
            }
            while (Lines.Count > 14) Lines.RemoveAt(0);
        }

        void OnGUI()
        {
            if (ready && !hasError) return;
            float w = Screen.width, h = Screen.height;
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var title = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(22, (int)(h * 0.045f)),
                fontStyle = FontStyle.Bold,
                wordWrap = true,
            };
            var body = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(15, (int)(h * 0.032f)),
                wordWrap = true,
            };
            GUI.Label(new Rect(24, 18, w - 48, h * 0.12f),
                hasError ? "啟動錯誤（請截圖回報）" : "高雄交通模擬器載入中…", title);
            GUI.Label(new Rect(24, h * 0.13f, w - 48, h * 0.84f),
                string.Join("\n", Lines.ToArray()), body);
        }
    }
}
