using System;
using KaohsiungSim.Core;

/// <summary>v69 RoadSectionLogic 純邏輯測試 harness（tools/road_section_test.py 編譯執行）。</summary>
public static class RoadSectionTest
{
    static int failures;

    static void Check(bool cond, string name)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
        if (!cond) failures++;
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.01f; }

    public static int Main()
    {
        // 主幹道 15m（primary 估計寬）：分隔島 + 每向 2 車道
        var s = RoadSectionLogic.For(15f, true);
        Check(s.HasMedian && Near(s.MedianHalfWidth, 0.8f), "primary15 median");
        Check(!s.DoubleYellow && !s.CenterDash, "primary15 no center line");
        Check(s.LaneCenterOffsets.Length == 2
              && Near(s.LaneCenterOffsets[0], 2.35f)
              && Near(s.LaneCenterOffsets[1], 5.45f), "primary15 lane centers");
        Check(s.LaneDividerOffsets.Length == 1
              && Near(s.LaneDividerOffsets[0], 3.9f), "primary15 divider");
        Check(Near(s.EdgeLineOffset, 7.15f), "primary15 edge");
        // 內側車道車身（半寬 0.9）不壓分隔島
        Check(s.LaneCenterOffsets[0] - 0.9f > s.MedianHalfWidth,
              "primary15 inner lane clears median");

        // 次幹道 12m（secondary）：雙黃線 + 快車道 + 慢車道 2.1m
        s = RoadSectionLogic.For(12f, true);
        Check(!s.HasMedian && s.DoubleYellow, "secondary12 double yellow");
        Check(Near(s.SlowLaneLineOffset, 3.7f), "secondary12 slow line");
        Check(s.LaneCenterOffsets.Length == 1
              && Near(s.LaneCenterOffsets[0], 2.0f), "secondary12 lane center");
        Check(s.SlowLaneLineOffset + 2.1f <= 6f, "secondary12 slow lane fits");

        // 三級路 10m（tertiary）：雙黃線 + 窄慢車道 1.5m
        s = RoadSectionLogic.For(10f, true);
        Check(s.DoubleYellow && Near(s.SlowLaneLineOffset, 3.3f),
              "tertiary10 slow line");
        Check(s.SlowLaneLineOffset + 1.5f <= 5f, "tertiary10 slow lane fits");

        // 巷道 7m（residential，非 major）：中心虛線
        s = RoadSectionLogic.For(7f, false);
        Check(s.CenterDash && !s.DoubleYellow && !s.HasMedian,
              "residential7 center dash");
        Check(Near(s.EdgeLineOffset, 3.15f), "residential7 edge");

        // 窄路不畫標線；major 但寬度不足 9m 退回中心虛線
        s = RoadSectionLogic.For(6f, false);
        Check(!s.CenterDash && s.EdgeLineOffset == 0f, "narrow6 no markings");
        s = RoadSectionLogic.For(7f, true);
        Check(s.CenterDash && !s.HasMedian, "major7 falls back to dash");

        // 慢車道中心與 NPC 車道對齊（與標線同源）
        s = RoadSectionLogic.For(12f, true);
        Check(Near(s.SlowLaneCenterOffset, 4.75f), "secondary12 slow center");
        Check(Near(RoadSectionLogic.NpcLaneOffset(12f, true, false), 2.0f),
              "npc car secondary12 fast center");
        Check(Near(RoadSectionLogic.NpcLaneOffset(12f, true, true), 4.75f),
              "npc scooter secondary12 slow center");
        Check(Near(RoadSectionLogic.NpcLaneOffset(15f, true, false), 2.35f),
              "npc car primary15 inner lane");
        Check(Near(RoadSectionLogic.NpcLaneOffset(15f, true, true), 5.45f),
              "npc scooter primary15 outer lane");
        Check(Near(RoadSectionLogic.NpcLaneOffset(6f, false, false), 1.9f),
              "npc narrow fallback");

        // 分隔島退縮：短段不畫、長段退縮 7m
        float trim;
        Check(!RoadSectionLogic.MedianTrim(20f, out trim), "median short segment skipped");
        Check(RoadSectionLogic.MedianTrim(22f, out trim) && Near(trim, 7f),
              "median long segment trim 7");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
