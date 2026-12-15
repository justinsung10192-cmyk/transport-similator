using System;
using System.Collections.Generic;
using KaohsiungSim.Content;

/// <summary>BuildingTemplateLibrary + 加權預算測試 harness（tools/building_template_test.py 以 Mono 編譯執行）。</summary>
public static class BuildingTemplateTest
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    public static int Main()
    {
        // 1. 立面型錄：11 種、名稱不重複（與 SimMaterials variant 對齊）
        var names = new HashSet<string>(BuildingTemplateLibrary.FacadeNames);
        Check("facade-catalog-11",
            BuildingTemplateLibrary.FacadeNames.Length == 11
            && names.Count == 11);

        // 2. 面數公式（MeshBuilder 呼叫計數推導）
        Check("triangle-formulas",
            BuildingTemplateLibrary.ExtrudedTriangles(4) == 10
            && BuildingTemplateLibrary.ExtrudedTriangles(7) == 19
            && BuildingTemplateLibrary.ExtrudedTriangles(2) == 0
            && BuildingTemplateLibrary.ArcadeTriangles(12f) == 86
            && BuildingTemplateLibrary.ParapetTriangles(7) == 84
            && BuildingTemplateLibrary.WaterTankTriangles() == 142
            && BuildingTemplateLibrary.ShedTriangles() == 36
            && BuildingTemplateLibrary.StairwellTriangles() == 24);

        // 3. 最壞棟數實測值；未量測半徑不猜
        Check("worst-case-buildings",
            BuildingTemplateLibrary.WorstCaseBuildings(2) == 1687
            && BuildingTemplateLibrary.WorstCaseBuildings(3) == 2660
            && BuildingTemplateLibrary.WorstCaseBuildings(9) == -1);

        // 4. 規劃總量手算對照與預算判定（v60 站體串流後）：
        //    站牌/站體逐級串流上界（公車 377 面、捷運
        //    1,992 面/站）較 v59 全方向計入減 Low 52,281、
        //    Medium 49,158、High 45,281：
        //    Low(r2)=1,297,445>350,000、
        //    Medium(r3)=3,229,422>700,000、
        //    High(r3)=4,459,825>1,500,000，
        //    三級上界仍皆超支（誠實呈現，待量測校準，
        //    不得調高預算宣稱通過）
        var low = PerformanceBudget.Evaluate(
            BuildingTemplateLibrary.PlanningAssets(2),
            QualityTier.Low, null);
        var med = PerformanceBudget.Evaluate(
            BuildingTemplateLibrary.PlanningAssets(3),
            QualityTier.Medium, null);
        var high = PerformanceBudget.Evaluate(
            BuildingTemplateLibrary.PlanningAssets(3),
            QualityTier.High, null);
        Check("planning-totals",
            low.TotalTriangles == 1297445 && !low.WithinBudget
            && med.TotalTriangles == 3229422 && !med.WithinBudget
            && high.TotalTriangles == 4459825 && !high.WithinBudget
            && low.SuggestedTier == -1);

        // 4b. 降級建議語意：Medium 資產集壓到 600,000 預算時，
        //     降到 Low 密度（r3 上界 1,584,546）仍超支，建議 -1；
        //     明細/街景上限表單調不減、High 為全量常數
        var tight = PerformanceBudget.Evaluate(
            BuildingTemplateLibrary.PlanningAssets(3),
            QualityTier.Medium,
            new PerformanceBudget.Budget
            { MaxTotalTriangles = 600000, MaxAssetTriangles = 50000 });
        var cLow = BuildingTemplateLibrary.CapsFor(QualityTier.Low);
        var cMed = BuildingTemplateLibrary.CapsFor(QualityTier.Medium);
        var cHigh = BuildingTemplateLibrary.CapsFor(QualityTier.High);
        Check("tier-detail-density",
            !tight.WithinBudget && tight.SuggestedTier == -1
            && cLow.Arcades <= cMed.Arcades
            && cMed.Arcades <= cHigh.Arcades
            && cLow.Tanks < cMed.Tanks && cMed.Tanks < cHigh.Tanks
            && cHigh.Parapets
                == BuildingTemplateLibrary.MaxParapetsPerTile
            && cHigh.Arcades
                == BuildingTemplateLibrary.MaxArcadesPerTile
            && BuildingTemplateLibrary.StreetCapsFor(QualityTier.Low).Trees
                < BuildingTemplateLibrary.StreetCapsFor(QualityTier.Medium).Trees
            && BuildingTemplateLibrary.StreetCapsFor(QualityTier.High).Trees
                == BuildingTemplateLibrary.MaxTreesPerTile
            && BuildingTemplateLibrary.StreetCapsFor(QualityTier.High).Signs
                == BuildingTemplateLibrary.MaxSignsPerTile
            && BuildingTemplateLibrary.TreeTriangles() == 297
            && BuildingTemplateLibrary.LampTriangles() == 51
            && BuildingTemplateLibrary.WorstCaseStreetAssets(9) == null);

        // 5. 立面型錄不重複計：11 條 InstanceCount=0，
        //    擠出聚合單獨計棟數；總實例數 = 棟數 + 明細上界
        var assets = BuildingTemplateLibrary.PlanningAssets(3);
        int zeroCount = 0;
        foreach (var a in assets)
            if (a.InstanceCount == 0) zeroCount++;
        Check("no-double-count",
            zeroCount == 11 && assets.Count == 42
            && med.TotalInstances == 2660 + 49 * (34 + 42 + 30 + 27 + 30)
                + 4410 + 2926 + 1279 + 456 + 5206
                + 40621 + 205714 + 10737 + 768
                + 5862 + 5552 + 5046 + 43752 + 13440 + 1 + 10 + 8 + 6 + 1 + 1
                + 30 + 16 + 6 + 1 + 144480); // v56 乘客 + v60 串流站數 Medium + 地標 + v59 天棚段 Medium

        // 6. 加權語意：總量 = 面數×實例數；單資產上限看單一實例；
        //    實例數 0 不佔預算也不觸發未知面數；負數 fail-closed
        var weighted = PerformanceBudget.Evaluate(new[]
        {
            new AssetEntry { Id = "w", LodFiles = new[] { "w.glb" },
                LodTriangles = new[] { 1000 }, InstanceCount = 50 },
            new AssetEntry { Id = "catalog-only",
                LodFiles = new[] { "c.glb" }, InstanceCount = 0 },
        }, QualityTier.Low, null);
        var invalid = PerformanceBudget.Evaluate(new[]
        {
            new AssetEntry { Id = "bad", LodFiles = new[] { "b.glb" },
                LodTriangles = new[] { 10 }, InstanceCount = -3 },
        }, QualityTier.Low, null);
        Check("weighted-budget",
            weighted.WithinBudget && weighted.TotalTriangles == 50000
            && weighted.TotalInstances == 50
            && !invalid.WithinBudget
            && invalid.Violations.Exists(
                v => v.StartsWith("invalid-instance-count bad")));

        // 7. 預設實例數 1：舊資產（未填 InstanceCount）行為不變
        var legacy = PerformanceBudget.Evaluate(new[]
        {
            new AssetEntry { Id = "old", LodFiles = new[] { "o.glb" },
                LodTriangles = new[] { 12345 } },
        }, QualityTier.Low, null);
        Check("default-instance-count-1",
            legacy.WithinBudget && legacy.TotalTriangles == 12345
            && legacy.TotalInstances == 1);

        // 8. 每級實例數語意：依級計量、短陣列取最後值、
        //    任一級負數 fail-closed（即使請求級本身合法）
        var perTier = new AssetEntry
        {
            Id = "pt", LodFiles = new[] { "a", "b", "c", "d" },
            LodTriangles = new[] { 100, 100, 100, 100 },
            LodInstanceCounts = new[] { 10, 20 },
        };
        var ptLow = PerformanceBudget.Evaluate(
            new[] { perTier }, QualityTier.Low, null);
        var ptHigh = PerformanceBudget.Evaluate(
            new[] { perTier }, QualityTier.High, null);
        var badTier = PerformanceBudget.Evaluate(new[]
        {
            new AssetEntry { Id = "bt",
                LodFiles = new[] { "a", "b" },
                LodTriangles = new[] { 10, 10 },
                LodInstanceCounts = new[] { 5, -1 } },
        }, QualityTier.Low, null);
        Check("per-tier-instance-counts",
            ptLow.TotalTriangles == 1000 && ptLow.TotalInstances == 10
            && ptHigh.TotalTriangles == 2000
            && ptHigh.TotalInstances == 20
            && !badTier.WithinBudget
            && badTier.Violations.Exists(
                v => v.StartsWith("invalid-instance-count bt")));

        // 9. v50 樹冠段數分級：單調不減、High=7 段/87 面（v49
        //    相容）、逐級面數公式、規劃條目 LodTriangles 逐級對照
        AssetEntry tree = null;
        foreach (var a in assets) if (a.Id == "street.tree") tree = a;
        Check("tree-canopy-lod-segments",
            BuildingTemplateLibrary.TreeCanopySegmentsFor(QualityTier.Low) == 5
            && BuildingTemplateLibrary.TreeCanopySegmentsFor(QualityTier.Medium) == 6
            && BuildingTemplateLibrary.TreeCanopySegmentsFor(QualityTier.High) == 7
            && BuildingTemplateLibrary.TreeCanopySegmentsFor(QualityTier.Ultra) == 9
            && BuildingTemplateLibrary.TreeTrianglesFor(QualityTier.Low) == 217
            && BuildingTemplateLibrary.TreeTrianglesFor(QualityTier.Medium) == 257
            && BuildingTemplateLibrary.TreeTrianglesFor(QualityTier.Ultra) == 377
            && tree != null
            && tree.TrianglesForTier(QualityTier.Low) == 217
            && tree.TrianglesForTier(QualityTier.Medium) == 257
            && tree.TrianglesForTier(QualityTier.High) == 297
            && tree.TrianglesForTier(QualityTier.Ultra) == 377);

        // 10. v51 補房註冊：上限分級單調、面數上界公式、
        //     最壞窗口量測值、規劃條目逐級實例數對照
        AssetEntry infill = null;
        foreach (var a in assets) if (a.Id == "building.infill") infill = a;
        Check("infill-registration",
            BuildingTemplateLibrary.InfillCapFor(QualityTier.Low) == 75
            && BuildingTemplateLibrary.InfillCapFor(QualityTier.Medium) == 110
            && BuildingTemplateLibrary.InfillCapFor(QualityTier.High)
                == BuildingTemplateLibrary.MaxInfillPerTile
            && BuildingTemplateLibrary.InfillTriangles() == 58
            && BuildingTemplateLibrary.WorstCaseInfill(3)[2] == 6715
            && BuildingTemplateLibrary.WorstCaseInfill(9) == null
            && infill != null && infill.InstanceCount == 6715
            && infill.InstancesForTier(QualityTier.Low) == 3659
            && infill.InstancesForTier(QualityTier.Medium) == 5206);

        // 11. v52 道路註冊：伸縮縫間距分級單調、號誌面數公式、
        //     最壞窗口量測值、規劃條目逐級實例數對照
        AssetEntry marking = null, signal = null;
        foreach (var a in assets)
        {
            if (a.Id == "road.marking") marking = a;
            if (a.Id == "street.signal") signal = a;
        }
        Check("road-registration",
            BuildingTemplateLibrary.SeamSpacingFor(QualityTier.Low) == 12f
            && BuildingTemplateLibrary.SeamSpacingFor(QualityTier.Medium) == 6f
            && BuildingTemplateLibrary.SeamSpacingFor(QualityTier.High) == 3f
            && BuildingTemplateLibrary.SignalTriangles() == 66
            && BuildingTemplateLibrary.WorstCaseRoadSurface(3)[1][2] == 328676
            && BuildingTemplateLibrary.WorstCaseRoadSurface(9) == null
            && marking != null && marking.InstanceCount == 328676
            && marking.InstancesForTier(QualityTier.Low) == 144178
            && marking.InstancesForTier(QualityTier.Medium) == 205714
            && signal != null && signal.InstanceCount == 768);

        // 12. v53 地表註冊：環框間距分級單調、地面面數、
        //     最壞窗口量測值、規劃條目逐級實例數對照
        AssetEntry rail = null, plane = null;
        foreach (var a in assets)
        {
            if (a.Id == "rail.track") rail = a;
            if (a.Id == "ground.plane") plane = a;
        }
        Check("ground-registration",
            BuildingTemplateLibrary.RailFrameSpacingFor(QualityTier.Low) == 72f
            && BuildingTemplateLibrary.RailFrameSpacingFor(QualityTier.Medium) == 54f
            && BuildingTemplateLibrary.RailFrameSpacingFor(QualityTier.High) == 36f
            && BuildingTemplateLibrary.GroundPlaneTriangles() == 200
            && BuildingTemplateLibrary.WorstCaseGroundSurface(3)[3][2] == 62292
            && BuildingTemplateLibrary.WorstCaseGroundSurface(9) == null
            && rail != null && rail.InstanceCount == 62292
            && rail.InstancesForTier(QualityTier.Low) == 34536
            && rail.InstancesForTier(QualityTier.Medium) == 43752
            && plane != null && plane.InstanceCount == 1);

        // 13. v54 車流/玩家載具註冊：面數公式、全域固定數、
        //     規劃條目實例數對照（模式互斥，規劃取上界）
        AssetEntry car = null, scooter = null, bus = null, metro = null;
        foreach (var a in assets)
        {
            if (a.Id == "npc.car") car = a;
            if (a.Id == "npc.scooter") scooter = a;
            if (a.Id == "player.bus") bus = a;
            if (a.Id == "player.metro") metro = a;
        }
        Check("vehicle-registration",
            BuildingTemplateLibrary.NpcCarTriangles() == 132
            && BuildingTemplateLibrary.NpcScooterTriangles() == 288
            && BuildingTemplateLibrary.PlayerBusTriangles() == 2296
            && BuildingTemplateLibrary.PlayerMetroTriangles() == 4128
            && car != null && car.InstanceCount == 8
            && scooter != null && scooter.InstanceCount == 6
            && bus != null && bus.InstanceCount == 1
            && metro != null && metro.InstanceCount == 1);

        // 14. v56 乘客/站牌/站體註冊：面數公式、實例數上界、
        //     規劃條目對照（公車/捷運模式互斥，取上界）
        AssetEntry passenger = null, busStop = null, metroStation = null;
        foreach (var a in assets)
        {
            if (a.Id == "npc.passenger") passenger = a;
            if (a.Id == "stop.bus") busStop = a;
            if (a.Id == "station.metro") metroStation = a;
        }
        Check("passenger-stop-registration",
            BuildingTemplateLibrary.PassengerTriangles() == 724
            && BuildingTemplateLibrary.BusStopTriangles() == 377
            && BuildingTemplateLibrary.MetroStationTriangles() == 1992
            && passenger != null && passenger.InstanceCount == 30
            && busStop != null && busStop.InstanceCount == 46
            && metroStation != null && metroStation.InstanceCount == 25);

        // 15. v58 地標/特區天棚段註冊：鏡像量測常數、規劃
        //     條目對照（天棚段比照地表每實例 1 面）
        AssetEntry landmark = null, canopy = null;
        foreach (var a in assets)
        {
            if (a.Id == "landmark.aggregate") landmark = a;
            if (a.Id == "district.station-canopy") canopy = a;
        }
        Check("landmark-district-registration",
            BuildingTemplateLibrary.LandmarkTriangles == 1886
            && BuildingTemplateLibrary.StationCanopyTriangles == 209201
            && landmark != null && landmark.InstanceCount == 1
            && landmark.TrianglesForTier(QualityTier.High) == 1886
            && canopy != null && canopy.InstanceCount == 209201
            && canopy.TrianglesForTier(QualityTier.High) == 1);

        // 16. v59 天棚/綠丘密度分級：柱距/步距倍率單調、
        //     High/Ultra 維持 v58 值（0.55m / 1.0）、逐級
        //     面數與規劃條目 LodInstanceCounts 對齊
        Check("district-density-tiering",
            BuildingTemplateLibrary.RailingPostSpacingFor(
                QualityTier.Low) == 1.65f
            && BuildingTemplateLibrary.RailingPostSpacingFor(
                QualityTier.Medium) == 1.10f
            && BuildingTemplateLibrary.RailingPostSpacingFor(
                QualityTier.High) == 0.55f
            && BuildingTemplateLibrary.RailingPostSpacingFor(
                QualityTier.Ultra) == 0.55f
            && BuildingTemplateLibrary.GreenHillPlantStepScaleFor(
                QualityTier.Low) == 1.6f
            && BuildingTemplateLibrary.GreenHillPlantStepScaleFor(
                QualityTier.Medium) == 1.3f
            && BuildingTemplateLibrary.GreenHillPlantStepScaleFor(
                QualityTier.High) == 1.0f
            && BuildingTemplateLibrary.GreenHillPlantStepScaleFor(
                QualityTier.Ultra) == 1.0f
            && BuildingTemplateLibrary.StationCanopyTrianglesFor(
                QualityTier.Low) == 120712
            && BuildingTemplateLibrary.StationCanopyTrianglesFor(
                QualityTier.Medium) == 144480
            && BuildingTemplateLibrary.StationCanopyTrianglesFor(
                QualityTier.High) == 209201
            && BuildingTemplateLibrary.StationCanopyTrianglesFor(
                QualityTier.Ultra) == 209201
            && canopy != null && canopy.LodInstanceCounts != null
            && canopy.LodInstanceCounts[0] == 120712
            && canopy.LodInstanceCounts[1] == 144480
            && canopy.LodInstanceCounts[2] == 209201
            && canopy.LodInstanceCounts[3] == 209201);

        // 17. v60 站體距離串流：半徑單調、串流站數上界
        //     （沿線取樣重演+chunk 溢出，見
        //     measure_station_streaming.py）與規劃條目對齊
        Check("station-streaming",
            BuildingTemplateLibrary.StationStreamRadiusFor(
                QualityTier.Low) == 600f
            && BuildingTemplateLibrary.StationStreamRadiusFor(
                QualityTier.Medium) == 900f
            && BuildingTemplateLibrary.StationStreamRadiusFor(
                QualityTier.High) == 1300f
            && BuildingTemplateLibrary.StationStreamRadiusFor(
                QualityTier.Ultra) == 1600f
            && BuildingTemplateLibrary.StationFurnitureChunkStops == 4
            && busStop != null && busStop.InstanceCount == 46
            && busStop.LodInstanceCounts[0] == 13
            && busStop.LodInstanceCounts[1] == 16
            && busStop.LodInstanceCounts[2] == 21
            && busStop.LodInstanceCounts[3] == 25
            && metroStation != null
            && metroStation.InstanceCount == 25
            && metroStation.LodInstanceCounts[0] == 5
            && metroStation.LodInstanceCounts[1] == 6
            && metroStation.LodInstanceCounts[2] == 7
            && metroStation.LodInstanceCounts[3] == 7);

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
