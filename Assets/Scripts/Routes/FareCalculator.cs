namespace KaohsiungSim.Routes
{
    /// <summary>乘客票種（v14：每位 NPC 上車時即固定票種，下車依里程扣款）。</summary>
    public enum TicketKind
    {
        Full,          // 全票
        Student,       // 學生票（公車 10/段；捷運無學生票，以全票計）
        Half,          // 半票
        SeniorPoints,  // 敬老/博愛卡扣點（公車 8 點/段；捷運半價近似）
        Pass,          // 通勤月票/定期票（不另收費，仍須刷卡）
        Qr,            // QR 乘車碼掃碼（同全票）
        Locked,        // 鎖卡：上車特許扣款（解卡 15 + 車資 15），下車不再扣
    }

    /// <summary>
    /// v14 里程計費（2026-12-14 查證，來源見 Docs/V14_NOTES.md）：
    /// 公車里程段次制：8 公里內一段、逾 8 公里兩段；
    /// 全票 15/30、學生 10/20、半票 8/16、敬老博愛扣 8/16 點。
    /// 捷運里程計費：5 公里內 20 元，之後每 2 公里加 5 元，
    /// 17–20 公里 55 元、逾 20 公里上限 60 元；半票/敬老半價（四捨五入至元）。
    /// 距離以路線 path 累計距離（站間投影）近似，非官方計費里程。
    /// </summary>
    public static class FareCalculator
    {
        public const float BusZoneLimitM = 8000f;

        /// <summary>公車段數：8 公里（含）內 1 段，逾 8 公里 2 段。</summary>
        public static int BusSegments(float distanceM)
        {
            return distanceM > BusZoneLimitM ? 2 : 1;
        }

        /// <summary>下車扣款金額（元）。敬老扣點與月票回傳 0（點數另計）。</summary>
        public static int AlightingFare(TransportMode mode, TicketKind kind,
                                        float distanceM)
        {
            if (kind == TicketKind.Pass || kind == TicketKind.Locked)
                return 0;
            if (mode == TransportMode.Metro)
            {
                int baseFare = MetroBaseFare(distanceM);
                if (kind == TicketKind.Half || kind == TicketKind.SeniorPoints)
                    return (baseFare + 1) / 2; // 半價近似（進位至元）
                return baseFare; // 全票/學生/QR 同價
            }
            int seg = BusSegments(distanceM);
            switch (kind)
            {
                case TicketKind.Student: return 10 * seg;
                case TicketKind.Half: return 8 * seg;
                case TicketKind.SeniorPoints: return 0;
                default: return 15 * seg; // Full / Qr
            }
        }

        /// <summary>敬老/博愛扣點（僅公車；捷運以半價金額計，點數 0）。</summary>
        public static int SeniorPoints(TransportMode mode, TicketKind kind,
                                       float distanceM)
        {
            if (mode != TransportMode.Bus || kind != TicketKind.SeniorPoints)
                return 0;
            return 8 * BusSegments(distanceM);
        }

        /// <summary>捷運全票里程票價（20–60 元級距）。</summary>
        public static int MetroBaseFare(float distanceM)
        {
            float km = distanceM / 1000f;
            if (km <= 5f) return 20;
            if (km <= 7f) return 25;
            if (km <= 9f) return 30;
            if (km <= 11f) return 35;
            if (km <= 13f) return 40;
            if (km <= 15f) return 45;
            if (km <= 17f) return 50;
            if (km <= 20f) return 55;
            return 60;
        }

        /// <summary>上車即扣金額：僅鎖卡特許扣款（解卡 15 + 車資 15）。</summary>
        public static int BoardingFare(TicketKind kind)
        {
            return kind == TicketKind.Locked ? 30 : 0;
        }

        /// <summary>自測用：票價表關鍵邊界檢查，全過回傳 true。</summary>
        public static bool SelfTest(out string detail)
        {
            bool ok =
                AlightingFare(TransportMode.Bus, TicketKind.Full, 7900f) == 15
                && AlightingFare(TransportMode.Bus, TicketKind.Full, 8000f) == 15
                && AlightingFare(TransportMode.Bus, TicketKind.Full, 8100f) == 30
                && AlightingFare(TransportMode.Bus, TicketKind.Student, 8100f) == 20
                && AlightingFare(TransportMode.Bus, TicketKind.Half, 8100f) == 16
                && AlightingFare(TransportMode.Bus, TicketKind.Qr, 3000f) == 15
                && SeniorPoints(TransportMode.Bus, TicketKind.SeniorPoints, 8100f) == 16
                && SeniorPoints(TransportMode.Bus, TicketKind.SeniorPoints, 3000f) == 8
                && AlightingFare(TransportMode.Bus, TicketKind.Pass, 12000f) == 0
                && BoardingFare(TicketKind.Locked) == 30
                && AlightingFare(TransportMode.Bus, TicketKind.Locked, 12000f) == 0
                && MetroBaseFare(4000f) == 20
                && MetroBaseFare(6000f) == 25
                && MetroBaseFare(16000f) == 50
                && MetroBaseFare(19000f) == 55
                && MetroBaseFare(21000f) == 60
                && AlightingFare(TransportMode.Metro, TicketKind.Half, 4000f) == 10;
            detail = "busFull8.1km=" + AlightingFare(TransportMode.Bus, TicketKind.Full, 8100f)
                     + " metro21km=" + MetroBaseFare(21000f);
            return ok;
        }
    }
}
