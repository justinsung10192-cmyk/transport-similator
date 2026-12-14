using System;
using System.Collections.Generic;
using KaohsiungSim.Core;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 遠端 catalog / 本機權益清單的純邏輯解析（無 UnityEngine 依賴，可獨立驗證，v44）。
    /// catalog.json 與 version.json 並存於 update/（見 Docs/COMMERCIAL_ARCHITECTURE.md）：
    /// version.json 管 APK 與 map/audio 資料包，catalog 管 DLC 內容包規劃。
    /// 解析原則：壞條目逐筆記錄問題並跳過，絕不讓單筆壞資料毀掉整個目錄；
    /// 整份 JSON 壞掉回空清單（離線/舊資料照常遊玩）。
    /// 權益來源：Platform 商店驗證（Google Play/App Store/Steam）尚未接線，
    /// 本機 entitlements.json 格式見 ParseEntitlements（v61 紀錄形：來源白名單+到期），商店層之後寫入同一格式即可。
    /// </summary>
    public static class CatalogLogic
    {
        /// <summary>本程式支援的最高 catalogVersion；更高版本仍嘗試解析但記錄警告。</summary>
        public const int SupportedCatalogVersion = 1;

        /// <summary>
        /// 解析 catalog JSON。problems 收集逐筆問題（供 log/自測），
        /// 回傳可用包清單（順序同檔案；去重與規劃交給 ContentPlanner）。
        /// </summary>
        public static List<ContentPack> ParseCatalog(string json, List<string> problems)
        {
            var result = new List<ContentPack>();
            if (string.IsNullOrEmpty(json))
            {
                if (problems != null) problems.Add("catalog empty");
                return result;
            }
            JsonValue root;
            try { root = JsonMini.Parse(json); }
            catch (Exception e)
            {
                if (problems != null) problems.Add("catalog parse failed: " + e.Message);
                return result;
            }
            if (root == null || root.Type != JsonValue.Kind.Object)
            {
                if (problems != null) problems.Add("catalog root is not an object");
                return result;
            }
            int catalogVersion = (int)root.GetNumber("catalogVersion", 0);
            if (catalogVersion > SupportedCatalogVersion && problems != null)
                problems.Add("catalogVersion " + catalogVersion
                    + " newer than supported " + SupportedCatalogVersion
                    + " (best-effort parse)");
            var packs = root.Get("packs");
            if (packs == null || packs.Type != JsonValue.Kind.Array || packs.Items == null)
            {
                if (problems != null) problems.Add("catalog has no packs array");
                return result;
            }
            for (int i = 0; i < packs.Items.Count; i++)
            {
                var v = packs.Items[i];
                if (v == null || v.Type != JsonValue.Kind.Object)
                {
                    if (problems != null)
                        problems.Add("packs[" + i + "] is not an object, skipped");
                    continue;
                }
                var p = ContentPack.FromJson(v);
                if (string.IsNullOrEmpty(p.Id))
                {
                    if (problems != null)
                        problems.Add("packs[" + i + "] has no id, skipped");
                    continue;
                }
                result.Add(p);
            }
            return result;
        }

        /// <summary>權益授予時間允許的時鐘偏差（秒）；超出視為偽造/時鐘異常。</summary>
        public const long EntitlementClockSkewSeconds = 300;

        // 商店層寫入的權益來源白名單（v61）：未知來源 fail-closed 跳過，
        // 避免任意本機檔案條目冒充商店授權。dev/local 供開發與本機測試。
        static readonly HashSet<string> KnownEntitlementSources =
            new HashSet<string>(StringComparer.Ordinal)
            { "google-play", "app-store", "steam", "dev", "local" };

        /// <summary>
        /// 解析權益清單（舊呼叫端相容）：以目前 UTC 時間判定到期。
        /// </summary>
        public static HashSet<string> ParseEntitlements(string json)
        {
            return ParseEntitlements(json,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(), null);
        }

        /// <summary>
        /// 解析權益清單：{"entitlements":[...]} 或裸陣列，條目兩形（v61）：
        /// (1) 舊字串 "kaohsiung.bus168"（永久，向後相容）；
        /// (2) 商店紀錄 {"id":..., "source":"google-play|app-store|steam|dev|local",
        ///     "grantedAtUnix":..., "expiresAtUnix":...}——source 必填且須在白名單，
        ///     expiresAtUnix 有值須 &gt; nowUnix（訂閱/退款撤銷靠到期收回），
        ///     grantedAtUnix 不得晚於 nowUnix+偏差（防未來偽造）。
        /// 無效條目逐筆記入 problems 並跳過；壞 JSON 回空集合
        /// （付費包因此 BLOCKED，寧可不下載也不誤放行）。
        /// 注意：本機檔案本身可被裝置持有者竄改，真正的防偽靠商店
        /// receipt 伺服器驗證（Platform 層待接）；此處只做格式/時效紀律。
        /// </summary>
        public static HashSet<string> ParseEntitlements(
            string json, long nowUnix, List<string> problems)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(json)) return result;
            JsonValue root;
            try { root = JsonMini.Parse(json); }
            catch
            {
                if (problems != null) problems.Add("entitlements parse failed");
                return result;
            }
            if (root == null) return result;
            List<JsonValue> items = null;
            if (root.Type == JsonValue.Kind.Array) items = root.Items;
            else if (root.Type == JsonValue.Kind.Object)
            {
                var arr = root.Get("entitlements");
                if (arr != null && arr.Type == JsonValue.Kind.Array) items = arr.Items;
            }
            if (items == null)
            {
                if (problems != null) problems.Add("entitlements has no array");
                return result;
            }
            for (int i = 0; i < items.Count; i++)
            {
                var v = items[i];
                if (v == null) continue;
                if (v.Type == JsonValue.Kind.String)
                {
                    string legacy = (v.Str ?? "").Trim();
                    if (legacy.Length > 0) result.Add(legacy);
                    continue;
                }
                if (v.Type != JsonValue.Kind.Object) continue;
                string id = (v.GetString("id") ?? "").Trim();
                if (id.Length == 0)
                {
                    if (problems != null)
                        problems.Add("entitlements[" + i + "] record has no id, skipped");
                    continue;
                }
                string source = (v.GetString("source") ?? "").Trim();
                if (!KnownEntitlementSources.Contains(source))
                {
                    if (problems != null)
                        problems.Add("entitlement " + id + " unknown source '"
                            + source + "', skipped");
                    continue;
                }
                if (v.HasNumber("grantedAtUnix")
                    && v.GetNumber("grantedAtUnix")
                        > nowUnix + EntitlementClockSkewSeconds)
                {
                    if (problems != null)
                        problems.Add("entitlement " + id
                            + " granted in the future, skipped");
                    continue;
                }
                if (v.HasNumber("expiresAtUnix")
                    && v.GetNumber("expiresAtUnix") <= nowUnix)
                {
                    if (problems != null)
                        problems.Add("entitlement " + id + " expired, skipped");
                    continue;
                }
                result.Add(id);
            }
            return result;
        }

        /// <summary>
        /// 由 version.json 端點推導同目錄 catalog.json 端點
        /// （自測覆寫 KSIM_VERSION_URL 時 catalog 自動跟隨同一伺服器）。
        /// 無法推導（非 version.json 結尾）回 null，呼叫端跳過 catalog 檢查。
        /// </summary>
        public static string CatalogUrlFor(string versionUrl)
        {
            if (string.IsNullOrEmpty(versionUrl)) return null;
            string query = "";
            int q = versionUrl.IndexOf('?');
            string path = q >= 0 ? versionUrl.Substring(0, q) : versionUrl;
            if (q >= 0) query = versionUrl.Substring(q);
            const string leaf = "version.json";
            if (!path.EndsWith(leaf, StringComparison.Ordinal)) return null;
            return path.Substring(0, path.Length - leaf.Length)
                + "catalog.json" + query;
        }

        /// <summary>
        /// 隨 APK 內建的五包（與 update/catalog.json 一致）：
        /// 啟動時註冊進 ContentRegistry，規劃器才知道 DLC 的內建依賴已滿足，
        /// 不會把 kaohsiung.base 等誤判 missing-dependency。
        /// </summary>
        public static List<ContentPack> BuiltInPacks()
        {
            return new List<ContentPack>
            {
                BuiltIn("core", "核心程式", ContentPackKind.Core),
                BuiltIn("kaohsiung.base", "高雄市區地圖", ContentPackKind.CityMap, "core"),
                BuiltIn("kaohsiung.bus83", "公車83 一心自強幹線", ContentPackKind.Route, "kaohsiung.base"),
                BuiltIn("kaohsiung.mrt-red", "捷運紅線", ContentPackKind.Route, "kaohsiung.base"),
                BuiltIn("kaohsiung.audio-mrt", "捷運廣播音檔", ContentPackKind.Audio, "kaohsiung.mrt-red"),
            };
        }

        /// <summary>
        /// ContentPack → 下載器條目（v45 DLC 下載執行）：複用 v41 下載紀律
        /// （停滯中止/重試/sha256）與 v42 原子安裝，不另寫第二條下載路徑。
        /// DLC zip 契約：manifest 與每檔路徑須在 "&lt;packId&gt;/" 前綴下，
        /// 安裝至 ContentPacks 根後 ContentRegistry.ResolveFile(packId, rel)
        /// 才找得到；前綴由 InstallPack 的 requiredPrefix 強制檢查。
        /// </summary>
        public static RemoteDataPack ToRemoteDataPack(ContentPack pack)
        {
            if (pack == null) return null;
            return new RemoteDataPack
            {
                Id = pack.Id,
                Version = pack.Version,
                Url = pack.DownloadUrl ?? "",
                Sha256 = pack.Sha256 ?? "",
                SizeBytes = pack.SizeBytes,
            };
        }

        /// <summary>
        /// 合併已安裝版本：註冊表（內建包）與 ContentPacks/installed.json
        /// （已下載 DLC）取每包最高版。少了後者，已下載 DLC 每次啟動
        /// 都會被規劃器誤判缺失而重複下載（v45 修正）。
        /// </summary>
        public static Dictionary<string, int> MergeInstalled(
            IDictionary<string, int> registered,
            IDictionary<string, int> downloaded)
        {
            var result = new Dictionary<string, int>();
            MergeInto(result, registered);
            MergeInto(result, downloaded);
            return result;
        }

        static void MergeInto(Dictionary<string, int> result,
            IDictionary<string, int> source)
        {
            if (source == null) return;
            foreach (var kv in source)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                int old;
                if (!result.TryGetValue(kv.Key, out old) || kv.Value > old)
                    result[kv.Key] = kv.Value;
            }
        }

        /// <summary>
        /// 執行期依賴失敗傳播：規劃器假設排入的包都會下載成功，
        /// 實際執行時依賴包失敗/被跳過，被依賴者必須連帶跳過
        /// （呼叫端把跳過者也加入 failed，傳播自然遞移）。
        /// 回傳第一個失敗的依賴 id；無則 null。
        /// </summary>
        public static string FailedDependency(ContentPack pack,
            ICollection<string> failed)
        {
            if (pack == null || pack.Dependencies == null || failed == null)
                return null;
            foreach (string dep in pack.Dependencies)
                if (!string.IsNullOrEmpty(dep) && failed.Contains(dep))
                    return dep;
            return null;
        }

        static ContentPack BuiltIn(string id, string name, ContentPackKind kind,
            params string[] deps)
        {
            return new ContentPack
            {
                Id = id,
                DisplayName = name,
                Kind = kind,
                Version = 1,
                BuiltIn = true,
                Paid = false,
                Dependencies = deps,
            };
        }
    }
}
