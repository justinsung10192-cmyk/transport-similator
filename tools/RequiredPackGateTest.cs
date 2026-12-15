using System;
using KaohsiungSim.Content;

public static class RequiredPackGateTest
{
    static int failures;
    static void Check(string name, RequiredPackGateState got,
        RequiredPackGateState want)
    {
        if (got != want)
        {
            failures++;
            Console.WriteLine("FAIL " + name + " got=" + got + " want=" + want);
        }
        else Console.WriteLine("PASS " + name);
    }

    public static int Main()
    {
        // 有內建/已下載地圖：背景檢查任何狀態都放行（現行版行為不變）
        Check("usable+checking", RequiredPackGate.Evaluate(true, false, false, false),
            RequiredPackGateState.Ready);
        Check("usable+offline", RequiredPackGate.Evaluate(true, true, true, false),
            RequiredPackGateState.Ready);
        Check("usable+dlfailed", RequiredPackGate.Evaluate(true, true, false, true),
            RequiredPackGateState.Ready);
        // 瘦身版首次啟動：無地圖
        Check("nomap+downloading", RequiredPackGate.Evaluate(false, false, false, false),
            RequiredPackGateState.Downloading);
        Check("nomap+offline", RequiredPackGate.Evaluate(false, true, true, false),
            RequiredPackGateState.BlockedOffline);
        Check("nomap+dlfailed", RequiredPackGate.Evaluate(false, true, false, true),
            RequiredPackGateState.BlockedFailed);
        Check("nomap+finished-noerror-failclosed",
            RequiredPackGate.Evaluate(false, true, false, false),
            RequiredPackGateState.BlockedFailed);
        if (!RequiredPackGate.CanDrive(RequiredPackGateState.Ready)) failures++;
        if (RequiredPackGate.CanDrive(RequiredPackGateState.Downloading)) failures++;
        if (RequiredPackGate.CanDrive(RequiredPackGateState.BlockedOffline)) failures++;
        if (RequiredPackGate.CanDrive(RequiredPackGateState.BlockedFailed)) failures++;
        foreach (RequiredPackGateState s in Enum.GetValues(
            typeof(RequiredPackGateState)))
            if (string.IsNullOrEmpty(RequiredPackGate.Message(s))) failures++;
        Console.WriteLine(failures == 0 ? "ALL PASS" : "FAILURES=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
