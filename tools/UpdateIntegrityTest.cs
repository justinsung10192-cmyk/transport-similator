using System;
using System.IO;
using KaohsiungSim.Core;

/// <summary>UpdateIntegrity 純邏輯測試 harness（tools/update_integrity_test.py 以 Mono 編譯執行）。</summary>
public static class UpdateIntegrityTest
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    static string WriteFakeApk(string dir, string name, long bytes, bool pk)
    {
        string path = Path.Combine(dir, name);
        using (var fs = File.Create(path))
        {
            fs.WriteByte(pk ? (byte)'P' : (byte)'<');
            fs.WriteByte(pk ? (byte)'K' : (byte)'h');
            fs.SetLength(bytes);
        }
        return path;
    }

    public static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(),
            "update-integrity-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            long size = UpdateIntegrity.MinApkBytes + 1024;
            string apk = WriteFakeApk(dir, "ok.apk", size, true);
            string sha;
            using (var fs = File.OpenRead(apk))
                sha = UpdateIntegrity.Sha256Hex(fs);

            // 1. 正規化：大小寫/空白容忍，壞格式回 null
            Check("normalize", UpdateIntegrity.NormalizeSha256(
                    "  " + sha.ToUpperInvariant() + " ") == sha
                && UpdateIntegrity.NormalizeSha256("xyz") == null
                && UpdateIntegrity.NormalizeSha256(
                    new string('g', 64)) == null
                && UpdateIntegrity.NormalizeSha256(null) == null);

            // 2. 完整驗證通過（雜湊+大小皆符）
            Check("verify-ok", UpdateIntegrity.VerifyApkFile(
                apk, sha, size) == null);

            // 3. 舊 manifest 無雜湊/大小：相容放行
            Check("legacy-manifest", UpdateIntegrity.VerifyApkFile(
                apk, null, 0) == null
                && UpdateIntegrity.VerifyApkFile(apk, "", -1) == null);

            // 4. 雜湊不符 / 大小不符 / 雜湊格式錯誤皆擋下
            string other = (sha[0] == '0' ? '1' : '0') + sha.Substring(1);
            Check("hash-mismatch", UpdateIntegrity.VerifyApkFile(
                apk, other, size) != null);
            Check("size-mismatch", UpdateIntegrity.VerifyApkFile(
                apk, sha, size + 1) != null);
            Check("bad-hash-format", UpdateIntegrity.VerifyApkFile(
                apk, "not-a-hash", size) != null);

            // 5. 截斷小檔與錯誤頁（非 PK）擋下
            string small = WriteFakeApk(dir, "small.apk", 1024, true);
            Check("truncated", UpdateIntegrity.VerifyApkFile(
                small, null, 0) != null);
            string html = WriteFakeApk(dir, "error.apk", size, false);
            Check("not-apk", UpdateIntegrity.VerifyApkFile(
                html, null, 0) != null);

            // 6. v67 瘦身迴歸：v66 實際大小 32,102,812B（<舊 50MB 下限）
            //    帶精確大小+雜湊必須通過；更小的包同理以 manifest 為準，
            //    但無大小資訊的舊 manifest 小檔仍擋下。
            string slim = WriteFakeApk(dir, "slim.apk", 32102812L, true);
            string slimSha;
            using (var fs = File.OpenRead(slim))
                slimSha = UpdateIntegrity.Sha256Hex(fs);
            Check("slim-v66-size", UpdateIntegrity.VerifyApkFile(
                slim, slimSha, 32102812L) == null);
            string tiny = WriteFakeApk(dir, "tiny.apk", 2L * 1024 * 1024, true);
            string tinySha;
            using (var fs = File.OpenRead(tiny))
                tinySha = UpdateIntegrity.Sha256Hex(fs);
            Check("manifest-size-authoritative",
                UpdateIntegrity.VerifyApkFile(
                    tiny, tinySha, 2L * 1024 * 1024) == null
                && UpdateIntegrity.VerifyApkFile(tiny, null, 0) != null);

            // 7. 檔案不存在不丟例外
            Check("missing", UpdateIntegrity.VerifyApkFile(
                Path.Combine(dir, "nope.apk"), sha, size) != null);

            Console.WriteLine(failures == 0 ? "ALL PASS"
                : failures + " FAILURES");
            return failures == 0 ? 0 : 1;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
