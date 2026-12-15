using System;
using KaohsiungSim.Core;

/// <summary>v72 NpcBehaviorLogic 純邏輯測試 harness（tools/npc_behavior_test.py）。</summary>
public static class NpcBehaviorTest
{
    static int failures;
    static void Check(bool cond, string name)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
        if (!cond) failures++;
    }

    public static int Main()
    {
        int C = NpcBehaviorLogic.Cautious, N = NpcBehaviorLogic.Normal,
            A = NpcBehaviorLogic.Assertive;

        // 性格排序：巡航/加減速積極>一般>謹慎，間距與起步延遲反之
        Check(NpcBehaviorLogic.CruiseFactor(A) > NpcBehaviorLogic.CruiseFactor(N)
              && NpcBehaviorLogic.CruiseFactor(N) > NpcBehaviorLogic.CruiseFactor(C),
              "cruise factor order");
        Check(NpcBehaviorLogic.DesiredGap(C, false, 8f)
              > NpcBehaviorLogic.DesiredGap(N, false, 8f)
              && NpcBehaviorLogic.DesiredGap(N, false, 8f)
              > NpcBehaviorLogic.DesiredGap(A, false, 8f), "desired gap order");
        Check(NpcBehaviorLogic.DesiredGap(N, false, 10f)
              > NpcBehaviorLogic.DesiredGap(N, false, 0f), "gap grows with speed");
        Check(NpcBehaviorLogic.DesiredGap(N, true, 8f)
              < NpcBehaviorLogic.DesiredGap(N, false, 8f), "scooter gap smaller");
        Check(NpcBehaviorLogic.AccelRate(A, false) > NpcBehaviorLogic.AccelRate(C, false)
              && NpcBehaviorLogic.BrakeRate(A, false) > NpcBehaviorLogic.BrakeRate(C, false),
              "accel/brake order");
        Check(NpcBehaviorLogic.StartDelay(C, 0) > NpcBehaviorLogic.StartDelay(A, 0)
              && NpcBehaviorLogic.StartDelay(N, 3) > NpcBehaviorLogic.StartDelay(N, 0),
              "start delay profile+queue");

        // 跟車：遠距巡航、近距收至前車速度、貼尾停、接近速度快提前減速
        Check(NpcBehaviorLogic.FollowTargetSpeed(N, false, 10f, 60f, 5f, 10f) == 10f,
              "follow far cruise");
        float mid = NpcBehaviorLogic.FollowTargetSpeed(N, false, 10f, 12f, 5f, 8f);
        Check(mid > 5f && mid < 10f, "follow mid between");
        Check(NpcBehaviorLogic.FollowTargetSpeed(N, false, 10f, 2f, 0f, 5f) == 0f,
              "follow tailgate stop");
        float calm = NpcBehaviorLogic.FollowTargetSpeed(N, false, 10f, 10f, 9f, 10f);
        float closing = NpcBehaviorLogic.FollowTargetSpeed(N, false, 10f, 10f, 2f, 10f);
        Check(closing < calm, "follow closing anticipates");
        Check(NpcBehaviorLogic.FollowTargetSpeed(C, false, 10f, 14f, 5f, 9f)
              < NpcBehaviorLogic.FollowTargetSpeed(A, false, 10f, 14f, 5f, 9f),
              "cautious follows slower");

        // 黃燈：遠距能停、近距續行、謹慎比積極更常停、越線續行
        Check(NpcBehaviorLogic.ShouldStopOnYellow(N, 40f, 10f), "yellow far stop");
        Check(!NpcBehaviorLogic.ShouldStopOnYellow(N, 6f, 10f), "yellow near go");
        Check(NpcBehaviorLogic.ShouldStopOnYellow(C, 22f, 10f)
              && !NpcBehaviorLogic.ShouldStopOnYellow(A, 22f, 10f),
              "yellow cautious stops assertive goes");
        Check(!NpcBehaviorLogic.ShouldStopOnYellow(N, -2f, 10f), "yellow past line go");
        Check(NpcBehaviorLogic.ShouldStopOnYellow(N, 5f, 0.5f), "yellow slow stop");

        // 機車鑽車：車陣停且距線適中才鑽、近線/車陣動/太遠不鑽、速度封頂
        Check(NpcBehaviorLogic.ScooterFilterSpeed(20f, 0f, 0f) > 0f, "filter in queue");
        Check(NpcBehaviorLogic.ScooterFilterSpeed(2f, 0f, 0f) == 0f, "filter near line stop");
        Check(NpcBehaviorLogic.ScooterFilterSpeed(20f, 6f, 6f) == 0f, "filter traffic moving");
        Check(NpcBehaviorLogic.ScooterFilterSpeed(90f, 0f, 0f) == 0f, "filter too far");
        Check(NpcBehaviorLogic.ScooterFilterSpeed(55f, 0f, 0f) <= 3.5f, "filter speed cap");
        Check(NpcBehaviorLogic.ScooterFilterOffset(true) > 0f
              && NpcBehaviorLogic.ScooterFilterOffset(false) == 0f, "filter offset");

        // 行人：步速/猶豫性格序、穿越反應、行人道避讓
        Check(NpcBehaviorLogic.WalkSpeed(A, 1.25f) > NpcBehaviorLogic.WalkSpeed(C, 1.25f),
              "walk speed order");
        Check(NpcBehaviorLogic.CurbHesitation(C) > NpcBehaviorLogic.CurbHesitation(A),
              "hesitation order");
        Check(NpcBehaviorLogic.PedCrossingReaction(N, 0.5f, 9f)
              == NpcBehaviorLogic.PedContinue, "ped no vehicle continue");
        Check(NpcBehaviorLogic.PedCrossingReaction(N, 0.1f, 3f)
              == NpcBehaviorLogic.PedRetreat, "ped early retreat");
        Check(NpcBehaviorLogic.PedCrossingReaction(N, 0.8f, 3f)
              == NpcBehaviorLogic.PedHurry, "ped late hurry");
        Check(NpcBehaviorLogic.PedCrossingReaction(C, 0.45f, 3f)
              == NpcBehaviorLogic.PedRetreat
              && NpcBehaviorLogic.PedCrossingReaction(A, 0.45f, 3f)
              == NpcBehaviorLogic.PedHurry, "ped mid profile split");
        Check(NpcBehaviorLogic.SidewalkAvoidOffset(2f, true) > 0f
              && NpcBehaviorLogic.SidewalkAvoidOffset(10f, true) == 0f
              && NpcBehaviorLogic.SidewalkAvoidOffset(2f, false) == 0f,
              "sidewalk avoid");

        // v73 號誌接近曲線：到線停、遠處巡航、單調遞減且煞得住
        // （任一點速度平方 <= 2*煞車率*剩餘距離）
        Check(NpcBehaviorLogic.SignalApproachSpeed(N, false, 12f, 0.5f) == 0f,
              "signal at line stop");
        Check(NpcBehaviorLogic.SignalApproachSpeed(N, false, 12f, 60f) == 12f,
              "signal far cruise");
        bool signalOk = true;
        for (float g = 2f; g <= 40f; g += 2f)
        {
            float v = NpcBehaviorLogic.SignalApproachSpeed(N, false, 13f, g);
            if (v * v > 2f * NpcBehaviorLogic.BrakeRate(N, false) * g + 0.01f)
                signalOk = false;
        }
        Check(signalOk, "signal approach brakeable");
        Check(NpcBehaviorLogic.SignalApproachSpeed(C, false, 12f, 15f)
              < NpcBehaviorLogic.SignalApproachSpeed(A, false, 12f, 15f),
              "signal cautious slower");

        // v73 玩家擋道：停等中心距大於接觸距、曲線煞得住、到點停
        Check(NpcBehaviorLogic.PlayerStopCenterDist(false) > 5.4f + 2.23f,
              "player stop dist beyond contact car");
        Check(NpcBehaviorLogic.PlayerStopCenterDist(true) > 5.4f + 0.85f,
              "player stop dist beyond contact scooter");
        float stopD = NpcBehaviorLogic.PlayerStopCenterDist(false);
        Check(NpcBehaviorLogic.PlayerBlockTargetSpeed(N, false, 12f, stopD, stopD) == 0f,
              "player block at stop point");
        bool blockOk = true;
        for (float ahead = stopD + 1f; ahead <= 34f; ahead += 2f)
        {
            float v = NpcBehaviorLogic.PlayerBlockTargetSpeed(
                N, false, 13f, ahead, stopD);
            if (v * v > 2f * NpcBehaviorLogic.BrakeRate(N, false)
                        * (ahead - stopD) + 0.01f) blockOk = false;
        }
        Check(blockOk, "player block brakeable");

        // v73 重生淨空門檻
        Check(NpcBehaviorLogic.IsSpawnClear(20f, 100f), "spawn clear ok");
        Check(!NpcBehaviorLogic.IsSpawnClear(5f, 100f), "spawn too near vehicle");
        Check(!NpcBehaviorLogic.IsSpawnClear(20f, 30f), "spawn too near player");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
