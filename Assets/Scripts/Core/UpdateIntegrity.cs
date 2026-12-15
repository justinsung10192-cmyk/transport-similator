using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v55 更新包完整性驗證（純邏輯，無 UnityEngine 依賴，
    /// 見 tools/update_integrity_test.py）。
    ///
    /// 背景：v40 修復卡 0% 後只驗「夠大且 PK 開頭」，轉址到
    /// 錯誤但夠大的檔案、或下載截斷仍可能送進系統安裝器才失敗，
    /// 使用者無從分辨。v55 起 version.json 可帶 apkSha256 與
    /// apkSizeBytes（tools/publish_update.sh 由本機 APK 自動計算），
    /// 下載後逐位元組驗證才開啟安裝。
    ///
    /// 相容規則（誠實標註）：
    /// - manifest 無雜湊/大小（舊版 v38 形狀）：維持大小下限檢查放行，
    ///   不讓舊 manifest 擋死更新；完整性保證僅在新 manifest 生效。
    /// - manifest 有雜湊但格式錯誤：fail closed（視為發布錯誤，
    ///   不安裝未驗證檔案），錯誤訊息明示是 manifest 問題。
    /// - v67 修復瘦身回歸：v66 APK 瘦身至 32MB 後，舊 50MB 下限會把
    ///   正常更新包誤判「不完整」而永遠裝不了。manifest 有精確大小
    ///   時以大小+雜湊為準、不套下限（未來再瘦身也不擋）；下限只
    ///   用於無大小資訊的舊 manifest，並降至 10MiB。
    /// </summary>
    public static class UpdateIntegrity
    {
        public const long MinApkBytes = 10L * 1024 * 1024;

        /// <summary>正規化 SHA-256 hex：64 位十六進位回小寫，否則 null。</summary>
        public static string NormalizeSha256(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string v = value.Trim().ToLowerInvariant();
            if (v.Length != 64) return null;
            for (int i = 0; i < v.Length; i++)
            {
                char c = v[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex) return null;
            }
            return v;
        }

        /// <summary>串流計算 SHA-256 hex（小寫）；串流自目前位置讀到結尾。</summary>
        public static string Sha256Hex(Stream stream)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>
        /// 驗證已下載 APK。回 null 表示通過，否則回使用者可讀的
        /// 失敗原因。expectedSizeBytes &lt;= 0 表示 manifest 未提供。
        /// </summary>
        public static string VerifyApkFile(string path,
            string expectedSha256, long expectedSizeBytes)
        {
            long len;
            try { len = new FileInfo(path).Length; }
            catch (Exception) { return "下載檔案不存在或無法讀取"; }
            if (expectedSizeBytes <= 0 && len <= MinApkBytes)
                return "下載檔案不完整（"
                    + (len / 1048576f).ToString("0.0") + " MB）";
            if (expectedSizeBytes > 0 && len != expectedSizeBytes)
                return "下載大小不符（預期 "
                    + (expectedSizeBytes / 1048576f).ToString("0.0")
                    + " MB，實際 " + (len / 1048576f).ToString("0.0")
                    + " MB），檔案可能已損壞或連結已失效";
            bool hasHash = !string.IsNullOrEmpty(expectedSha256);
            string want = NormalizeSha256(expectedSha256);
            if (hasHash && want == null)
                return "更新資訊格式錯誤（雜湊值無效），請稍後再試";
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    if (fs.ReadByte() != 'P' || fs.ReadByte() != 'K')
                        return "下載內容不是安裝包，連結可能已失效";
                    if (want == null) return null; // 舊 manifest 相容放行
                    fs.Position = 0;
                    string got = Sha256Hex(fs);
                    if (got != want)
                        return "下載檔案驗證失敗（雜湊不符），"
                            + "檔案可能已損壞或連結已失效";
                }
            }
            catch (Exception)
            {
                return "下載檔案無法讀取驗證";
            }
            return null;
        }
    }
}
