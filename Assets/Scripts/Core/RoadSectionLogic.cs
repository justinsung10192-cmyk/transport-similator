namespace KaohsiungSim.Core
{
    /// <summary>
    /// v69 台灣市區道路斷面配置（純邏輯，無 UnityEngine 依賴，
    /// 見 tools/road_section_test.py）。
    ///
    /// 背景：地圖資料的路寬多為依道路等級的估計值（primary 15m、
    /// secondary 12m、tertiary 10m、residential 7m，2026-12-15
    /// 全 tile 統計），非逐路實測。舊版標線不分寬度：主要路一律
    /// 雙黃線、寬度 >=13m 才在 ±寬/4 畫車道虛線，結果 15m 主幹道
    /// 的虛線落在車道中央、12m 次幹道沒有慢車道線、10m 路也畫
    /// 雙黃線，與台灣道路斷面（分隔島/快車道/慢車道/路緣）不符。
    ///
    /// 本邏輯依路寬推導斷面（台灣市區常見配置近似，誠實標註為
    /// 程序推導、非逐路查證）：
    /// - 寬 >=14m（主幹道）：中央分隔島 1.6m + 每向 2 快車道。
    /// - 寬 >=11m（次幹道）：雙黃中心線 + 每向 1 快車道 + 慢車道。
    /// - 寬 >=9m：雙黃中心線 + 每向 1 快車道 + 窄慢車道。
    /// - 寬 >=7m（巷道級）：白色中心虛線，不分快慢車道。
    /// - 更窄：不畫標線。
    /// 所有偏移皆為距道路中心線的距離（公尺，正值單側），
    /// 呼叫端對兩側鏡像繪製。車道中心偏移供輪跡磨耗帶與
    /// 路口方向箭頭定位，與 NPC 車道偏移（TrafficManager
    /// Lane 1.9/3.1m）相容：分隔島半寬 0.8m，內側車道中心
    /// 約 2.35m，車身不壓島。
    /// </summary>
    public static class RoadSectionLogic
    {
        public sealed class Section
        {
            public bool HasMedian;
            public float MedianHalfWidth;     // 分隔島半寬（HasMedian 時）
            public bool DoubleYellow;         // 無分隔島時的雙黃中心線
            public bool CenterDash;           // 白色中心虛線（窄路）
            public float[] LaneDividerOffsets; // 同向車道分隔虛線偏移（單側）
            public float SlowLaneLineOffset;  // 快慢車道分隔實線偏移，0=無
            public float SlowLaneCenterOffset; // 慢車道中心偏移，0=無（機車/磨耗帶定位）
            public float EdgeLineOffset;      // 路緣邊線偏移，0=無
            public float[] LaneCenterOffsets; // 每向各車道中心偏移（單側）
        }

        public static Section For(float widthM, bool isMajor)
        {
            var s = new Section
            {
                LaneDividerOffsets = new float[0],
                LaneCenterOffsets = new float[0],
            };
            if (widthM < 7f) return s;
            float half = widthM * 0.5f;
            s.EdgeLineOffset = half - 0.35f;

            if (isMajor && widthM >= 14f)
            {
                // 主幹道：分隔島 1.6m + 每向 2 車道，剩餘為路肩
                s.HasMedian = true;
                s.MedianHalfWidth = 0.8f;
                float laneW = (half - 0.8f - 0.5f) / 2f; // 路肩 0.5m
                s.LaneDividerOffsets = new[] { 0.8f + laneW };
                s.LaneCenterOffsets = new[]
                {
                    0.8f + laneW * 0.5f,
                    0.8f + laneW * 1.5f,
                };
            }
            else if (isMajor && widthM >= 9f)
            {
                // 次幹道/三級路：雙黃線 + 1 快車道 + 慢車道
                s.DoubleYellow = true;
                float slowW = widthM >= 11f ? 2.1f : 1.5f;
                float fastW = half - 0.3f - slowW - 0.2f;
                s.SlowLaneLineOffset = 0.3f + fastW;
                s.SlowLaneCenterOffset = s.SlowLaneLineOffset + slowW * 0.5f;
                s.LaneCenterOffsets = new[] { 0.3f + fastW * 0.5f };
            }
            else
            {
                // 窄路（residential 等）：中心虛線，單車道/向
                s.CenterDash = true;
                s.LaneCenterOffsets = new[] { half * 0.5f };
            }
            return s;
        }

        /// <summary>
        /// NPC 車道偏移（距中心線，單側正值）：汽車走內側快車道
        /// 中心、機車走慢車道中心（無慢車道時退外側車道中心，
        /// 與汽車分道）。供 v72 車流
        /// 依路段路寬取車道，與標線同源，避免車壓線/壓分隔島。
        /// 現行 TrafficManager path 無路寬資料，仍用固定近似值，
        /// 待 path 帶路寬後改呼叫本函式。
        /// </summary>
        public static float NpcLaneOffset(float widthM, bool isMajor, bool scooter)
        {
            Section s = For(widthM, isMajor);
            if (scooter && s.SlowLaneCenterOffset > 0f)
                return s.SlowLaneCenterOffset;
            if (s.LaneCenterOffsets.Length > 0)
                return scooter
                    ? s.LaneCenterOffsets[s.LaneCenterOffsets.Length - 1]
                    : s.LaneCenterOffsets[0];
            return 1.9f; // 窄路退回舊固定近似
        }

        /// <summary>
        /// 分隔島兩端退縮量：路口處分隔島應中斷讓橫交車流與
        /// 斑馬線通過。退縮取橫交道路半寬量級的固定近似 7m，
        /// 段長不足退縮兩倍加最小島長 8m 時不畫（回傳 false）。
        /// </summary>
        public static bool MedianTrim(float segmentLengthM, out float trimM)
        {
            trimM = 7f;
            return segmentLengthM >= trimM * 2f + 8f;
        }
    }
}
