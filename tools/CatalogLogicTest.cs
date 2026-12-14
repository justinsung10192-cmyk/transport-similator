using System;
using System.Collections.Generic;
using KaohsiungSim.Content;

/// <summary>CatalogLogic 純邏輯測試 harness（tools/catalog_logic_test.py 以 Mono 編譯執行）。</summary>
public static class CatalogLogicTest
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    public static int Main()
    {
        // 1. 正常 catalog（與 update/catalog.json 同形狀）+ 付費 DLC
        var problems = new List<string>();
        var packs = CatalogLogic.ParseCatalog(
            "{\"catalogVersion\":1,\"packs\":["
            + "{\"id\":\"kaohsiung.base\",\"builtIn\":true,\"version\":1,\"dependencies\":[\"core\"]},"
            + "{\"id\":\"kaohsiung.bus168\",\"kind\":\"Route\",\"version\":2,\"paid\":true,"
            + "\"downloadUrl\":\"https://example.invalid/bus168.zip\",\"sizeBytes\":12345,"
            + "\"sha256\":\"" + new string('a', 64) + "\",\"dependencies\":[\"kaohsiung.base\"]}"
            + "]}", problems);
        Check("parse-ok", packs.Count == 2 && problems.Count == 0
            && packs[1].Paid && packs[1].Version == 2);

        // 2. 壞條目逐筆跳過、好條目保留
        problems.Clear();
        packs = CatalogLogic.ParseCatalog(
            "{\"catalogVersion\":1,\"packs\":[42,{\"version\":1},"
            + "{\"id\":\"ok.pack\",\"version\":1}]}", problems);
        Check("bad-entries-skipped", packs.Count == 1
            && packs[0].Id == "ok.pack" && problems.Count == 2);

        // 3. 未來 catalogVersion：警告但照樣解析
        problems.Clear();
        packs = CatalogLogic.ParseCatalog(
            "{\"catalogVersion\":99,\"packs\":[{\"id\":\"a\",\"version\":1}]}", problems);
        Check("future-version-warned", packs.Count == 1 && problems.Count == 1);

        // 4. 整份壞 JSON / 空 / 無 packs：空清單 + 問題記錄，不丟例外
        problems.Clear();
        Check("garbage-empty", CatalogLogic.ParseCatalog("{oops", problems).Count == 0
            && problems.Count == 1);
        problems.Clear();
        Check("empty-empty", CatalogLogic.ParseCatalog("", problems).Count == 0
            && problems.Count == 1);
        problems.Clear();
        Check("no-packs-empty",
            CatalogLogic.ParseCatalog("{\"catalogVersion\":1}", problems).Count == 0
            && problems.Count == 1);

        // 5. 權益：物件形、裸陣列、去重去空白、壞 JSON 回空（不誤放行）
        var ent = CatalogLogic.ParseEntitlements(
            "{\"entitlements\":[\" kaohsiung.bus168 \",\"kaohsiung.bus168\",7,\"\"]}");
        Check("entitlements-object", ent.Count == 1 && ent.Contains("kaohsiung.bus168"));
        ent = CatalogLogic.ParseEntitlements("[\"a\",\"b\"]");
        Check("entitlements-array", ent.Count == 2);
        Check("entitlements-garbage-empty",
            CatalogLogic.ParseEntitlements("{bad").Count == 0
            && CatalogLogic.ParseEntitlements(null).Count == 0);

        // 6. catalog URL 推導（含 query、不可推導回 null）
        Check("catalog-url", CatalogLogic.CatalogUrlFor(
            "https://raw.githubusercontent.com/x/y/main/update/version.json")
            == "https://raw.githubusercontent.com/x/y/main/update/catalog.json");
        Check("catalog-url-query", CatalogLogic.CatalogUrlFor(
            "http://127.0.0.1:8000/version.json?t=1")
            == "http://127.0.0.1:8000/catalog.json?t=1");
        Check("catalog-url-null", CatalogLogic.CatalogUrlFor(
            "https://example.invalid/other.json") == null
            && CatalogLogic.CatalogUrlFor(null) == null);

        // 7. 內建五包 + 規劃整合：付費 DLC 依賴內建 base
        var builtIns = CatalogLogic.BuiltInPacks();
        Check("builtins-five", builtIns.Count == 5
            && builtIns.TrueForAll(p => p.BuiltIn));
        var installed = new Dictionary<string, int>();
        foreach (var p in builtIns) installed[p.Id] = p.Version;
        problems.Clear();
        var remote = CatalogLogic.ParseCatalog(
            "{\"catalogVersion\":1,\"packs\":["
            + "{\"id\":\"kaohsiung.base\",\"builtIn\":true,\"version\":1,\"dependencies\":[\"core\"]},"
            + "{\"id\":\"kaohsiung.bus168\",\"kind\":\"Route\",\"version\":1,\"paid\":true,"
            + "\"downloadUrl\":\"https://example.invalid/bus168.zip\",\"sizeBytes\":12345,"
            + "\"sha256\":\"" + new string('b', 64) + "\",\"dependencies\":[\"kaohsiung.base\"]}"
            + "]}", problems);
        var noEnt = ContentPlanner.Plan(remote, installed, 44, null);
        Check("paid-blocked-without-entitlement", noEnt.Downloads.Count == 0
            && noEnt.Decisions.Exists(d => d.Contains("kaohsiung.bus168 v1 BLOCKED")));
        var withEnt = ContentPlanner.Plan(remote, installed, 44,
            CatalogLogic.ParseEntitlements("{\"entitlements\":[\"kaohsiung.bus168\"]}"));
        Check("paid-downloads-with-entitlement", withEnt.Downloads.Count == 1
            && withEnt.Downloads[0].Id == "kaohsiung.bus168");

        // 8. v45 下載執行純邏輯：轉換、已安裝合併、依賴失敗傳播
        var dlc = withEnt.Downloads[0];
        var remotePack = CatalogLogic.ToRemoteDataPack(dlc);
        Check("to-remote-pack", remotePack.Id == "kaohsiung.bus168"
            && remotePack.Version == 1
            && remotePack.Url == dlc.DownloadUrl
            && remotePack.Sha256 == dlc.Sha256
            && remotePack.SizeBytes == dlc.SizeBytes
            && CatalogLogic.ToRemoteDataPack(null) == null);
        var merged = CatalogLogic.MergeInstalled(
            new Dictionary<string, int> { { "kaohsiung.base", 1 }, { "x", 3 } },
            new Dictionary<string, int> { { "kaohsiung.bus168", 1 }, { "x", 2 }, { "bad", 0 } });
        Check("merge-installed", merged.Count == 3
            && merged["kaohsiung.base"] == 1 && merged["kaohsiung.bus168"] == 1
            && merged["x"] == 3 && !merged.ContainsKey("bad")
            && CatalogLogic.MergeInstalled(null, null).Count == 0);
        // 已下載 DLC 併入後規劃器不再重下
        var replan = ContentPlanner.Plan(remote, merged, 44,
            CatalogLogic.ParseEntitlements("{\"entitlements\":[\"kaohsiung.bus168\"]}"));
        Check("installed-dlc-not-redownloaded", replan.Downloads.Count == 0);
        var child = new ContentPack
        {
            Id = "kaohsiung.bus168-skin",
            Dependencies = new[] { "kaohsiung.bus168" },
        };
        var failed = new HashSet<string> { "kaohsiung.bus168" };
        Check("failed-dependency", CatalogLogic.FailedDependency(child, failed)
                == "kaohsiung.bus168"
            && CatalogLogic.FailedDependency(dlc, failed) == null
            && CatalogLogic.FailedDependency(null, failed) == null
            && CatalogLogic.FailedDependency(child, null) == null);

        // 9. v61 權益紀錄形：來源白名單/到期/未來授予 fail-closed，舊字串相容
        long now = 1800000000L;
        problems.Clear();
        var rec = CatalogLogic.ParseEntitlements(
            "{\"entitlements\":["
            + "{\"id\":\"sub.pack\",\"source\":\"google-play\",\"grantedAtUnix\":"
            + (now - 100) + ",\"expiresAtUnix\":" + (now + 1000) + "},"
            + "{\"id\":\"perm.pack\",\"source\":\"steam\"},"
            + "{\"id\":\"expired.pack\",\"source\":\"app-store\",\"expiresAtUnix\":"
            + (now - 1) + "},"
            + "{\"id\":\"forged.pack\",\"source\":\"cracked\"},"
            + "{\"id\":\"future.pack\",\"source\":\"dev\",\"grantedAtUnix\":"
            + (now + 10000) + "},"
            + "{\"source\":\"dev\"},"
            + "\"legacy.pack\"]}", now, problems);
        Check("entitlement-records", rec.Count == 3
            && rec.Contains("sub.pack") && rec.Contains("perm.pack")
            && rec.Contains("legacy.pack") && problems.Count == 4);
        // 偏差內授予時間放行；到期恰等於 now 視為到期
        problems.Clear();
        rec = CatalogLogic.ParseEntitlements(
            "[{\"id\":\"skew.pack\",\"source\":\"local\",\"grantedAtUnix\":"
            + (now + CatalogLogic.EntitlementClockSkewSeconds) + "},"
            + "{\"id\":\"edge.pack\",\"source\":\"local\",\"expiresAtUnix\":"
            + now + "}]", now, problems);
        Check("entitlement-clock-edges", rec.Count == 1
            && rec.Contains("skew.pack") && problems.Count == 1);

        // 10. v62 商店 receipt 契約：請求組裝 fail-closed、token 不入 problems
        problems.Clear();
        string req = StoreReceiptLogic.BuildVerificationRequest(
            "google-play", "kaohsiung.bus168", "dlc_bus168", "txn-123",
            "token_abcdef0123456789", problems);
        Check("receipt-request-ok", req != null && problems.Count == 0
            && req.Contains("\"packId\":\"kaohsiung.bus168\"")
            && req.Contains("\"receiptToken\":\"token_abcdef0123456789\""));
        problems.Clear();
        Check("receipt-request-rejects", StoreReceiptLogic
                .BuildVerificationRequest("dev", "kaohsiung.bus168",
                    "dlc_bus168", "txn-123", "token_abcdef0123456789",
                    problems) == null
            && StoreReceiptLogic.BuildVerificationRequest("steam",
                    "../evil", "dlc", "txn", "token_abcdef0123456789",
                    problems) == null
            && StoreReceiptLogic.BuildVerificationRequest("steam",
                    "kaohsiung.bus168", "dlc", "txn", "short",
                    problems) == null
            && StoreReceiptLogic.BuildVerificationRequest("steam",
                    "kaohsiung.bus168", "dlc", "txn",
                    "has space token 0123456789", problems) == null
            && problems.Count == 4
            && !problems.Exists(p => p.Contains("token_abcdef")));

        // 11. v62 verdict：未驗證/不符/未來授予回 null；撤銷與到期不授予
        problems.Clear();
        var verdict = StoreReceiptLogic.ParseVerdict(
            "{\"verified\":true,\"packId\":\"kaohsiung.bus168\","
            + "\"source\":\"google-play\",\"grantedAtUnix\":" + (now - 10)
            + ",\"expiresAtUnix\":" + (now + 86400) + "}",
            "google-play", "kaohsiung.bus168", now, problems);
        Check("verdict-granted", verdict != null && verdict.Granted
            && !verdict.Revoked && problems.Count == 0);
        Check("verdict-fail-closed",
            StoreReceiptLogic.ParseVerdict(
                "{\"verified\":false,\"packId\":\"kaohsiung.bus168\","
                + "\"source\":\"google-play\"}",
                "google-play", "kaohsiung.bus168", now, problems) == null
            && StoreReceiptLogic.ParseVerdict(
                "{\"packId\":\"kaohsiung.bus168\",\"source\":\"google-play\"}",
                "google-play", "kaohsiung.bus168", now, problems) == null
            && StoreReceiptLogic.ParseVerdict(
                "{\"verified\":true,\"packId\":\"other.pack\","
                + "\"source\":\"google-play\"}",
                "google-play", "kaohsiung.bus168", now, problems) == null
            && StoreReceiptLogic.ParseVerdict(
                "{\"verified\":true,\"packId\":\"kaohsiung.bus168\","
                + "\"source\":\"steam\"}",
                "google-play", "kaohsiung.bus168", now, problems) == null
            && StoreReceiptLogic.ParseVerdict(
                "{\"verified\":true,\"packId\":\"kaohsiung.bus168\","
                + "\"source\":\"google-play\",\"grantedAtUnix\":"
                + (now + 10000) + "}",
                "google-play", "kaohsiung.bus168", now, problems) == null
            && StoreReceiptLogic.ParseVerdict("{bad",
                "google-play", "kaohsiung.bus168", now, problems) == null);
        var revoked = StoreReceiptLogic.ParseVerdict(
            "{\"verified\":true,\"packId\":\"kaohsiung.bus168\","
            + "\"source\":\"google-play\",\"revoked\":true}",
            "google-play", "kaohsiung.bus168", now, problems);
        var expiredV = StoreReceiptLogic.ParseVerdict(
            "{\"verified\":true,\"packId\":\"kaohsiung.bus168\","
            + "\"source\":\"google-play\",\"expiresAtUnix\":" + now + "}",
            "google-play", "kaohsiung.bus168", now, problems);
        Check("verdict-revoked-expired", revoked != null && !revoked.Granted
            && revoked.Revoked && expiredV != null && !expiredV.Granted
            && expiredV.Revoked);

        // 12. v62 ApplyVerdict：授予寫入、續訂取代、撤銷只移除同來源、
        //     null verdict 不動檔；結果可被 ParseEntitlements 讀回
        string existing = "{\"entitlements\":[\"legacy.pack\","
            + "{\"id\":\"kaohsiung.bus168\",\"source\":\"steam\"},"
            + "{\"id\":\"kaohsiung.bus168\",\"source\":\"google-play\","
            + "\"expiresAtUnix\":" + (now + 10) + "}]}";
        string applied = StoreReceiptLogic.ApplyVerdict(
            existing, verdict, problems);
        var after = CatalogLogic.ParseEntitlements(applied, now, problems);
        Check("apply-grant", after.Contains("kaohsiung.bus168")
            && after.Contains("legacy.pack")
            && applied.Contains("\"expiresAtUnix\":" + (now + 86400))
            && !applied.Contains("\"expiresAtUnix\":" + (now + 10)));
        string afterRevoke = StoreReceiptLogic.ApplyVerdict(
            applied, revoked, problems);
        Check("apply-revoke-keeps-other-source",
            !afterRevoke.Contains("\"source\":\"google-play\"")
            && afterRevoke.Contains("\"source\":\"steam\"")
            && CatalogLogic.ParseEntitlements(afterRevoke, now, problems)
                .Contains("kaohsiung.bus168"));
        Check("apply-null-unchanged",
            StoreReceiptLogic.ApplyVerdict(existing, null, problems)
                == existing);
        problems.Clear();
        string rebuilt = StoreReceiptLogic.ApplyVerdict(
            "{corrupt", verdict, problems);
        Check("apply-corrupt-rebuilt", problems.Count == 1
            && CatalogLogic.ParseEntitlements(rebuilt, now, null)
                .Contains("kaohsiung.bus168"));

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
