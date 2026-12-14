using System;
using System.Collections.Generic;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 效能預算守門（v46，商業架構）：資產註冊表在某品質級下的面數總量與
    /// 單資產上限檢查，超支時給出「降到哪一級 LOD 可回到預算內」的建議。
    /// 純邏輯（無 UnityEngine 依賴，可獨立驗證，見 tools/performance_budget_test.py）。
    ///
    /// 守門原則（fail-closed）：面數未知（管線未填 LodTriangles）或無可用
    /// LOD 檔的資產一律視為違規——預算無法證明成立時不宣稱通過，
    /// 逼資產管線補齊數據，而不是默默放行。
    /// 預算數字為初始值（安卓優先、60fps 目標的同屏面數估計），
    /// 待真機 profiling 後校準；校準只改 DefaultFor，不改判定邏輯。
    /// </summary>
    public static class PerformanceBudget
    {
        public sealed class Budget
        {
            public long MaxTotalTriangles;
            public int MaxAssetTriangles;
        }

        public sealed class Report
        {
            public QualityTier Tier;
            public long TotalTriangles;      // 已知面數資產的總和
            public int AssetCount;
            public long TotalInstances;      // 實例數總和（v47 加權）
            public int UnknownCount;         // 有檔但面數未知
            public int MissingCount;         // 無任何可用 LOD 檔
            public long ExcessTriangles;     // 超出總預算的量（未超 = 0）
            public List<string> Violations = new List<string>();
            /// <summary>最高可回到預算內的 LOD 級（≤ 請求級）；-1 = 降到底仍超支。</summary>
            public int SuggestedTier = -1;
            public bool WithinBudget
            {
                get { return Violations.Count == 0; }
            }
        }

        public static Budget DefaultFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return new Budget { MaxTotalTriangles = 350000, MaxAssetTriangles = 20000 };
                case QualityTier.Medium:
                    return new Budget { MaxTotalTriangles = 700000, MaxAssetTriangles = 50000 };
                case QualityTier.High:
                    return new Budget { MaxTotalTriangles = 1500000, MaxAssetTriangles = 120000 };
                default:
                    return new Budget { MaxTotalTriangles = 3000000, MaxAssetTriangles = 300000 };
            }
        }

        /// <summary>
        /// 以 tier 的預算評估資產集。SuggestedTier 的語意：裝置預算不變
        /// （用請求級的 Budget），只降資產 LOD 級——回傳最高可通過的級。
        /// </summary>
        public static Report Evaluate(IEnumerable<AssetEntry> assets,
            QualityTier tier, Budget budget)
        {
            if (budget == null) budget = DefaultFor(tier);
            var list = new List<AssetEntry>();
            if (assets != null)
                foreach (var a in assets) if (a != null) list.Add(a);
            // 確定性輸出：註冊表 Dictionary 迭代序不保證，依 id 排序
            list.Sort((x, y) => string.CompareOrdinal(
                x.Id ?? "", y.Id ?? ""));

            var report = new Report { Tier = tier, AssetCount = list.Count };
            Fill(list, tier, budget, report);
            if (report.WithinBudget)
            {
                report.SuggestedTier = (int)tier;
                return report;
            }
            for (int t = (int)tier - 1; t >= 0; t--)
            {
                var probe = new Report { Tier = (QualityTier)t };
                Fill(list, (QualityTier)t, budget, probe);
                if (probe.WithinBudget)
                {
                    report.SuggestedTier = t;
                    break;
                }
            }
            return report;
        }

        static void Fill(List<AssetEntry> list, QualityTier tier,
            Budget budget, Report report)
        {
            var overCap = new List<KeyValuePair<string, int>>();
            foreach (var a in list)
            {
                string id = string.IsNullOrEmpty(a.Id) ? "(no-id)" : a.Id;
                // v48：實例數依 tier（明細密度分級）；任一級負數都視為
                // 無效資料 fail-closed，不只檢查請求級。
                int instances = a.InstancesForTier(tier);
                bool invalidCount = instances < 0;
                if (a.LodInstanceCounts != null)
                    foreach (int n in a.LodInstanceCounts)
                        if (n < 0) invalidCount = true;
                if (invalidCount)
                {
                    report.Violations.Add("invalid-instance-count " + id
                        + " " + instances);
                    continue;
                }
                if (instances == 0) continue; // 僅型錄註冊，不佔預算
                report.TotalInstances += instances;
                if (a.ResolvedTier(tier) < 0)
                {
                    report.MissingCount++;
                    report.Violations.Add("missing-lod " + id);
                    continue;
                }
                int tris = a.TrianglesForTier(tier);
                if (tris < 0)
                {
                    report.UnknownCount++;
                    report.Violations.Add("unknown-triangles " + id);
                    continue;
                }
                report.TotalTriangles += (long)tris * instances;
                if (tris > budget.MaxAssetTriangles)
                    overCap.Add(new KeyValuePair<string, int>(id, tris));
            }
            // 單資產超限：面數大到小、同面數以 id 排序（確定性輸出）
            overCap.Sort((x, y) =>
            {
                int c = y.Value.CompareTo(x.Value);
                return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key);
            });
            foreach (var kv in overCap)
                report.Violations.Add("asset-over-cap " + kv.Key + " "
                    + kv.Value + " > " + budget.MaxAssetTriangles);
            if (report.TotalTriangles > budget.MaxTotalTriangles)
            {
                report.ExcessTriangles =
                    report.TotalTriangles - budget.MaxTotalTriangles;
                report.Violations.Add("total-over-budget "
                    + report.TotalTriangles + " > " + budget.MaxTotalTriangles);
            }
        }
    }
}
