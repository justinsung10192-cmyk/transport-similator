using System;
using System.Collections.Generic;
using System.Text;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 後端簽章 verdict（ksim-verdict-v1，契約見 Docs/STORE_VERDICT_SIGNING.md）。
    /// Signature 為後端 Ed25519 私鑰對 CanonicalPayload 的簽章（base64）；
    /// 遊戲端只內嵌公鑰驗簽，絕不可內嵌 HMAC 共用密鑰（APK 可拆出偽造）。
    /// </summary>
    public sealed class SignedVerdict
    {
        public string Source;
        public string PackId;
        public string TransactionId;
        public bool Revoked;
        public long GrantedAtUnix;
        public long? ExpiresAtUnix; // null = 買斷永久
        public long IssuedAtUnix;
        public string Nonce;
        public string SignatureBase64;
    }

    /// <summary>
    /// 驗簽抽象：正式接線時注入 Ed25519 公鑰實作（評估套件授權/體積後選型，
    /// 先不花錢）。回傳 false 或丟例外都視為驗簽失敗（fail-closed）。
    /// </summary>
    public interface IVerdictSignatureVerifier
    {
        bool Verify(byte[] canonicalPayload, string signatureBase64);
    }

    /// <summary>
    /// 已用 nonce 的有界 FIFO 快取（防重放）。容量上限避免無限成長；
    /// 淘汰最舊者——舊 verdict 本身也受 issuedAt ±300s 時效保護，
    /// 被淘汰的 nonce 無法靠重送舊 verdict 復活。Serialize/Restore 供
    /// Platform 層落檔（每行一個 nonce），Restore 對壞行 fail-closed 略過
    /// 但保留其餘合法行，且不超過容量。
    /// </summary>
    public sealed class NonceReplayCache
    {
        public const int DefaultCapacity = 512;
        private readonly int _capacity;
        private readonly Queue<string> _order = new Queue<string>();
        private readonly HashSet<string> _seen =
            new HashSet<string>(StringComparer.Ordinal);

        public NonceReplayCache(int capacity)
        {
            _capacity = capacity > 0 ? capacity : DefaultCapacity;
        }

        public int Count { get { return _seen.Count; } }

        public bool Contains(string nonce)
        {
            return nonce != null && _seen.Contains(nonce);
        }

        /// <summary>記錄 nonce；已存在回 false（重放），新增成功回 true。</summary>
        public bool TryRecord(string nonce)
        {
            if (!VerdictGuard.IsValidNonce(nonce)) return false;
            if (_seen.Contains(nonce)) return false;
            _seen.Add(nonce);
            _order.Enqueue(nonce);
            while (_order.Count > _capacity)
                _seen.Remove(_order.Dequeue());
            return true;
        }

        public string Serialize()
        {
            return string.Join("\n", _order.ToArray());
        }

        public static NonceReplayCache Restore(string text, int capacity)
        {
            var cache = new NonceReplayCache(capacity);
            if (string.IsNullOrEmpty(text)) return cache;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                cache.TryRecord(lines[i].Trim());
            return cache;
        }
    }

    /// <summary>
    /// 簽章 verdict 的遊戲端守門純邏輯（無 UnityEngine 依賴，2026-12-15）。
    /// 順序：欄位驗證 → canonical payload → 驗簽 → issuedAt 時效
    /// （±300s，沿用 v61 clock skew）→ nonce 防重放。任一步失敗回 null：
    /// 不授予、也不移除既有權益（與 v62 ParseVerdict 一致）。
    /// nonce 只在全部通過後才記錄，避免攻擊者用壞簽章燒掉合法 nonce。
    /// 通過後回 StoreVerdict，交 v62 ApplyVerdict 落檔；本層不寫檔。
    /// </summary>
    public static class VerdictGuard
    {
        public const string Schema = "ksim-verdict-v1";
        public const int ClockSkewSeconds = 300;
        public const int MinNonceLength = 16;
        public const int MaxNonceLength = 64;
        public const int MaxSignatureBase64Length = 256;

        public static bool IsValidNonce(string nonce)
        {
            if (string.IsNullOrEmpty(nonce)
                || nonce.Length < MinNonceLength
                || nonce.Length > MaxNonceLength)
                return false;
            for (int i = 0; i < nonce.Length; i++)
            {
                char c = nonce[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                    || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>
        /// canonical payload：固定欄位序、UTF-8、LF 分隔、尾端 LF，
        /// 與 tools/verdict_signing.py 逐位元一致。任一欄位不合規回 null。
        /// </summary>
        public static byte[] CanonicalPayload(SignedVerdict v)
        {
            if (v == null) return null;
            if (!StoreReceiptLogic.IsStoreSource(v.Source)) return null;
            if (!StoreReceiptLogic.IsValidId(v.PackId)) return null;
            if (!StoreReceiptLogic.IsValidId(v.TransactionId)) return null;
            if (!IsValidNonce(v.Nonce)) return null;
            if (v.GrantedAtUnix < 0 || v.IssuedAtUnix < 0) return null;
            if (v.ExpiresAtUnix.HasValue && v.ExpiresAtUnix.Value < 0)
                return null;
            var sb = new StringBuilder();
            sb.Append(Schema).Append('\n');
            sb.Append(v.Source).Append('\n');
            sb.Append(v.PackId).Append('\n');
            sb.Append(v.TransactionId).Append('\n');
            sb.Append(v.Revoked ? "revoked=1" : "revoked=0").Append('\n');
            sb.Append("grantedAtUnix=").Append(v.GrantedAtUnix).Append('\n');
            sb.Append("expiresAtUnix=");
            if (v.ExpiresAtUnix.HasValue) sb.Append(v.ExpiresAtUnix.Value);
            sb.Append('\n');
            sb.Append("issuedAtUnix=").Append(v.IssuedAtUnix).Append('\n');
            sb.Append("nonce=").Append(v.Nonce).Append('\n');
            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        /// <summary>
        /// 驗簽＋時效＋防重放全通過才回 StoreVerdict，否則 null。
        /// verifier/cache 為 null 一律拒絕（未接線時不授予，fail-closed）。
        /// </summary>
        public static StoreVerdict TryAccept(SignedVerdict v, long nowUnix,
            IVerdictSignatureVerifier verifier, NonceReplayCache cache)
        {
            if (verifier == null || cache == null) return null;
            if (v == null || string.IsNullOrEmpty(v.SignatureBase64)
                || v.SignatureBase64.Length > MaxSignatureBase64Length)
                return null;
            byte[] payload = CanonicalPayload(v);
            if (payload == null) return null;
            bool verified;
            try { verified = verifier.Verify(payload, v.SignatureBase64); }
            catch { return null; }
            if (!verified) return null;
            long skew = nowUnix - v.IssuedAtUnix;
            if (skew > ClockSkewSeconds || skew < -ClockSkewSeconds)
                return null;
            if (!cache.TryRecord(v.Nonce)) return null;
            return new StoreVerdict
            {
                PackId = v.PackId,
                Source = v.Source,
                // 與 v62 ParseVerdict 一致：已撤銷或已到期不授予。
                Granted = !v.Revoked && (!v.ExpiresAtUnix.HasValue
                    || v.ExpiresAtUnix.Value > nowUnix),
                Revoked = v.Revoked,
                GrantedAtUnix = v.GrantedAtUnix,
                ExpiresAtUnix = v.ExpiresAtUnix,
            };
        }
    }
}
