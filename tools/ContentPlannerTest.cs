// ContentPlanner 純邏輯獨立測試 harness（不進 Unity，tools/content_planner_test.py 編譯執行）。
// 驗證 v43：拓撲順序/確定性、最新跳過、缺依賴/循環/付費/最低程式版/無效包 BLOCKED、
// 重複 id 取最高版、AssetEntry LOD 最近可用級。
using System;
using System.Collections.Generic;
using KaohsiungSim.Content;

static class ContentPlannerTest
{
    static int failures;
    static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }
    static ContentPack Pack(string id, int version, params string[] deps)
    {
        return new ContentPack
        {
            Id = id, Version = version, Dependencies = deps,
            DownloadUrl = "https://example.invalid/" + id + ".zip",
            Sha256 = new string('a', 64), SizeBytes = 1024,
        };
    }
    static string Ids(ContentPlanResult r)
    {
        var list = new List<string>();
        foreach (var p in r.Downloads) list.Add(p.Id);
        return string.Join(",", list.ToArray());
    }
    static bool Has(ContentPlanResult r, string fragment)
    {
        foreach (string d in r.Decisions) if (d.Contains(fragment)) return true;
        return false;
    }

    static int Main()
    {
        var none = new Dictionary<string, int>();

        // 1) 拓撲：依賴在前，且與輸入順序無關
        var catalog = new List<ContentPack> {
            Pack("route", 1, "city"), Pack("city", 1, "core"), Pack("core", 1) };
        var r1 = ContentPlanner.Plan(catalog, none, 43, null);
        Check(Ids(r1) == "core,city,route", "topo deps first: " + Ids(r1));
        catalog.Reverse();
        var r1b = ContentPlanner.Plan(catalog, none, 43, null);
        Check(Ids(r1b) == Ids(r1), "deterministic regardless of input order");

        // 2) 已最新跳過，只下較新者
        var installed = new Dictionary<string, int> { { "core", 1 }, { "city", 1 } };
        var r2 = ContentPlanner.Plan(
            new List<ContentPack> { Pack("core", 1), Pack("city", 2, "core") },
            installed, 43, null);
        Check(Ids(r2) == "city" && Has(r2, "core v1 SKIP up-to-date"),
            "up-to-date skipped, newer downloaded");

        // 3) 父包最新但本機缺依賴：補下依賴
        var r3 = ContentPlanner.Plan(
            new List<ContentPack> { Pack("city", 1), Pack("route", 1, "city") },
            new Dictionary<string, int> { { "route", 1 } }, 43, null);
        Check(Ids(r3) == "city", "missing dep of up-to-date pack still planned");

        // 4) 缺依賴封鎖；本機已裝依賴則滿足
        var r4 = ContentPlanner.Plan(
            new List<ContentPack> { Pack("route", 1, "ghost") }, none, 43, null);
        Check(r4.Downloads.Count == 0 && Has(r4, "BLOCKED missing-dependency ghost"),
            "missing dependency blocked");
        var r4b = ContentPlanner.Plan(
            new List<ContentPack> { Pack("route", 1, "ghost") },
            new Dictionary<string, int> { { "ghost", 3 } }, 43, null);
        Check(Ids(r4b) == "route", "installed-only dependency satisfied");

        // 5) 循環：整圈封鎖，被依賴者連帶封鎖
        var r5 = ContentPlanner.Plan(new List<ContentPack> {
            Pack("a", 1, "b"), Pack("b", 1, "a"), Pack("c", 1, "a") }, none, 43, null);
        Check(r5.Downloads.Count == 0 && Has(r5, "BLOCKED dependency-cycle")
            && Has(r5, "c v1 BLOCKED dependency-blocked"),
            "cycle and its dependent blocked");

        // 6) 付費牆：未授權封鎖，授權後可下
        var paid = Pack("dlc", 1); paid.Paid = true;
        var r6 = ContentPlanner.Plan(new List<ContentPack> { paid }, none, 43, null);
        Check(r6.Downloads.Count == 0 && Has(r6, "BLOCKED paid-not-entitled"),
            "paid pack blocked without entitlement");
        var r6b = ContentPlanner.Plan(new List<ContentPack> { paid }, none, 43,
            new List<string> { "dlc" });
        Check(Ids(r6b) == "dlc", "paid pack planned with entitlement");

        // 7) 最低程式版 / 無連結 / 壞 sha / 壞大小 / 壞版本
        var minApp = Pack("p1", 1); minApp.MinAppVersionCode = 99;
        var noUrl = Pack("p2", 1); noUrl.DownloadUrl = "";
        var badSha = Pack("p3", 1); badSha.Sha256 = "xyz";
        var badSize = Pack("p4", 1); badSize.SizeBytes = 0;
        var badVer = Pack("p5", 0);
        var r7 = ContentPlanner.Plan(
            new List<ContentPack> { minApp, noUrl, badSha, badSize, badVer },
            none, 43, null);
        Check(r7.Downloads.Count == 0
            && Has(r7, "BLOCKED min-app-version")
            && Has(r7, "BLOCKED no-url") && Has(r7, "BLOCKED bad-sha256")
            && Has(r7, "BLOCKED bad-size") && Has(r7, "BLOCKED invalid-version"),
            "min-app/no-url/bad-sha/bad-size/bad-version all blocked");

        // 8) 重複 id 取最高版；內建包跳過但其下載依賴照排
        var builtIn = Pack("base", 1, "extra"); builtIn.BuiltIn = true;
        var r8 = ContentPlanner.Plan(new List<ContentPack> {
            Pack("city", 1), Pack("city", 3), Pack("city", 2),
            builtIn, Pack("extra", 1) }, none, 43, null);
        Check(Has(r8, "SKIP duplicate (kept v3)") && Has(r8, "base v1 SKIP built-in")
            && Ids(r8).Contains("city") && Ids(r8).Contains("extra")
            && !Ids(r8).Contains("base"),
            "duplicate keeps highest; built-in skipped, dep planned: " + Ids(r8));
        foreach (var p in r8.Downloads)
            if (p.Id == "city") Check(p.Version == 3, "kept city is v3");

        // 9) AssetEntry LOD：先低後高、只有高級檔也能用、空回 null/-1
        var asset = new AssetEntry
        {
            LodFiles = new[] { "low.glb", null, "high.glb", null },
            LodTriangles = new[] { 1000, 0, 9000, 0 },
        };
        Check(asset.FileForTier(QualityTier.Medium) == "low.glb"
            && asset.TrianglesForTier(QualityTier.Medium) == 1000,
            "LOD falls down to cheaper tier");
        Check(asset.FileForTier(QualityTier.Ultra) == "high.glb",
            "LOD ultra falls down to high");
        var onlyUltra = new AssetEntry { LodFiles = new[] { null, null, null, "u.glb" } };
        Check(onlyUltra.FileForTier(QualityTier.Low) == "u.glb"
            && onlyUltra.ResolvedTier(QualityTier.Low) == 3,
            "LOD falls up when only high tier exists");
        var empty = new AssetEntry { LodFiles = new string[0] };
        Check(empty.FileForTier(QualityTier.High) == null
            && empty.ResolvedTier(QualityTier.High) == -1
            && empty.TrianglesForTier(QualityTier.High) == -1,
            "LOD empty returns null/-1");

        Console.WriteLine(failures == 0 ? "RESULT: ALL PASS" : "RESULT: FAILURES " + failures);
        return failures == 0 ? 0 : 1;
    }
}
