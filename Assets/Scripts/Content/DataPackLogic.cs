using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using KaohsiungSim.Core;

namespace KaohsiungSim.Content
{
    /// <summary>version.json dataPacks 條目（map/audio 獨立資料包）。</summary>
    public sealed class RemoteDataPack
    {
        public string Id;
        public int Version;
        public string Url;
        public string Sha256;
        public long SizeBytes;
    }

    /// <summary>
    /// 資料包純邏輯（無 UnityEngine 依賴，可獨立驗證）：
    /// 遠端清單解析、增量規劃（缺失/過舊才下）、sha256 驗證、
    /// zip 解壓（stored/deflate、CRC 檢查、zip-slip 防護）、原子安裝。
    /// zip 自行解析 central directory，不依賴 System.IO.Compression.ZipFile
    /// （IL2CPP 平台支援不一）；deflate 用 DeflateStream。
    /// </summary>
    public static class DataPackLogic
    {
        public static List<RemoteDataPack> ParseRemotePacks(string versionJson)
        {
            var result = new List<RemoteDataPack>();
            JsonValue root = JsonMini.Parse(versionJson);
            var packs = root != null ? root.GetArray("dataPacks") : null;
            if (packs == null) return result;
            foreach (var v in packs)
            {
                var p = new RemoteDataPack
                {
                    Id = v.GetString("id", ""),
                    Version = (int)v.GetNumber("version", 0),
                    Url = v.GetString("url", ""),
                    Sha256 = v.GetString("sha256", ""),
                    SizeBytes = (long)v.GetNumber("sizeBytes", 0),
                };
                if (!string.IsNullOrEmpty(p.Id) && p.Version > 0) result.Add(p);
            }
            return result;
        }

        /// <summary>增量規劃：只下缺失或版本較舊、且有下載連結的包。
        /// decisions 記錄每包判定（自測證據/除錯用）。</summary>
        public static List<RemoteDataPack> PlanDownloads(
            List<RemoteDataPack> remote, Dictionary<string, int> installed,
            List<string> decisions)
        {
            var plan = new List<RemoteDataPack>();
            foreach (var p in remote)
            {
                int local = 0;
                bool has = installed != null && installed.TryGetValue(p.Id, out local);
                if (!has) local = 0;
                if (string.IsNullOrEmpty(p.Url))
                {
                    if (decisions != null)
                        decisions.Add(p.Id + " v" + p.Version + " SKIP no-url local=v" + local);
                }
                else if (!has || p.Version > local)
                {
                    plan.Add(p);
                    if (decisions != null)
                        decisions.Add(p.Id + " v" + p.Version + " DOWNLOAD local=v" + local);
                }
                else if (decisions != null)
                {
                    decisions.Add(p.Id + " v" + p.Version + " SKIP up-to-date local=v" + local);
                }
            }
            return plan;
        }

        public static string Sha256OfFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static Dictionary<string, int> ReadInstalled(string root)
        {
            var result = new Dictionary<string, int>();
            string path = Path.Combine(root, "installed.json");
            try
            {
                if (!File.Exists(path)) return result;
                JsonValue v = JsonMini.Parse(File.ReadAllText(path));
                if (v != null && v.Fields != null)
                    foreach (var kv in v.Fields)
                        if (kv.Value.Type == JsonValue.Kind.Number)
                            result[kv.Key] = (int)kv.Value.Number;
            }
            catch { /* 損壞視同未安裝，重新下載 */ }
            return result;
        }

        public static void WriteInstalled(string root, Dictionary<string, int> installed)
        {
            Directory.CreateDirectory(root);
            var sb = new StringBuilder("{");
            bool first = true;
            foreach (var kv in installed)
            {
                if (!first) sb.Append(",");
                first = false;
                sb.Append("\"").Append(kv.Key).Append("\":").Append(kv.Value);
            }
            sb.Append("}");
            string tmp = Path.Combine(root, "installed.json.tmp");
            File.WriteAllText(tmp, sb.ToString());
            string dst = Path.Combine(root, "installed.json");
            if (File.Exists(dst)) File.Delete(dst);
            File.Move(tmp, dst);
        }

