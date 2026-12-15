using System.Collections.Generic;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v68 分段升級（純邏輯，無 UnityEngine 依賴，
    /// 見 tools/update_variant_test.py）。
    ///
    /// 背景：v65/v66 客戶端內含 50MiB 更新包大小下限，瘦身包
    /// （~32MB）會被誤判下載不完整；v67 修復下限，但跳過 v67 的
    /// 舊用戶會直接被提示最新版，所以單一 apkUrl 時每一版都必須
    /// 是 &gt;50MiB 過渡包（見 Docs/V67_NOTES.md 12:33 輪）。
    ///
    /// 解法：manifest 頂層 apkUrl 永遠是舊客戶端看得懂的過渡包
    /// （舊版不認識 apkVariants，會自動用頂層）；認識本邏輯的
    /// v68+ 客戶端依自己的 versionCode 從 apkVariants 挑符合
    /// [minClientVersionCode, maxClientVersionCode] 的包（例如
    /// min=68 的瘦身包），挑不到就退回頂層過渡包，永遠有路走。
    ///
    /// 挑選規則（fail-safe）：
    /// - variant 必須有 https apkUrl、正的 apkSizeBytes 與合法
    ///   apkSha256，缺一即跳過（不下載未驗證的包）。
    /// - 多個符合時取範圍最窄者（最專屬），同寬取先出現者。
    /// - min 缺省 0、max 缺省 int.MaxValue；min&gt;max 視為壞資料跳過。
    /// - variant 宣告 abis（如 slim 僅 arm64-v8a）時，客戶端 ABI
    ///   清單必須有交集才可挑；客戶端 ABI 未知（null/空）一律
    ///   跳過受限 variant 退回頂層雙架構包（fail-safe）。背景：
    ///   2026-12-15 使用者雷電 x86_64 用遊戲內更新抓到 arm64
    ///   slim 包，缺 x86_64 libil2cpp 安裝後打不開。v68–v76
    ///   客戶端無此檢查，發布端另以 minClientVersionCode&gt;=77
    ///   把 slim 擋在舊客戶端之外（見 verify_publish_manifest）。
    /// 發布端閘門（tools/verify_publish_manifest.py）另保證：
    /// 涵蓋 &lt;=66 客戶端的 variant 大小必須 &gt;50MiB、範圍不重疊。
    /// </summary>
    public static class UpdateVariantLogic
    {
        public sealed class Selection
        {
            public string VariantId;   // null = 頂層預設包
            public string ApkUrl;
            public string ApkSha256;
            public long ApkSizeBytes;
        }

        public static Selection Select(JsonValue root, int clientVersionCode,
            string[] clientAbis = null)
        {
            if (root == null) return null;
            Selection best = null;
            long bestWidth = long.MaxValue;
            List<JsonValue> variants = root.GetArray("apkVariants");
            if (variants != null)
            {
                foreach (JsonValue v in variants)
                {
                    if (v == null || v.Type != JsonValue.Kind.Object)
                        continue;
                    int min = v.HasNumber("minClientVersionCode")
                        ? (int)v.GetNumber("minClientVersionCode") : 0;
                    int max = v.HasNumber("maxClientVersionCode")
                        ? (int)v.GetNumber("maxClientVersionCode")
                        : int.MaxValue;
                    if (min > max) continue;
                    if (clientVersionCode < min || clientVersionCode > max)
                        continue;
                    if (!AbiAllowed(v, clientAbis)) continue;
                    string url = v.GetString("apkUrl", null);
                    string sha = UpdateIntegrity.NormalizeSha256(
                        v.GetString("apkSha256", null));
                    long size = (long)v.GetNumber("apkSizeBytes", 0);
                    if (string.IsNullOrEmpty(url)
                        || !url.StartsWith("https://")
                        || sha == null || size <= 0)
                        continue;
                    long width = (long)max - min;
                    if (width >= bestWidth) continue;
                    bestWidth = width;
                    best = new Selection
                    {
                        VariantId = v.GetString("id", "variant"),
                        ApkUrl = url,
                        ApkSha256 = sha,
                        ApkSizeBytes = size,
                    };
                }
            }
            if (best != null) return best;
            string topUrl = root.GetString("apkUrl", null);
            if (string.IsNullOrEmpty(topUrl)) return null;
            return new Selection
            {
                VariantId = null,
                ApkUrl = topUrl,
                ApkSha256 = root.GetString("apkSha256", null),
                ApkSizeBytes = (long)root.GetNumber("apkSizeBytes", 0),
            };
        }
        /// <summary>variant 未宣告 abis（或空陣列）= 不限制；
        /// 宣告了就要求客戶端 ABI 有交集，未知 ABI 不放行。</summary>
        static bool AbiAllowed(JsonValue variant, string[] clientAbis)
        {
            List<JsonValue> abis = variant.GetArray("abis");
            if (abis == null || abis.Count == 0) return true;
            if (clientAbis == null || clientAbis.Length == 0) return false;
            foreach (JsonValue a in abis)
            {
                if (a == null || a.Type != JsonValue.Kind.String) continue;
                foreach (string mine in clientAbis)
                {
                    if (!string.IsNullOrEmpty(mine)
                        && string.Equals(mine.Trim(), a.Str,
                            System.StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

    }
}