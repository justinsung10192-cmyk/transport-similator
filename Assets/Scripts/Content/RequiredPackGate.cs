namespace KaohsiungSim.Content
{
    /// <summary>
    /// 必要資料包就緒閘門（APK 瘦身階段 2 前置，Docs/APK_SLIMMING.md）：
    /// 地圖磚移出 APK 後，首次啟動若無內建地圖、資料包又未下載完成，
    /// 不得進無地圖駕駛。純邏輯、無 Unity 依賴，可獨立測試。
    /// 有可用地圖（內建或已下載任一）永遠放行，背景更新不阻塞遊玩。
    /// </summary>
    public enum RequiredPackGateState
    {
        Ready,          // 有可用地圖，放行
        Downloading,    // 無地圖、檢查/下載進行中，等待
        BlockedOffline, // 無地圖且檢查失敗（離線/端點不可達），可重試
        BlockedFailed,  // 無地圖且下載/驗證/安裝失敗，可重試
    }

    public static class RequiredPackGate
    {
        public static RequiredPackGateState Evaluate(
            bool hasUsableMap, bool checkFinished, bool checkFailed,
            bool downloadFailed)
        {
            if (hasUsableMap) return RequiredPackGateState.Ready;
            if (!checkFinished) return RequiredPackGateState.Downloading;
            if (downloadFailed) return RequiredPackGateState.BlockedFailed;
            if (checkFailed) return RequiredPackGateState.BlockedOffline;
            // 檢查完成、無失敗、卻仍無地圖（例如遠端未提供 map 包）：
            // 視為失敗阻塞並允許重試，絕不放行無地圖駕駛（fail-closed）。
            return RequiredPackGateState.BlockedFailed;
        }

        public static bool CanDrive(RequiredPackGateState state)
        {
            return state == RequiredPackGateState.Ready;
        }

        public static string Message(RequiredPackGateState state)
        {
            switch (state)
            {
                case RequiredPackGateState.Ready:
                    return "地圖資料就緒";
                case RequiredPackGateState.Downloading:
                    return "首次啟動需下載地圖資料包，下載完成後即可出發…";
                case RequiredPackGateState.BlockedOffline:
                    return "尚無地圖資料且無法連線下載，請檢查網路後重試";
                default:
                    return "地圖資料包下載失敗，請檢查網路與儲存空間後重試";
            }
        }
    }
}
