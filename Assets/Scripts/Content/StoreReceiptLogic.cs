using System;
using System.Collections.Generic;
using System.Text;
using KaohsiungSim.Core;

namespace KaohsiungSim.Content
{
    /// <summary>伺服器驗證結論（v62）。Granted 才可寫入權益；Revoked 須移除。</summary>
    public sealed class StoreVerdict
    {
        public string PackId;
        public string Source;
        public bool Granted;
        public bool Revoked;
        public long GrantedAtUnix;
        public long? ExpiresAtUnix; // null = 買斷永久
    }

    /// <summary>
    /// 商店 receipt 伺服器驗證契約的純邏輯（無 UnityEngine 依賴，v62）。
    /// 安全邊界：本機 receipt/token 本身永遠不授予權益——裝置持有者可偽造
    /// 任何本機資料；只有自家後端向 Google Play / App Store / Steam 驗證後
    /// 回傳的 verdict（verified=true 且 packId/source 與請求相符）才可寫入
    /// entitlements.json（格式見 CatalogLogic.ParseEntitlements v61）。
    /// 後端與商店帳號尚未接線（需使用者帳號/付費決策，未接線前付費 DLC
    /// 不應正式販售）；本層先定契約與 fail-closed 解析，Platform 層之後
    /// 只負責拿 receipt、POST 請求、把 verdict 交給 ApplyVerdict 落檔。
    /// token 只進請求 body，絕不可寫入 log（呼叫端責任，problems 不含 token）。
    /// </summary>
    public static class StoreReceiptLogic
    {
        public const int MinReceiptTokenLength = 16;
        public const int MaxReceiptTokenLength = 8192;
        public const int MaxIdLength = 128;

        /// <summary>可由商店伺服器驗證的來源（dev/local 不是商店，不在此列）。</summary>
        public static bool IsStoreSource(string source)
        {
            return source == "google-play" || source == "app-store"
                || source == "steam";
        }