        /// <summary>
        /// 安裝已驗證 sha256 的 zip（原子性，v42）：
        /// 1) 解壓至暫存目錄，核對 manifest id/version 與每檔 size/sha256，
        ///    此階段完全不動既有安裝；
        /// 2) 將被覆蓋檔、舊版獨有（stale）檔與舊 manifest 先搬入備份目錄；
        /// 3) 搬入新檔並保存新 manifest；任一步失敗回滾備份，
        ///    既有安裝保持原狀（離線用舊包照常遊玩）。
        /// 回傳解壓檔案數。
        /// </summary>
        /// <param name="requiredPrefix">非空時 manifest 每檔路徑須以此前綴開頭
        /// （DLC 包用 "&lt;packId&gt;/"，見 CatalogLogic.ToRemoteDataPack）；
        /// 不符在動既有安裝前拒裝。map/audio 資料包不傳此參數。</param>
        public static int InstallPack(string zipPath, RemoteDataPack pack, string root,
            string requiredPrefix = null)
        {
            Directory.CreateDirectory(root);
            string tmpDir = Path.Combine(root, ".tmp-" + pack.Id);
            string bakDir = Path.Combine(root, ".backup-" + pack.Id);
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            if (Directory.Exists(bakDir)) Directory.Delete(bakDir, true);
            Directory.CreateDirectory(tmpDir);
            // 回滾簿記：已放入的新檔（失敗時刪除）、備份檔 rel→原位（失敗時還原）
            var placed = new List<string>();
            var backedUp = new List<string>();
            string manifestRel = ".manifests/" + pack.Id + ".json";
            bool committed = false;
            try
            {
                int count = ExtractZip(zipPath, tmpDir);
                string manifestPath = Path.Combine(tmpDir, "manifest.json");
                if (!File.Exists(manifestPath))
                    throw new InvalidDataException(pack.Id + " 缺 manifest.json");
                JsonValue m = JsonMini.Parse(File.ReadAllText(manifestPath));
                string mid = m != null ? m.GetString("id", "") : "";
                int mver = m != null ? (int)m.GetNumber("version", 0) : 0;
                if (mid != pack.Id || mver != pack.Version)
                    throw new InvalidDataException(pack.Id + " manifest 不符: "
                        + mid + " v" + mver);
                VerifyManifestFiles(m, tmpDir, pack.Id);
                if (!string.IsNullOrEmpty(requiredPrefix))
                {
                    var declared = ManifestFileSet(m);
                    if (declared.Count == 0)
                        throw new InvalidDataException(pack.Id
                            + " manifest 無檔案清單（DLC 包必須宣告）");
                    foreach (string rel in declared)
                        if (!rel.StartsWith(requiredPrefix, StringComparison.Ordinal))
                            throw new InvalidDataException(pack.Id
                                + " 檔案不在 " + requiredPrefix + " 前綴下: " + rel);
                }

                string manifestDir = Path.Combine(root, ".manifests");
                Directory.CreateDirectory(manifestDir);
                string oldManifestPath = Path.Combine(manifestDir, pack.Id + ".json");
                var newFiles = ManifestFileSet(m);
                var staleFiles = new List<string>();
                if (File.Exists(oldManifestPath))
                {
                    try
                    {
                        JsonValue old = JsonMini.Parse(File.ReadAllText(oldManifestPath));
                        foreach (string rel in ManifestFileSet(old))
                            if (!newFiles.Contains(rel)) staleFiles.Add(rel);
                    }
                    catch { /* 舊 manifest 損壞不擋安裝 */ }
                }

                // 備份階段：覆蓋檔 + stale 檔 + 舊 manifest 全部先搬走
                Directory.CreateDirectory(bakDir);
                foreach (string rel in newFiles) BackupIfExists(root, bakDir, rel, backedUp);
                foreach (string rel in staleFiles) BackupIfExists(root, bakDir, rel, backedUp);
                BackupIfExists(root, bakDir, manifestRel, backedUp);

                // 放入階段
                foreach (string src in Directory.GetFiles(tmpDir, "*", SearchOption.AllDirectories))
                {
                    string rel = src.Substring(tmpDir.Length + 1)
                        .Replace(Path.DirectorySeparatorChar, '/');
                    if (rel == "manifest.json") continue;
                    string dst = SafeCombine(root, rel);
                    if (dst == null) throw new InvalidDataException("非法路徑 " + rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(src, dst);
                    placed.Add(rel);
                }
                File.Copy(manifestPath, oldManifestPath, true);
                placed.Add(manifestRel);
                committed = true;
                return count;
            }
            catch
            {
                if (!committed) Rollback(root, bakDir, placed, backedUp);
                throw;
            }
            finally
            {
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); }
                catch { }
                try { if (Directory.Exists(bakDir)) Directory.Delete(bakDir, true); }
                catch { }
            }
        }

