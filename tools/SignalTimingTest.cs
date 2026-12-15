using System;
using KaohsiungSim.Core;

/// <summary>v70 SignalTimingLogic 純邏輯測試 harness（tools/signal_timing_test.py 編譯執行）。</summary>
public static class SignalTimingTest
{
    static int failures;

    static void Check(bool cond, string name)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
        if (!cond) failures++;
    }

    public static int Main()
    {
        // 車行雙相位：相位0 綠26 黃3 紅31；相位1 偏移30
        Check(SignalTimingLogic.VehicleStateAt(0, 0f) == 2, "p0 green at 0");
        Check(SignalTimingLogic.VehicleStateAt(0, 25.9f) == 2, "p0 green end");
        Check(SignalTimingLogic.VehicleStateAt(0, 26f) == 1, "p0 yellow at 26");
        Check(SignalTimingLogic.VehicleStateAt(0, 29f) == 0, "p0 red at 29");
        Check(SignalTimingLogic.VehicleStateAt(0, 59.9f) == 0, "p0 red end");
        Check(SignalTimingLogic.VehicleStateAt(1, 0f) == 0, "p1 red at 0");
        Check(SignalTimingLogic.VehicleStateAt(1, 30f) == 2, "p1 green at 30");
        // 全紅 1s：t=29..30 兩相位皆紅
        Check(SignalTimingLogic.VehicleStateAt(0, 29.5f) == 0
              && SignalTimingLogic.VehicleStateAt(1, 29.5f) == 0, "all red gap");
        // 週期回繞與負時間
        Check(SignalTimingLogic.VehicleStateAt(0, 60f) == 2, "wrap 60");
        Check(SignalTimingLogic.VehicleStateAt(0, -1f) == 0, "negative time");

        // 行人：常亮 → 最後7s閃爍 → 黃燈起小紅人
        Check(SignalTimingLogic.PedStateAt(0, 0f) == 1, "ped steady green");
        Check(SignalTimingLogic.PedStateAt(0, 18.9f) == 1, "ped steady before flash");
        Check(SignalTimingLogic.PedStateAt(0, 19f) == 2, "ped flash starts 19");
        Check(SignalTimingLogic.PedStateAt(0, 25.9f) == 2, "ped flash end");
        Check(SignalTimingLogic.PedStateAt(0, 26f) == 0, "ped red at yellow");
        Check(SignalTimingLogic.PedStateAt(1, 30f) == 1, "p1 ped green at 30");
        Check(SignalTimingLogic.PedFlashOn(0.25f)
              && !SignalTimingLogic.PedFlashOn(0.75f), "flash 1hz duty");

        // 倒數：綠燈剩餘向上取整；紅燈顯示距下次綠燈
        Check(SignalTimingLogic.PedCountdownAt(0, 0f) == 26, "countdown green start 26");
        Check(SignalTimingLogic.PedCountdownAt(0, 25.2f) == 1, "countdown green last 1");
        Check(SignalTimingLogic.PedCountdownAt(0, 26f) == 34, "countdown red 34");
        Check(SignalTimingLogic.PedCountdownAt(0, 59.2f) == 1, "countdown red last 1");
        Check(SignalTimingLogic.PedCountdownAt(1, 0f) == 30, "p1 countdown red 30");

        // 七段遮罩抽查
        Check(SignalTimingLogic.SevenSegmentMask(0) == 0x3F, "seg 0");
        Check(SignalTimingLogic.SevenSegmentMask(1) == 0x06, "seg 1");
        Check(SignalTimingLogic.SevenSegmentMask(8) == 0x7F, "seg 8");
        Check(SignalTimingLogic.SevenSegmentMask(9) == 0x6F, "seg 9");
        Check(SignalTimingLogic.SevenSegmentMask(-1) == 0, "seg invalid blank");

        // 倒數拆位：十位 0 不顯示
        int tens, ones; bool show;
        SignalTimingLogic.CountdownDigits(26, out tens, out ones, out show);
        Check(tens == 2 && ones == 6 && show, "digits 26");
        SignalTimingLogic.CountdownDigits(7, out tens, out ones, out show);
        Check(tens == 0 && ones == 7 && !show, "digits 7 hides tens");
        SignalTimingLogic.CountdownDigits(150, out tens, out ones, out show);
        Check(tens == 9 && ones == 9 && show, "digits clamp 99");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
