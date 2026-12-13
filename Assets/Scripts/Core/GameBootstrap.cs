using UnityEngine;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 平台偵測與畫質分級。品質至上但守住裝置上限（成本管理）：
    /// 分級決定地圖串流半徑、陰影與幀率，見 MapStreamingManager / App.GameRoot 使用處。
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public enum QualityTier { MobileSafe, MobileHigh, Desktop }

        public static QualityTier Tier { get; private set; }
        static bool initialized;

        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            Tier = Application.isMobilePlatform
                ? (SystemInfo.systemMemorySize >= 6000 ? QualityTier.MobileHigh : QualityTier.MobileSafe)
                : QualityTier.Desktop;
            QualitySettings.vSyncCount = 0; // 避免部分裝置/模擬器 vsync 等待造成畫面凍結
            Application.targetFrameRate = Application.isMobilePlatform ? 60 : -1;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Application.runInBackground = true;
            Debug.Log("[Bootstrap] platform=" + Application.platform + " tier=" + Tier
                      + " mem=" + SystemInfo.systemMemorySize + "MB gpu=" + SystemInfo.graphicsDeviceName);
        }

        /// <summary>地圖串流半徑（500m 分塊數）：Safe=2（5x5）、High/Desktop=3（7x7）。</summary>
        public static int StreamRadiusTiles
        {
            get { return Tier == QualityTier.MobileSafe ? 2 : 3; }
        }

        void Awake() { Initialize(); }
    }
}