        static void BackupIfExists(string root, string bakDir, string rel,
            List<string> backedUp)
        {
            if (backedUp.Contains(rel)) return;
            string src = SafeCombine(root, rel);
            if (src == null || !File.Exists(src)) return;
            string dst = SafeCombine(bakDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Move(src, dst);
            backedUp.Add(rel);
        }

        static void Rollback(string root, string bakDir,
            List<string> placed, List<string> backedUp)
        {
            foreach (string rel in placed)
            {
                try
                {
                    string dst = SafeCombine(root, rel);
                    if (dst != null && File.Exists(dst)) File.Delete(dst);
                }
                catch { }
            }
            foreach (string rel in backedUp)
            {
                try
                {
                    string src = SafeCombine(bakDir, rel);
                    string dst = SafeCombine(root, rel);
                    if (src == null || dst == null || !File.Exists(src)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(src, dst);
                }
                catch { }
            }
        }

        /// <summary>manifest 每檔核對：檔案須存在於暫存目錄且 size/sha256 相符
        /// （manifest 未提供 sha256 的舊包只核對存在與 size）。</summary>
        static void VerifyManifestFiles(JsonValue manifest, string tmpDir, string packId)
        {
            var files = manifest != null ? manifest.GetArray("files") : null;
            if (files == null) return;
            foreach (var f in files)
            {
                string rel = f.GetString("path", "");
                if (string.IsNullOrEmpty(rel)) continue;
                string path = SafeCombine(tmpDir, rel);
                if (path == null || !File.Exists(path))
                    throw new InvalidDataException(packId + " manifest 檔案缺失: " + rel);
                long size = (long)f.GetNumber("sizeBytes", -1);
                if (size >= 0 && new FileInfo(path).Length != size)
                    throw new InvalidDataException(packId + " 檔案大小不符: " + rel);
                string sha = f.GetString("sha256", "");
                if (!string.IsNullOrEmpty(sha)
                    && !string.Equals(Sha256OfFile(path), sha,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(packId + " 檔案 sha256 不符: " + rel);
            }
        }

        static HashSet<string> ManifestFileSet(JsonValue manifest)
        {
            var set = new HashSet<string>();
            var files = manifest != null ? manifest.GetArray("files") : null;
            if (files != null)
                foreach (var f in files)
                {
                    string p = f.GetString("path", "");
                    if (!string.IsNullOrEmpty(p)) set.Add(p);
                }
            return set;
        }

        /// <summary>root 內安全合併：拒絕 .. 與絕對路徑（zip-slip）。</summary>
        public static string SafeCombine(string root, string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            string rel = relativePath.Replace('\\', '/');
            if (rel.StartsWith("/") || rel.Contains(":")) return null;
            foreach (string part in rel.Split('/'))
                if (part == "..") return null;
            string full = Path.GetFullPath(Path.Combine(root,
                rel.Replace('/', Path.DirectorySeparatorChar)));
            string rootFull = Path.GetFullPath(root);
            if (!full.StartsWith(rootFull + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal) && full != rootFull) return null;
            return full;
        }

        /// <summary>最小 zip 解壓：central directory 定位、stored/deflate、CRC32 驗證。</summary>
        public static int ExtractZip(string zipPath, string destDir)
        {
            byte[] data = File.ReadAllBytes(zipPath);
            int eocd = FindEndOfCentralDirectory(data);
            if (eocd < 0) throw new InvalidDataException("非 zip 檔（無 EOCD）");
            int total = ReadU16(data, eocd + 10);
            int cdOffset = (int)ReadU32(data, eocd + 16);
            int pos = cdOffset;
            int extracted = 0;
            for (int i = 0; i < total; i++)
            {
                if (ReadU32(data, pos) != 0x02014b50)
                    throw new InvalidDataException("central directory 損壞 @" + pos);
                int method = ReadU16(data, pos + 10);
                uint crc = ReadU32(data, pos + 16);
                int compSize = (int)ReadU32(data, pos + 20);
                int nameLen = ReadU16(data, pos + 28);
                int extraLen = ReadU16(data, pos + 30);
                int commentLen = ReadU16(data, pos + 32);
                int localOffset = (int)ReadU32(data, pos + 42);
                string name = Encoding.UTF8.GetString(data, pos + 46, nameLen);
                pos += 46 + nameLen + extraLen + commentLen;
                if (name.EndsWith("/")) continue; // 目錄條目
                // local header：名稱/extra 長度可能與 central 不同，須再讀
                if (ReadU32(data, localOffset) != 0x04034b50)
                    throw new InvalidDataException("local header 損壞: " + name);
                int lNameLen = ReadU16(data, localOffset + 26);
                int lExtraLen = ReadU16(data, localOffset + 28);
                int dataStart = localOffset + 30 + lNameLen + lExtraLen;
                byte[] content;
                if (method == 0)
                {
                    content = new byte[compSize];
                    Array.Copy(data, dataStart, content, 0, compSize);
                }
                else if (method == 8)
                {
                    using (var ms = new MemoryStream(data, dataStart, compSize))
                    using (var deflate = new DeflateStream(ms, CompressionMode.Decompress))
                    using (var outMs = new MemoryStream())
                    {
                        deflate.CopyTo(outMs);
                        content = outMs.ToArray();
                    }
                }
                else throw new InvalidDataException("不支援的壓縮方式 " + method + ": " + name);
                if (Crc32(content) != crc)
                    throw new InvalidDataException("CRC 不符: " + name);
                string dst = SafeCombine(destDir, name);
                if (dst == null) throw new InvalidDataException("非法路徑 " + name);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, content);
                extracted++;
            }
            return extracted;
        }

        static int FindEndOfCentralDirectory(byte[] data)
        {
            int min = Math.Max(0, data.Length - 22 - 65536);
            for (int i = data.Length - 22; i >= min; i--)
                if (ReadU32(data, i) == 0x06054b50) return i;
            return -1;
        }

        static int ReadU16(byte[] d, int o) { return d[o] | (d[o + 1] << 8); }
        static uint ReadU32(byte[] d, int o)
        {
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
        }

        static readonly uint[] CrcTable = BuildCrcTable();
        static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }

        public static uint Crc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in data)
                crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
