using System;
using KaohsiungSim.Core;

/// <summary>v71 CollisionLogic 純邏輯測試 harness（tools/collision_test.py 編譯執行）。</summary>
public static class CollisionTest
{
    static int failures;

    static void Check(bool cond, string name)
    {
        Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
        if (!cond) failures++;
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.01f; }

    static CollisionLogic.Obb Bus(float x, float z, float headingDeg)
    {
        return new CollisionLogic.Obb
        {
            Cx = x, Cz = z, HalfW = 1.27f, HalfL = 5.4f,
            HeadingRad = headingDeg * (float)Math.PI / 180f,
        };
    }

    static CollisionLogic.Obb Car(float x, float z, float headingDeg)
    {
        return new CollisionLogic.Obb
        {
            Cx = x, Cz = z, HalfW = 0.89f, HalfL = 2.23f,
            HeadingRad = headingDeg * (float)Math.PI / 180f,
        };
    }

    public static int Main()
    {
        float nx, nz, depth;

        // 軸向：heading 0 forward=+z、right=+x；90 度 forward=+x
        float fx, fz, rx, rz;
        CollisionLogic.Axes(Bus(0, 0, 0), out fx, out fz, out rx, out rz);
        Check(Near(fx, 0) && Near(fz, 1) && Near(rx, 1) && Near(rz, 0), "axes heading0");
        CollisionLogic.Axes(Bus(0, 0, 90), out fx, out fz, out rx, out rz);
        Check(Near(fx, 1) && Near(fz, 0) && Near(rx, 0) && Near(rz, -1), "axes heading90");

        // 分離：前方 20m 的車不重疊；同車道追撞重疊，MTV 把公車往 -z 推
        Check(!CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(0, 20, 0),
            out nx, out nz, out depth), "separated ahead");
        Check(CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(0, 7, 0),
            out nx, out nz, out depth), "rear-end overlap");
        Check(Near(nx, 0) && Near(nz, -1) && Near(depth, 0.63f), "rear-end mtv -z depth");
        // 推擠後恰好分離
        Check(!CollisionLogic.TryObbOverlap(Bus(nx * depth, nz * depth, 0), Car(0, 7, 0),
            out nx, out nz, out depth) || depth < 0.011f, "pushout separates");

        // 側擦：右側車貼近，MTV 往 -x
        Check(CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(2.0f, 0, 0),
            out nx, out nz, out depth), "side overlap");
        Check(Near(nx, -1) && Near(nz, 0) && Near(depth, 0.16f), "side mtv -x");

        // 對向車在對向車道（橫向距 3.8m）不重疊；侵入 1.9m 則重疊
        Check(!CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(-3.8f, 0, 180),
            out nx, out nz, out depth), "oncoming lane clear");
        Check(CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(-1.9f, 0, 180),
            out nx, out nz, out depth), "oncoming encroach overlap");

        // 垂直路口車（heading 90）橫切車頭
        Check(CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(0, 6.0f, 90),
            out nx, out nz, out depth), "crossing car overlap");
        Check(!CollisionLogic.TryObbOverlap(Bus(0, 0, 0), Car(0, 7.0f, 90),
            out nx, out nz, out depth), "crossing car clear");

        // 圓-OBB：行人在車頭前 0.2m（r=0.35）重疊、1m 外不重疊
        Check(CollisionLogic.TryCircleObbOverlap(0, 5.6f, 0.35f, Bus(0, 0, 0),
            out nx, out nz, out depth), "ped at bumper overlap");
        Check(Near(nz, 1) && Near(depth, 0.15f), "ped mtv +z");
        Check(!CollisionLogic.TryCircleObbOverlap(0, 6.4f, 0.35f, Bus(0, 0, 0),
            out nx, out nz, out depth), "ped clear ahead");
        // 行人在車側
        Check(CollisionLogic.TryCircleObbOverlap(1.5f, 0, 0.35f, Bus(0, 0, 0),
            out nx, out nz, out depth) && Near(nx, 1), "ped side overlap");
        // 圓心在盒內（穿模）沿最小軸推出
        Check(CollisionLogic.TryCircleObbOverlap(0.5f, 0, 0.35f, Bus(0, 0, 0),
            out nx, out nz, out depth) && Near(nx, 1) && Near(depth, 1.12f),
            "ped center inside pushout");

        // 接近速度：公車 10m/s 追同向 6m/s 車（n 由前車指向公車 = -z）
        Check(Near(CollisionLogic.ClosingSpeed(0, 10, 0, 6, 0, -1), 4f), "closing rear-end");
        // 對向：公車 +z 8、對向 -z 8，n=-z → 接近 16
        Check(Near(CollisionLogic.ClosingSpeed(0, 8, 0, -8, 0, -1), 16f), "closing head-on");
        // 遠離為負
        Check(CollisionLogic.ClosingSpeed(0, 3, 0, 6, 0, -1) < 0f, "separating negative");

        // 分級與保留率單調
        Check(CollisionLogic.ImpactSeverity(0.3f) == 0, "severity scrape");
        Check(CollisionLogic.ImpactSeverity(1f) == 1, "severity light");
        Check(CollisionLogic.ImpactSeverity(3f) == 2, "severity moderate");
        Check(CollisionLogic.ImpactSeverity(9f) == 3, "severity severe");
        Check(CollisionLogic.BusSpeedRetention(0) == 1f
              && CollisionLogic.BusSpeedRetention(3) < CollisionLogic.BusSpeedRetention(1),
              "bus retention monotonic");
        Check(CollisionLogic.NpcSpeedAfterHit(8f, 3) == 0f
              && Near(CollisionLogic.NpcSpeedAfterHit(8f, 1), 4.8f), "npc speed after hit");
        Check(CollisionLogic.NpcStunSeconds(3) > CollisionLogic.NpcStunSeconds(1),
              "npc stun monotonic");
        Check(CollisionLogic.BusRetentionAfterPedHit(10f)
              < CollisionLogic.BusRetentionAfterPedHit(1f), "ped hit retention");
        Check(CollisionLogic.PedDownSeconds(10f) > CollisionLogic.PedDownSeconds(1f),
              "ped down monotonic");

        // v74 碰撞尺寸須涵蓋視覺模型外廓（模型常數見 CollisionLogic 註解）：
        // 公車窗柱 ±1.305/保險桿 ±5.61、汽車車輪 ±0.93/燈具 ±2.27、
        // 機車手臂 ±0.365/車輪 ±0.98、行人手臂 ±0.375
        Check(CollisionLogic.BusHalfW >= 1.305f
              && CollisionLogic.BusHalfL >= 5.61f, "bus size covers model");
        Check(CollisionLogic.CarHalfW >= 0.93f
              && CollisionLogic.CarHalfL >= 2.27f, "car size covers model");
        Check(CollisionLogic.ScooterHalfW >= 0.365f
              && CollisionLogic.ScooterHalfL >= 0.98f, "scooter size covers model");
        Check(CollisionLogic.PedRadius >= 0.375f, "ped radius covers model");
        // 車道淨空：公車(1.9)與機車(3.85)並行不重疊、對向汽車不重疊
        Check(1.9f + CollisionLogic.BusHalfW
              < 3.85f - CollisionLogic.ScooterHalfW, "bus/scooter lane clearance");
        Check(2f * 1.9f > 2f * CollisionLogic.CarHalfW,
              "oncoming car lane clearance");

        // v76 分隔島膠囊：中心線 x=0、z -20..20，緣石半寬 0.95，
        // 公車雙圓 r=1.35。內側車道中心 2.35 恰好淨空（2.35>2.30）、
        // 壓到 2.0 重疊且法線 +x、對向側 -2.0 法線 -x、
        // 島端外（z=25，退縮淨空）不重疊、圓心在中心線上確定性推出
        Check(!CollisionLogic.TryCircleSegmentOverlap(2.35f, 0, 1.35f,
            0, -20, 0, 20, 0.95f, out nx, out nz, out depth),
            "median inner lane clear");
        Check(CollisionLogic.TryCircleSegmentOverlap(2.0f, 0, 1.35f,
            0, -20, 0, 20, 0.95f, out nx, out nz, out depth)
            && Near(nx, 1) && Near(depth, 0.30f), "median encroach pushout +x");
        Check(CollisionLogic.TryCircleSegmentOverlap(-2.0f, 0, 1.35f,
            0, -20, 0, 20, 0.95f, out nx, out nz, out depth)
            && Near(nx, -1), "median oncoming side pushout -x");
        Check(!CollisionLogic.TryCircleSegmentOverlap(0, 25f, 1.35f,
            0, -20, 0, 20, 0.95f, out nx, out nz, out depth),
            "median end gap clear");
        Check(CollisionLogic.TryCircleSegmentOverlap(0, 0, 1.35f,
            0, -20, 0, 20, 0.95f, out nx, out nz, out depth)
            && Near(Math.Abs(nx), 1) && Near(depth, 2.30f),
            "median centerline deterministic pushout");

        Console.WriteLine(failures == 0 ? "ALL PASS" : failures + " FAILURES");
        return failures == 0 ? 0 : 1;
    }
}
