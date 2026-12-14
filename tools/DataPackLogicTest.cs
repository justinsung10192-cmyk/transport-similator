// 資料包純邏輯獨立測試 harness（不進 Unity，tools/datapack_logic_test.py 編譯執行）。
// 驗證 v42 原子安裝：升級/stale 清除/逐檔 sha 不符拒裝保留舊包/zip-slip 防護。
using System;
using System.IO;
using KaohsiungSim.Content;

static class DataPackLogicTest
{
    static int failures;
    static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }
    static string Read(string root, string rel)
    {
        string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(p) ? File.ReadAllText(p) : null;
    }
    static int Main(string[] args)
    {
        string work = args[0];
        string root = Path.Combine(work, "root");
        Func<int, RemoteDataPack> pack = v => new RemoteDataPack { Id = "map", Version = v };

        DataPackLogic.InstallPack(Path.Combine(work, "v1.zip"), pack(1), root);
        Check(Read(root, "Data/a.txt") == "a1", "v1 a.txt");
        Check(Read(root, "Data/old.txt") == "old", "v1 old.txt");

        DataPackLogic.InstallPack(Path.Combine(work, "v2.zip"), pack(2), root);
        Check(Read(root, "Data/a.txt") == "a2", "v2 a.txt upgraded");
        Check(Read(root, "Data/b.txt") == "b2", "v2 b.txt added");
        Check(Read(root, "Data/old.txt") == null, "v2 stale old.txt removed");

        bool threw = false;
        try { DataPackLogic.InstallPack(Path.Combine(work, "v3-badsha.zip"), pack(3), root); }
        catch (InvalidDataException e) { threw = e.Message.Contains("sha256"); }
        Check(threw, "v3 bad inner sha rejected");
        Check(Read(root, "Data/a.txt") == "a2" && Read(root, "Data/b.txt") == "b2",
            "v2 intact after bad sha");
        Check(!Directory.Exists(Path.Combine(root, ".backup-map"))
            && !Directory.Exists(Path.Combine(root, ".tmp-map")), "no tmp/backup left");

        threw = false;
        try { DataPackLogic.InstallPack(Path.Combine(work, "v4-slip.zip"), pack(4), root); }
        catch (Exception) { threw = true; }
        Check(threw, "zip-slip rejected");
        Check(!File.Exists(Path.Combine(work, "evil.txt")), "no evil.txt outside root");
        Check(Read(root, "Data/a.txt") == "a2", "v2 intact after zip-slip");

        // v45 DLC 前綴：正確前綴安裝至 <packId>/、錯誤前綴拒裝且舊包保留
        string dlcRoot = Path.Combine(work, "dlc-root");
        var dlc = new RemoteDataPack { Id = "kaohsiung.bus168", Version = 1 };
        DataPackLogic.InstallPack(Path.Combine(work, "dlc-ok.zip"), dlc, dlcRoot,
            "kaohsiung.bus168/");
        Check(Read(dlcRoot, "kaohsiung.bus168/route.json") == "{}",
            "dlc prefixed install");
        threw = false;
        try
        {
            DataPackLogic.InstallPack(Path.Combine(work, "dlc-badprefix.zip"),
                new RemoteDataPack { Id = "kaohsiung.bus168", Version = 2 },
                dlcRoot, "kaohsiung.bus168/");
        }
        catch (InvalidDataException e) { threw = e.Message.Contains("前綴"); }
        Check(threw, "dlc bad prefix rejected");
        Check(Read(dlcRoot, "kaohsiung.bus168/route.json") == "{}"
            && Read(dlcRoot, "route.json") == null,
            "dlc v1 intact after bad prefix");

        Console.WriteLine(failures == 0 ? "RESULT: ALL PASS" : "RESULT: FAILURES " + failures);
        return failures == 0 ? 0 : 1;
    }
}
