using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.Platform
{
    /// <summary>
    /// 平台抽象：Android（先行）/ iOS（需 Mac+TestFlight）/ PC Steam（需開發者帳號）。
    /// 路徑差異收斂在此層；StreamingAssets 讀取一律走 Core.StreamingData
    /// （Android 為 jar 路徑，必須 UnityWebRequest）。
    /// </summary>
    public static class PlatformService
    {
        public static bool IsMobile { get { return Application.isMobilePlatform; } }
        public static bool IsAndroid
        {
            get { return Application.platform == RuntimePlatform.Android; }
        }
        /// <summary>未來 Addressables 預下載資料包存放處（分區包、可清除、離線）。</summary>
        public static string DataPackDir
        {
            get { return Application.persistentDataPath + "/datapacks"; }
        }
        public static string StreamingUrl(string relativePath)
        {
            return StreamingData.UrlFor(relativePath);
        }
    }
}
