using System;
using System.Collections.Generic;
using KaohsiungSim.Core;

namespace KaohsiungSim.Content
{
    /// <summary>內容包種類：城市地圖、路線、載具、音檔、道具。DLC 以包為單位販售/更新。</summary>
    public enum ContentPackKind { CityMap, Route, Vehicle, Audio, Props, Core }

    /// <summary>
    /// 內容包 manifest（商業架構核心，2026-12-14）。
    /// 每個城市/路線/載具都是一個獨立包：可增量下載、可單獨更新、可設付費牆。
    /// 本體只含 Core 包 + 預設城市；其餘走資料包下載（見 Docs/COMMERCIAL_ARCHITECTURE.md）。
    /// </summary>
    public sealed class ContentPack
    {
        public string Id;                 // 例 kaohsiung.base / kaohsiung.bus83 / kaohsiung.mrt-red
        public string DisplayName;        // 例 高雄市區 / 公車83 / 捷運紅線
        public ContentPackKind Kind;
        public int Version;               // 包版本，遞增；增量更新只下 version 變大的包
        public long SizeBytes;
        public string Sha256;
        public string DownloadUrl;        // 空 = 內建包
        public bool BuiltIn;
        public bool Paid;                 // DLC 付費牆（商店驗證在 Platform 層）
        public string[] Dependencies;     // 依賴包 id，例 路線包依賴城市包
        public int MinAppVersionCode;     // 需要的最低程式版

        public static ContentPack FromJson(JsonValue v)
        {
            var p = new ContentPack();
            p.Id = v.GetString("id");
            p.DisplayName = v.GetString("displayName", p.Id);
            string kind = v.GetString("kind", "Core");
            ContentPackKind k;
            p.Kind = Enum.TryParse(kind, true, out k) ? k : ContentPackKind.Core;
            p.Version = (int)v.GetNumber("version", 1);
            p.SizeBytes = (long)v.GetNumber("sizeBytes", 0);
            p.Sha256 = v.GetString("sha256", "");
            p.DownloadUrl = v.GetString("downloadUrl", "");
            var b = v.Get("builtIn"); p.BuiltIn = b != null && b.Type == JsonValue.Kind.Bool && b.Bool;
            var paid = v.Get("paid"); p.Paid = paid != null && paid.Type == JsonValue.Kind.Bool && paid.Bool;
            p.MinAppVersionCode = (int)v.GetNumber("minAppVersionCode", 0);
            var deps = v.Get("dependencies");
            var list = new List<string>();
            if (deps != null && deps.Type == JsonValue.Kind.Array && deps.Items != null)
                foreach (var d in deps.Items) if (d.Type == JsonValue.Kind.String) list.Add(d.Str);
            p.Dependencies = list.ToArray();
            return p;
        }
    }

    /// <summary>品質分級：同一資產保留多級，依裝置/設定切換，保留提升品質空間。</summary>
    public enum QualityTier { Low = 0, Medium = 1, High = 2, Ultra = 3 }

    /// <summary>
    /// 資產條目：AI 模型（Meshy/Tripo/Gemini 生成）與程序生成資產的統一註冊格式。
    /// 減面/LOD 在管線端完成（tools/asset_pipeline），執行時只依 tier 選檔。
    /// </summary>
    public sealed class AssetEntry
    {
        public string Id;                 // 例 landmark.old-station
        public string Category;           // landmark / building-template / prop / vehicle / npc
        public string Source;             // procedural / meshy / tripo / gemini / handcrafted
        public string License;            // 例 CC BY 4.0（需標註）/ commercial / internal
        public string[] LodFiles;         // index = QualityTier，缺級取最近可用級（先低後高）
        public int[] LodTriangles;
        public float ScaleMeters;         // 真實尺寸正規化（管線端對齊）
        /// <summary>
        /// 規劃實例數（v47）：模板型資產（建築/道具）在載入範圍內的
        /// 預估/上界實例數，效能預算總量以 面數×實例數 計；單資產上限
        /// 仍以單一實例面數判定。預設 1（一般單一資產）；0 = 僅型錄
        /// 註冊、不佔預算（例：立面變體的幾何已計入聚合條目，避免重複計）；
        /// 負數為無效資料，預算守門 fail-closed。
        /// </summary>
        public int InstanceCount = 1;
        /// <summary>
        /// 每品質級規劃實例數（v48，index = QualityTier）：明細密度
        /// 依 tier 縮放的模板型資產用（例：建築屋頂明細 Low 少放）。
        /// null = 各級都用 InstanceCount；陣列較短時取最後一值
        /// （最近低級，與 LOD 檔 fallback 同哲學）；任一值負數為
        /// 無效資料，預算守門 fail-closed。
        /// </summary>
        public int[] LodInstanceCounts;
        public double Lat, Lon;           // 地標定位（非地標為 0）

        /// <summary>該品質級的規劃實例數（見 LodInstanceCounts）。</summary>
        public int InstancesForTier(QualityTier tier)
        {
            if (LodInstanceCounts == null || LodInstanceCounts.Length == 0)
                return InstanceCount;
            int i = Math.Max(0,
                Math.Min((int)tier, LodInstanceCounts.Length - 1));
            return LodInstanceCounts[i];
        }

        /// <summary>
        /// 實際採用的 LOD 級（-1 = 無任何檔案）。先往低級找（省效能），
        /// 低級全缺才往高級找——只有 Ultra 檔的資產在 Low 裝置上
        /// 也能顯示，而不是消失（v43 修正舊版只往低找的缺口）。
        /// </summary>
        public int ResolvedTier(QualityTier tier)
        {
            if (LodFiles == null || LodFiles.Length == 0) return -1;
            int want = Math.Max(0, Math.Min((int)tier, LodFiles.Length - 1));
            for (int i = want; i >= 0; i--)
                if (!string.IsNullOrEmpty(LodFiles[i])) return i;
            for (int i = want + 1; i < LodFiles.Length; i++)
                if (!string.IsNullOrEmpty(LodFiles[i])) return i;
            return -1;
        }

        public string FileForTier(QualityTier tier)
        {
            int i = ResolvedTier(tier);
            return i >= 0 ? LodFiles[i] : null;
        }

        /// <summary>採用級的面數（效能預算守門用）；未知回 -1。</summary>
        public int TrianglesForTier(QualityTier tier)
        {
            int i = ResolvedTier(tier);
            if (i < 0 || LodTriangles == null || i >= LodTriangles.Length) return -1;
            return LodTriangles[i];
        }
    }
}