        /// <summary>pack/product/transaction id 字元集（小寫英數與 . _ -）。</summary>
        public static bool IsValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength)
                return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '_' || c == '-';
                if (!ok) return false;
            }
            return id[0] != '.' && id[id.Length - 1] != '.'
                && id.IndexOf("..", StringComparison.Ordinal) < 0;
        }

        /// <summary>
        /// 組驗證請求 JSON（POST 給自家後端）。任一欄位不合規回 null 並記
        /// problems（不含 token 內容）；呼叫端不得在 null 時自行授予。
        /// </summary>
        public static string BuildVerificationRequest(string source,
            string packId, string productId, string transactionId,
            string receiptToken, List<string> problems)
        {
            bool ok = true;
            if (!IsStoreSource(source))
            { Add(problems, "receipt request unknown store source"); ok = false; }
            if (!IsValidId(packId))
            { Add(problems, "receipt request invalid packId"); ok = false; }
            if (!IsValidId(productId))
            { Add(problems, "receipt request invalid productId"); ok = false; }
            if (!IsValidId(transactionId))
            { Add(problems, "receipt request invalid transactionId"); ok = false; }
            if (!IsValidToken(receiptToken))
            { Add(problems, "receipt request invalid receipt token"); ok = false; }
            if (!ok) return null;
            var sb = new StringBuilder();
            sb.Append("{\"source\":").Append(Quote(source));
            sb.Append(",\"packId\":").Append(Quote(packId));
            sb.Append(",\"productId\":").Append(Quote(productId));
            sb.Append(",\"transactionId\":").Append(Quote(transactionId));
            sb.Append(",\"receiptToken\":").Append(Quote(receiptToken));
            sb.Append('}');
            return sb.ToString();
        }

        static bool IsValidToken(string token)
        {
            if (string.IsNullOrEmpty(token)
                || token.Length < MinReceiptTokenLength
                || token.Length > MaxReceiptTokenLength) return false;
            for (int i = 0; i < token.Length; i++)
                if (char.IsWhiteSpace(token[i]) || char.IsControl(token[i]))
                    return false;
            return true;
        }

        /// <summary>
        /// 解析後端 verdict：{"verified":true,"packId":...,"source":...,
        /// "grantedAtUnix":...,"expiresAtUnix":...,"revoked":false}。
        /// fail-closed：verified 非布林 true、packId/source 與請求不符、
        /// grantedAtUnix 在未來（超偏差）、型別錯誤一律回 null（不授予、
        /// 也不移除——網路/後端異常不應誤收回已購權益）。
        /// revoked=true 或 expiresAtUnix &lt;= now 回 Granted=false 的
        /// verdict，交 ApplyVerdict 移除同來源紀錄（退款/訂閱到期）。
        /// grantedAtUnix 缺省以 now 計（後端應提供，缺省不阻擋已驗證購買）。
        /// </summary>
        public static StoreVerdict ParseVerdict(string json,
            string expectedSource, string expectedPackId, long nowUnix,
            List<string> problems)
        {
            JsonValue root = null;
            try { root = JsonMini.Parse(json); } catch { }
            if (root == null || root.Type != JsonValue.Kind.Object)
            { Add(problems, "verdict is not an object"); return null; }
            var verified = root.Get("verified");
            if (verified == null || verified.Type != JsonValue.Kind.Bool
                || !verified.Bool)
            { Add(problems, "verdict not verified"); return null; }
            string source = (root.GetString("source") ?? "").Trim();
            string packId = (root.GetString("packId") ?? "").Trim();
            if (!IsStoreSource(source) || source != expectedSource)
            { Add(problems, "verdict source mismatch"); return null; }
            if (!IsValidId(packId) || packId != expectedPackId)
            { Add(problems, "verdict packId mismatch"); return null; }
            var revokedNode = root.Get("revoked");
            if (revokedNode != null && revokedNode.Type != JsonValue.Kind.Bool)
            { Add(problems, "verdict revoked is not a bool"); return null; }
            bool revoked = revokedNode != null && revokedNode.Bool;
            long grantedAt = root.HasNumber("grantedAtUnix")
                ? (long)root.GetNumber("grantedAtUnix") : nowUnix;
            if (grantedAt > nowUnix + CatalogLogic.EntitlementClockSkewSeconds)
            { Add(problems, "verdict granted in the future"); return null; }
            long? expiresAt = root.HasNumber("expiresAtUnix")
                ? (long)root.GetNumber("expiresAtUnix") : (long?)null;
            bool expired = expiresAt.HasValue && expiresAt.Value <= nowUnix;
            return new StoreVerdict
            {
                PackId = packId,
                Source = source,
                Granted = !revoked && !expired,
                Revoked = revoked || expired,
                GrantedAtUnix = grantedAt,
                ExpiresAtUnix = expiresAt,
            };
        }

        /// <summary>
        /// 把 verdict 套用到既有 entitlements.json 內容，回新內容。
        /// Granted：同 packId+source 舊紀錄先移除再寫新紀錄（續訂更新到期）。
        /// Revoked/到期：只移除同 packId+source（其他來源的同包權益保留）。
        /// verdict 為 null（未驗證/異常）原樣回傳既有內容，不動檔。
        /// 既有壞 JSON 視為空清單重建（與 ParseEntitlements 的 fail-closed
        /// 一致：壞檔本來就沒有效權益）；舊字串條目與其他紀錄原樣保留
        /// （紀錄只保留 id/source/grantedAtUnix/expiresAtUnix 四欄）。
        /// </summary>
        public static string ApplyVerdict(string existingJson,
            StoreVerdict verdict, List<string> problems)
        {
            if (verdict == null) return existingJson;
            var kept = new List<string>();
            JsonValue root = null;
            try { root = JsonMini.Parse(existingJson); } catch { }
            List<JsonValue> items = null;
            if (root != null && root.Type == JsonValue.Kind.Array)
                items = root.Items;
            else if (root != null && root.Type == JsonValue.Kind.Object)
            {
                var arr = root.Get("entitlements");
                if (arr != null && arr.Type == JsonValue.Kind.Array)
                    items = arr.Items;
            }
            if (items == null && !string.IsNullOrEmpty(existingJson))
                Add(problems, "existing entitlements unreadable, rebuilt");
            if (items != null)
            {
                foreach (var v in items)
                {
                    if (v == null) continue;
                    if (v.Type == JsonValue.Kind.String)
                    {
                        string legacy = (v.Str ?? "").Trim();
                        if (legacy.Length > 0) kept.Add(Quote(legacy));
                        continue;
                    }
                    if (v.Type != JsonValue.Kind.Object) continue;
                    string id = (v.GetString("id") ?? "").Trim();
                    string src = (v.GetString("source") ?? "").Trim();
                    if (id.Length == 0) continue;
                    if (id == verdict.PackId && src == verdict.Source)
                        continue; // 由新 verdict 取代/移除
                    kept.Add(RecordJson(id, src,
                        v.HasNumber("grantedAtUnix")
                            ? (long)v.GetNumber("grantedAtUnix") : (long?)null,
                        v.HasNumber("expiresAtUnix")
                            ? (long)v.GetNumber("expiresAtUnix") : (long?)null));
                }
            }
            if (verdict.Granted)
                kept.Add(RecordJson(verdict.PackId, verdict.Source,
                    verdict.GrantedAtUnix, verdict.ExpiresAtUnix));
            return "{\"entitlements\":[" + string.Join(",", kept.ToArray()) + "]}";
        }

        static string RecordJson(string id, string source,
            long? grantedAt, long? expiresAt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"id\":").Append(Quote(id));
            sb.Append(",\"source\":").Append(Quote(source));
            if (grantedAt.HasValue)
                sb.Append(",\"grantedAtUnix\":").Append(grantedAt.Value);
            if (expiresAt.HasValue)
                sb.Append(",\"expiresAtUnix\":").Append(expiresAt.Value);
            sb.Append('}');
            return sb.ToString();
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        static void Add(List<string> problems, string message)
        {
            if (problems != null) problems.Add(message);
        }
    }
}
