using System;
using KaohsiungSim.Core;

// ModelPackLogic / ModelPackSession 純邏輯測試（免 Unity Editor）。
// 由 tools/model_pack_logic_test.py 以 mono mcs 編譯執行。
public static class ModelPackLogicTest
{
    static int failures;

    static void Check(string name, bool condition)
    {
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        if (!condition) failures++;
    }

    public static int Main()
    {
        // 來源決策表：已下載 > 內建 > 程序版
        Check("downloaded+builtin -> Downloaded",
            ModelPackLogic.Decide(true, true) == OldStationSource.Downloaded);
        Check("downloaded only -> Downloaded",
            ModelPackLogic.Decide(true, false) == OldStationSource.Downloaded);
        Check("builtin only -> BuiltIn",
            ModelPackLogic.Decide(false, true) == OldStationSource.BuiltIn);
        Check("neither -> ProceduralFallback",
            ModelPackLogic.Decide(false, false)
                == OldStationSource.ProceduralFallback);

        // 無快照（tile 先於 MeshyOldStation.Start 建）：依當下決策
        ModelPackSession.ResetForTest();
        Check("no snapshot, builtin -> no procedural",
            !ModelPackSession.ShouldBuildProcedural(false, true));
        Check("no snapshot, neither -> procedural",
            ModelPackSession.ShouldBuildProcedural(false, false));
        Check("no snapshot, neither -> no glb load",
            !ModelPackSession.ShouldLoadGlb(false, false));

        // 快照為無 GLB（瘦身包首開、模型包未下載）：未升級前
        // 判斷不變，程序版照建。
        ModelPackSession.ResetForTest();
        ModelPackSession.SnapshotGlbExpected(false, false);
        Check("snapshot no-glb, pack arrives mid-session -> procedural",
            ModelPackSession.ShouldBuildProcedural(true, false));

        // v67 同 session 升級：程序版未建 + 包裝好 -> 升級成功，
        // 之後 tile 不建程序版、GLB 可載。
        Check("refresh upgrades when procedural not built",
            ModelPackSession.RefreshGlbExpected(true, false));
        Check("after refresh -> no procedural",
            !ModelPackSession.ShouldBuildProcedural(true, false));
        Check("after refresh -> load glb",
            ModelPackSession.ShouldLoadGlb(true, false));

        // v67 升級後 GLB 載入失敗退回：之後 tile 補建程序版。
        ModelPackSession.RevertGlbExpected();
        Check("revert after load failure -> procedural again",
            ModelPackSession.ShouldBuildProcedural(true, false));

        // v67 程序版已建：不升級（不重疊），GLB 下次啟動接手。
        ModelPackSession.ResetForTest();
        ModelPackSession.SnapshotGlbExpected(false, false);
        ModelPackSession.MarkProceduralBuilt();
        Check("refresh refused when procedural built",
            !ModelPackSession.RefreshGlbExpected(true, false));
        Check("procedural built -> still procedural decision",
            ModelPackSession.ShouldBuildProcedural(true, false));

        // v67 仍無 GLB 來源：不升級。
        ModelPackSession.ResetForTest();
        ModelPackSession.SnapshotGlbExpected(false, false);
        Check("refresh refused when still no glb source",
            !ModelPackSession.RefreshGlbExpected(false, false));

        // v67 GLB 已載入：不重複升級、退回無效。
        ModelPackSession.ResetForTest();
        ModelPackSession.SnapshotGlbExpected(false, false);
        ModelPackSession.RefreshGlbExpected(true, false);
        ModelPackSession.MarkGlbLoaded();
        Check("refresh refused when glb already loaded",
            !ModelPackSession.RefreshGlbExpected(true, false));
        ModelPackSession.RevertGlbExpected();
        Check("revert no-op when glb loaded -> no procedural",
            !ModelPackSession.ShouldBuildProcedural(true, false));

        // 快照為有 GLB：tile 晚建也不建程序版（不重疊）
        ModelPackSession.ResetForTest();
        ModelPackSession.SnapshotGlbExpected(true, false);
        Check("snapshot glb -> no procedural",
            !ModelPackSession.ShouldBuildProcedural(true, false));
        Check("snapshot glb -> load glb",
            ModelPackSession.ShouldLoadGlb(true, false));

        // 程序版已建入 tile：GLB 不載，避免重疊
        ModelPackSession.ResetForTest();
        ModelPackSession.MarkProceduralBuilt();
        Check("procedural built -> skip glb even if downloaded",
            !ModelPackSession.ShouldLoadGlb(true, true));

        Console.WriteLine(failures == 0
            ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
