using System;
using KaohsiungSim.Core;

/// <summary>UpdateVariantLogic 純邏輯測試 harness（tools/update_variant_test.py 以 Mono 編譯執行）。</summary>
public static class UpdateVariantTest
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    static string Sha(char c) { return new string(c, 64); }

    public static int Main()
    {
        string json = "{"
            + "\"versionCode\":68,"
            + "\"apkUrl\":\"https://example.com/v68/App-v68.apk\","
            + "\"apkSha256\":\"" + Sha('a') + "\",\"apkSizeBytes\":61000000,"
            + "\"apkVariants\":["
            // 瘦身包：只給 v68+（已修復大小下限且認識 variant）
            + "{\"id\":\"slim\",\"minClientVersionCode\":68,"
            + "\"apkUrl\":\"https://example.com/v68/App-slim-v68.apk\","
            + "\"apkSha256\":\"" + Sha('b') + "\",\"apkSizeBytes\":32000000},"
            // 壞 variant：缺雜湊，必須跳過
            + "{\"id\":\"broken\",\"minClientVersionCode\":68,"
            + "\"apkUrl\":\"https://example.com/v68/App-broken-v68.apk\","
            + "\"apkSizeBytes\":1000},"
            // 壞 variant：min>max，必須跳過
            + "{\"id\":\"inverted\",\"minClientVersionCode\":90,"
            + "\"maxClientVersionCode\":80,"
            + "\"apkUrl\":\"https://example.com/v68/App-inv-v68.apk\","
            + "\"apkSha256\":\"" + Sha('c') + "\",\"apkSizeBytes\":1000},"
            // http 非 https，必須跳過
            + "{\"id\":\"insecure\",\"minClientVersionCode\":68,"
            + "\"apkUrl\":\"http://example.com/v68/App-http-v68.apk\","
            + "\"apkSha256\":\"" + Sha('d') + "\",\"apkSizeBytes\":1000}"
            + "]}";
        JsonValue root = JsonMini.Parse(json);

        // v68 客戶端挑瘦身包
        var s68 = UpdateVariantLogic.Select(root, 68);
        Check("v68-picks-slim", s68 != null && s68.VariantId == "slim"
            && s68.ApkSizeBytes == 32000000 && s68.ApkSha256 == Sha('b'));
        // 未來版也挑瘦身包（max 缺省無上限）
        var s99 = UpdateVariantLogic.Select(root, 99);
        Check("future-picks-slim", s99 != null && s99.VariantId == "slim");
        // v67 客戶端（不認識 variant 的舊版行為模擬）：退回頂層過渡包
        var s67 = UpdateVariantLogic.Select(root, 67);
        Check("v67-falls-back-top", s67 != null && s67.VariantId == null
            && s67.ApkSizeBytes == 61000000);
        // v65/v66 同理走頂層 >50MiB 過渡包
        var s65 = UpdateVariantLogic.Select(root, 65);
        Check("v65-falls-back-top", s65 != null && s65.VariantId == null
            && s65.ApkSizeBytes > 50L * 1024 * 1024);

        // 無 variants 的舊 manifest：頂層照常
        JsonValue legacy = JsonMini.Parse(
            "{\"versionCode\":67,\"apkUrl\":\"https://example.com/v67/App-v67.apk\","
            + "\"apkSha256\":\"" + Sha('a') + "\",\"apkSizeBytes\":61303672}");
        var sl = UpdateVariantLogic.Select(legacy, 68);
        Check("legacy-manifest-top", sl != null && sl.VariantId == null
            && sl.ApkSizeBytes == 61303672);

        // 多個符合取範圍最窄者
        string json2 = "{\"apkUrl\":\"https://example.com/v70/App-v70.apk\","
            + "\"apkSha256\":\"" + Sha('a') + "\",\"apkSizeBytes\":61000000,"
            + "\"apkVariants\":["
            + "{\"id\":\"wide\",\"minClientVersionCode\":68,"
            + "\"apkUrl\":\"https://example.com/v70/App-wide-v70.apk\","
            + "\"apkSha256\":\"" + Sha('b') + "\",\"apkSizeBytes\":32000000},"
            + "{\"id\":\"narrow\",\"minClientVersionCode\":68,"
            + "\"maxClientVersionCode\":69,"
            + "\"apkUrl\":\"https://example.com/v70/App-narrow-v70.apk\","
            + "\"apkSha256\":\"" + Sha('c') + "\",\"apkSizeBytes\":31000000}"
            + "]}";
        JsonValue root2 = JsonMini.Parse(json2);
        Check("narrowest-wins",
            UpdateVariantLogic.Select(root2, 68).VariantId == "narrow"
            && UpdateVariantLogic.Select(root2, 75).VariantId == "wide");

        // ABI 受限 slim（v77 起）：arm64 挑 slim，x86_64（雷電）
        // 與未知 ABI 一律退回頂層雙架構包，不得抓到缺架構的包
        string json3 = "{\"apkUrl\":\"https://example.com/v77/App-v77.apk\","
            + "\"apkSha256\":\"" + Sha('a') + "\",\"apkSizeBytes\":61000000,"
            + "\"apkVariants\":[{\"id\":\"slim\","
            + "\"minClientVersionCode\":77,\"abis\":[\"arm64-v8a\"],"
            + "\"apkUrl\":\"https://example.com/v77/App-slim-v77.apk\","
            + "\"apkSha256\":\"" + Sha('b') + "\",\"apkSizeBytes\":32000000}]}";
        JsonValue root3 = JsonMini.Parse(json3);
        Check("abi-arm64-picks-slim", UpdateVariantLogic.Select(
            root3, 77, new[] { "arm64-v8a", "armeabi-v7a" })
            .VariantId == "slim");
        Check("abi-x86_64-falls-back-top", UpdateVariantLogic.Select(
            root3, 77, new[] { "x86_64", "x86" }).VariantId == null);
        Check("abi-unknown-falls-back-top",
            UpdateVariantLogic.Select(root3, 77, null).VariantId == null
            && UpdateVariantLogic.Select(root3, 77, new string[0])
                .VariantId == null);
        Check("abi-case-insensitive", UpdateVariantLogic.Select(
            root3, 80, new[] { "ARM64-V8A" }).VariantId == "slim");
        // 未宣告 abis 的舊 variant 不受 ABI 影響（相容舊 manifest）
        Check("no-abis-variant-unaffected", UpdateVariantLogic.Select(
            root, 68, new[] { "x86_64" }).VariantId == "slim");

        // 空 manifest / 無 apkUrl 回 null，不丟例外
        Check("null-root", UpdateVariantLogic.Select(null, 68) == null);
        Check("no-url", UpdateVariantLogic.Select(
            JsonMini.Parse("{\"versionCode\":68}"), 68) == null);

        Console.WriteLine(failures == 0 ? "ALL PASS"
            : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
