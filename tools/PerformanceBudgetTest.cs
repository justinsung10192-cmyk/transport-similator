using System;
using System.Collections.Generic;
using KaohsiungSim.Content;

/// <summary>PerformanceBudget 純邏輯測試 harness（tools/performance_budget_test.py 以 Mono 編譯執行）。</summary>
public static class PerformanceBudgetTest
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    static AssetEntry Asset(string id, int[] tris)
    {
        var files = new string[tris.Length];
        for (int i = 0; i < tris.Length; i++) files[i] = id + "-" + i + ".glb";
        return new AssetEntry { Id = id, LodFiles = files, LodTriangles = tris };
    }

    public static int Main()
    {
        var budget = new PerformanceBudget.Budget
        { MaxTotalTriangles = 100000, MaxAssetTriangles = 60000 };

        // 1. 預算內：總量/單資產皆合格，建議級 = 請求級
        var ok = PerformanceBudget.Evaluate(new[]
        {
            Asset("a", new[] { 10000, 30000 }),
            Asset("b", new[] { 5000, 20000 }),
        }, QualityTier.Medium, budget);
        Check("within-budget", ok.WithinBudget && ok.TotalTriangles == 50000
            && ok.SuggestedTier == (int)QualityTier.Medium
            && ok.ExcessTriangles == 0);

        // 2. 總量超支但降一級可回預算：建議 Low、Excess 正確
        var over = PerformanceBudget.Evaluate(new[]
        {
            Asset("a", new[] { 40000, 80000 }),
            Asset("b", new[] { 30000, 50000 }),
        }, QualityTier.Medium, budget);
        Check("total-over-suggests-low", !over.WithinBudget
            && over.TotalTriangles == 130000 && over.ExcessTriangles == 30000
            && over.SuggestedTier == (int)QualityTier.Low);

        // 3. 單資產超上限（總量未超也違規），降級後合格
        var cap = PerformanceBudget.Evaluate(new[]
        {
            Asset("big", new[] { 10000, 90000 }),
        }, QualityTier.Medium, budget);
        Check("asset-over-cap", !cap.WithinBudget
            && cap.Violations.Exists(v => v.StartsWith("asset-over-cap big"))
            && cap.SuggestedTier == (int)QualityTier.Low);

        // 4. 降到底仍超支：SuggestedTier = -1
        var hopeless = PerformanceBudget.Evaluate(new[]
        {
            Asset("a", new[] { 90000, 90000 }),
            Asset("b", new[] { 90000, 90000 }),
        }, QualityTier.Medium, budget);
        Check("no-tier-fits", !hopeless.WithinBudget
            && hopeless.SuggestedTier == -1);

        // 5. fail-closed：面數未知 / 無 LOD 檔皆違規，降級也救不回
        var unknown = new AssetEntry
        { Id = "mystery", LodFiles = new[] { "m.glb" } };
        var missing = new AssetEntry { Id = "ghost", LodFiles = new string[0] };
        var fc = PerformanceBudget.Evaluate(new[] { unknown, missing },
            QualityTier.Medium, budget);
        Check("fail-closed", !fc.WithinBudget && fc.UnknownCount == 1
            && fc.MissingCount == 1 && fc.SuggestedTier == -1);

        // 6. 空集合/null 視為通過（尚無註冊資產時不誤報）
        Check("empty-ok", PerformanceBudget.Evaluate(null,
                QualityTier.High, null).WithinBudget
            && PerformanceBudget.Evaluate(new AssetEntry[0],
                QualityTier.Low, null).WithinBudget);

        // 7. 預設預算單調遞增（Low < Medium < High < Ultra）
        Check("defaults-monotonic",
            PerformanceBudget.DefaultFor(QualityTier.Low).MaxTotalTriangles
                < PerformanceBudget.DefaultFor(QualityTier.Medium).MaxTotalTriangles
            && PerformanceBudget.DefaultFor(QualityTier.Medium).MaxTotalTriangles
                < PerformanceBudget.DefaultFor(QualityTier.High).MaxTotalTriangles
            && PerformanceBudget.DefaultFor(QualityTier.High).MaxTotalTriangles
                < PerformanceBudget.DefaultFor(QualityTier.Ultra).MaxTotalTriangles);

        // 8. 確定性：輸入順序不影響違規輸出順序
        var x = PerformanceBudget.Evaluate(new[]
        { Asset("z", new[] { 90000 }), Asset("a", new[] { 90000 }) },
            QualityTier.Low, budget);
        var y = PerformanceBudget.Evaluate(new[]
        { Asset("a", new[] { 90000 }), Asset("z", new[] { 90000 }) },
            QualityTier.Low, budget);
        Check("deterministic", string.Join("|", x.Violations.ToArray())
            == string.Join("|", y.Violations.ToArray()));

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
