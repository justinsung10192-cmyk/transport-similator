namespace KaohsiungSim.Core
{
    /// <summary>
    /// APK 瘦身階段 4 前置（Docs/APK_SLIMMING.md）：舊高雄車站 GLB
    /// 移入 models 資料包後的來源決策。純邏輯、無 Unity 依賴，可獨立測試。
    ///
    /// 來源優先序：已下載 models 包 &gt; APK 內建 GLB &gt; 程序版帝冠舊站。
    /// 內建是否存在無法在 Android 同步探測（StreamingAssets 在 APK 內為
    /// jar 路徑，File.Exists 不適用），故以編譯期常數
    /// DataPackPaths.BuiltInOldStationModelIncluded 宣告；瘦身打包
    /// staging 排除 Models/ 前必須先把常數改 false 並重新匯出，
    /// pack 腳本應 assert 兩者一致（見 APK_SLIMMING 階段 4）。
    /// 常數忘改的失敗模式是「程序版與 GLB 重疊」（看得見），
    /// 不會是「舊站消失」（看不見），刻意 fail-visible。
    /// </summary>
    public enum OldStationSource
    {
        Downloaded,          // models 資料包已下載
        BuiltIn,             // APK 內建 GLB
        ProceduralFallback,  // 兩者皆無：程序版帝冠舊站
    }

    public static class ModelPackLogic
    {
        public static OldStationSource Decide(
            bool downloadedModelExists, bool builtInModelIncluded)
        {
            if (downloadedModelExists) return OldStationSource.Downloaded;
            if (builtInModelIncluded) return OldStationSource.BuiltIn;
            return OldStationSource.ProceduralFallback;
        }
    }

    /// <summary>
    /// 同一 session 內 GLB 載入與程序版建置的競態協調：
    /// MeshyOldStation 在 Start 快照「本 session 是否會載 GLB」，
    /// LandmarkBuilder 建 tile 時若快照已存在以快照為準，避免
    /// models 包在 session 中途裝好後兩邊判斷不一致
    /// （程序版已建 + GLB 又載入 = 重疊；或程序版略過 + GLB
    /// 本 session 不會載 = 舊站消失）。
    ///
    /// v67：首開 models 包在 session 中途裝好時，MeshyOldStation
    /// 輪詢偵測後呼叫 RefreshGlbExpected 把快照升級為有 GLB，
    /// 之後建的 tile 不再建程序版、GLB 同 session 出現，不必
    /// 重啟。升級僅在程序版尚未建入 tile 時允許；程序版已建
    /// 則維持原語意（GLB 下次啟動接手），永不重疊。GLB 載入
    /// 失敗時 RevertGlbExpected 退回程序版判斷，之後重建的
    /// tile 會補建程序版，舊站不消失。
    /// </summary>
    public static class ModelPackSession
    {
        /// <summary>MeshyOldStation.Start 快照；null = 尚未啟動。</summary>
        public static bool? GlbExpectedThisSession { get; private set; }

        /// <summary>程序版舊站是否已建入 tile mesh（建後不可移除）。</summary>
        public static bool ProceduralOldStationBuilt { get; private set; }

        /// <summary>GLB 是否已成功載入本 session。</summary>
        public static bool GlbLoadedThisSession { get; private set; }

        public static void SnapshotGlbExpected(
            bool downloadedModelExists, bool builtInModelIncluded)
        {
            GlbExpectedThisSession = ModelPackLogic.Decide(
                downloadedModelExists, builtInModelIncluded)
                != OldStationSource.ProceduralFallback;
        }

        /// <summary>LandmarkBuilder 用：true = 建程序版舊站。</summary>
        public static bool ShouldBuildProcedural(
            bool downloadedModelExists, bool builtInModelIncluded)
        {
            if (GlbExpectedThisSession.HasValue)
                return !GlbExpectedThisSession.Value;
            return ModelPackLogic.Decide(
                downloadedModelExists, builtInModelIncluded)
                == OldStationSource.ProceduralFallback;
        }

        public static void MarkProceduralBuilt()
        {
            ProceduralOldStationBuilt = true;
        }

        public static void MarkGlbLoaded()
        {
            GlbLoadedThisSession = true;
            GlbExpectedThisSession = true;
        }

        /// <summary>models 包 session 中途裝好後升級快照：
        /// 程序版尚未建入 tile 且來源決策有 GLB 時，把
        /// GlbExpectedThisSession 升為 true 並回傳 true
        /// （呼叫端應立即載入 GLB）；程序版已建或仍無 GLB
        /// 回傳 false，維持原判斷。</summary>
        public static bool RefreshGlbExpected(
            bool downloadedModelExists, bool builtInModelIncluded)
        {
            if (ProceduralOldStationBuilt) return false;
            if (GlbLoadedThisSession) return false;
            if (ModelPackLogic.Decide(
                    downloadedModelExists, builtInModelIncluded)
                == OldStationSource.ProceduralFallback)
                return false;
            GlbExpectedThisSession = true;
            return true;
        }

        /// <summary>GLB 載入失敗退回：快照改回無 GLB，之後
        /// 建/重建的 tile 補建程序版。GLB 已載入或程序版
        /// 已建時不動（無需退回）。</summary>
        public static void RevertGlbExpected()
        {
            if (GlbLoadedThisSession) return;
            if (ProceduralOldStationBuilt) return;
            GlbExpectedThisSession = false;
        }

        /// <summary>MeshyOldStation 載入前用：程序版已建則不載 GLB，
        /// 避免重疊（GLB 下次啟動、tile 重建時再接手）。</summary>
        public static bool ShouldLoadGlb(
            bool downloadedModelExists, bool builtInModelIncluded)
        {
            if (ProceduralOldStationBuilt) return false;
            return ModelPackLogic.Decide(
                downloadedModelExists, builtInModelIncluded)
                != OldStationSource.ProceduralFallback;
        }

        /// <summary>僅供獨立測試重置 session 狀態。</summary>
        public static void ResetForTest()
        {
            GlbExpectedThisSession = null;
            ProceduralOldStationBuilt = false;
            GlbLoadedThisSession = false;
        }
    }
}
