using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using KaohsiungSim.Core;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 內容註冊中心：統一管理內容包與資產，增量更新與 DLC 的單一入口。
    /// 載入優先序：persistentDataPath/ContentPacks（已下載包）> StreamingAssets（內建）。
    /// 與既有 UpdateChecker（APK 程式更新）分工：程式更新走 APK，內容更新走本模組。
    /// </summary>
    public static class ContentRegistry
    {
        static readonly Dictionary<string, ContentPack> Packs = new Dictionary<string, ContentPack>();
        static readonly Dictionary<string, AssetEntry> Assets = new Dictionary<string, AssetEntry>();
        public static QualityTier CurrentTier = QualityTier.Medium;

        public static string DownloadedRoot
        {
            get
            {
                // 與 Core.DataPackPaths 同紀律：KSIM_PERSISTENT_DIR 僅供本機自測覆寫
                string env = Environment.GetEnvironmentVariable("KSIM_PERSISTENT_DIR");
                if (!string.IsNullOrEmpty(env))
                    return Path.Combine(env, "ContentPacks");
                return Path.Combine(Application.persistentDataPath, "ContentPacks");
            }
        }

        public static void RegisterPack(ContentPack p)
        {
            if (p == null || string.IsNullOrEmpty(p.Id)) return;
            ContentPack old;
            if (!Packs.TryGetValue(p.Id, out old) || p.Version >= old.Version) Packs[p.Id] = p;
        }

        public static void RegisterAsset(AssetEntry a)
        {
            if (a != null && !string.IsNullOrEmpty(a.Id)) Assets[a.Id] = a;
        }

        public static ContentPack GetPack(string id)
        { ContentPack p; return Packs.TryGetValue(id, out p) ? p : null; }

        public static AssetEntry GetAsset(string id)
        { AssetEntry a; return Assets.TryGetValue(id, out a) ? a : null; }

        public static IEnumerable<ContentPack> AllPacks { get { return Packs.Values; } }
        public static IEnumerable<AssetEntry> AllAssets { get { return Assets.Values; } }

        /// <summary>
        /// 效能預算守門（v46）：以 CurrentTier 預算評估已註冊資產，
        /// 超支/未知面數逐筆 log 警告並回傳報告（呼叫端可據 SuggestedTier
        /// 降級）。尚無註冊資產時回傳通過，不誤報。
        /// </summary>
        public static PerformanceBudget.Report EvaluateBudget()
        {
            var report = PerformanceBudget.Evaluate(
                Assets.Values, CurrentTier, null);
            if (!report.WithinBudget)
            {
                foreach (string v in report.Violations)
                    Debug.LogWarning("[Content] budget " + CurrentTier + ": " + v);
                Debug.LogWarning("[Content] budget total=" + report.TotalTriangles
                    + " suggestedTier=" + report.SuggestedTier);
            }
            return report;
        }

        /// <summary>
        /// 比對遠端 catalog，回傳需要下載/更新的包（依賴在前，確定性順序）。
        /// 規劃邏輯在純邏輯 ContentPlanner（可獨立測試）；此處只供應本機已安裝版本。
        /// 無 entitlements 時付費包一律 BLOCKED，不排下載（v43 行為修正：
        /// 舊版未驗權益就把付費 DLC 排入下載）。
        /// </summary>
        public static List<ContentPack> PlanUpdate(IEnumerable<ContentPack> remoteCatalog, int appVersionCode)
        {
            return PlanUpdate(remoteCatalog, appVersionCode, null, null);
        }

        public static List<ContentPack> PlanUpdate(
            IEnumerable<ContentPack> remoteCatalog, int appVersionCode,
            ICollection<string> entitlements, List<string> decisions)
        {
            var registered = new Dictionary<string, int>();
            foreach (var kv in Packs) registered[kv.Key] = kv.Value.Version;
            // 已下載 DLC 的版本在 ContentPacks/installed.json（v45）：
            // 不併入的話每次啟動都會重下已安裝的 DLC。
            var installed = CatalogLogic.MergeInstalled(
                registered, DataPackLogic.ReadInstalled(DownloadedRoot));
            var result = ContentPlanner.Plan(
                remoteCatalog, installed, appVersionCode, entitlements);
            if (decisions != null) decisions.AddRange(result.Decisions);
            foreach (string d in result.Decisions)
                if (d.Contains(" BLOCKED "))
                    Debug.LogWarning("[Content] " + d);
            return result.Downloads;
        }

        /// <summary>內容檔實體路徑：已下載包優先，否則內建 StreamingAssets 相對路徑。</summary>
        public static string ResolveFile(string packId, string relativePath)
        {
            string downloaded = Path.Combine(DownloadedRoot, packId, relativePath);
            if (File.Exists(downloaded)) return downloaded;
            return null; // 呼叫端 fallback StreamingData.LoadText(relativePath)
        }

        /// <summary>DLC 下載安裝成功後註冊（同版/新版覆蓋舊註冊，v45）。</summary>
        public static void MarkInstalled(ContentPack pack)
        {
            RegisterPack(pack);
        }

        /// <summary>
        /// 註冊建築模板規劃資產（v47）：11 立面型錄 + 擠出聚合 +
        /// 明細上界，效能預算守門才有真實輸入。radiusTiles 為
        /// 地圖串流半徑（Core.GameBootstrap.StreamRadiusTiles）。
        /// </summary>
        public static void RegisterBuildingTemplates(int radiusTiles)
        {
            foreach (var asset in
                BuildingTemplateLibrary.PlanningAssets(radiusTiles))
                RegisterAsset(asset);
        }

        /// <summary>註冊隨 APK 內建五包（規劃器依賴判定用，v44）。</summary>
        public static void RegisterBuiltIns()
        {
            foreach (var pack in CatalogLogic.BuiltInPacks()) RegisterPack(pack);
        }

        /// <summary>解析 catalog JSON（update/catalog.json，與 version.json 並存）。
        /// 解析邏輯在純邏輯 CatalogLogic；此處只把問題寫入 log。</summary>
        public static List<ContentPack> ParseCatalog(string json)
        {
            var problems = new List<string>();
            var result = CatalogLogic.ParseCatalog(json, problems);
            foreach (string problem in problems)
                Debug.LogWarning("[Content] catalog: " + problem);
            return result;
        }
    }
}
