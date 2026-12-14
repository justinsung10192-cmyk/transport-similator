using System;
using System.Collections.Generic;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 建築模板庫（v47，商業架構）：把現行程序建築（OSM 佔地擠出 +
    /// 11 種立面貼圖變體 + 騎樓/屋頂明細）註冊為 AssetEntry，
    /// 讓 v46 效能預算守門有真實輸入，而非評估空集合。
    /// 純邏輯（無 UnityEngine 依賴，可獨立驗證，
    /// 見 tools/building_template_test.py）。
    ///
    /// 面數來源（公式推導，非實測幀數據）：
    /// - 擠出：牆面每邊 1 quad = 2 面，屋頂三角化 = 邊數-2 面
    ///   （Core.MeshBuilder.AddExtrudedPolygon）。
    /// - 盒 = 12 面（AddBox）；圓柱 10 段 = 側 20 + 頂蓋 10 = 30 面
    ///   （AddCylinder）；水塔錐蓋 AddCanopy 10 段 = 環帶 80 + 兩端 20
    ///   = 100 面。騎樓/屋頂明細的盒數依 MapStreaming.TileMeshBuilder
    ///   的 BuildArcade / BuildRoofDetail 實際呼叫計數。
    /// - 立面變體只有貼圖差異、幾何相同：11 條型錄條目 InstanceCount=0，
    ///   幾何只計入聚合條目 building.extruded，避免重複計。
    ///
    /// 規劃實例數（上界估計，誠實標註）：
    /// - 建築棟數：2026-12-15 實測現行 MapTiles 全 2,031 分塊，
    ///   載入窗口（半徑 r 的 (2r+1)^2 分塊）最壞棟數
    ///   r1=975 / r2=1,687 / r3=2,660 / r4=3,562；代表邊數取 7
    ///   （最壞窗口平均約 6.7 邊，向上取整偏保守）。
    /// - 明細：每 tile 硬上限（本類常數，TileMeshBuilder 共用同一來源）
    ///   × 分塊數。這是「每分塊同時填滿上限」的規劃上界，
    ///   不是實際同屏面數：實際值受雜湊門檻、面積/幾何條件與
    ///   視錐剔除影響，只會更低。守門超支的語意是
    ///   「上界已超過預算，需降明細密度或校準預算」，不是宣稱掉幀。
    /// - v48 tier 化明細密度：每 tile 明細上限依品質級分級
    ///   （CapsFor，規劃與 TileMeshBuilder 生成共用同一張表）。
    ///   街景可見的騎樓少砍、地面視角少見的屋頂明細多砍；
    ///   High/Ultra 維持 v47 全量。規劃條目以 LodInstanceCounts
    ///   表達每級實例數，預算守門的降級建議因此真正生效：
    ///   上限是先到先得截斷（feature 順序），不是均勻稀疏化；
    ///   實際密度分佈未經真機/截圖驗證。
    /// - v49 街景資產註冊：樹/路燈/停放車/招牌依生成規則以現行
    ///   MapTiles 道路長度估計最壞窗口實例數（tools/
    ///   measure_street_assets.py，期望值估計非實測生成數），
    ///   行人為全域固定 10 名；infill 補房保留率未量測、尚未註冊。
    ///   街景每 tile 上限同樣 tier 化（StreetCapsFor，生成器共用）。
    ///   註冊後規劃上界：Low(r2) 534,257 &gt; 350,000、
    ///   Medium(r3) 1,350,052 &gt; 700,000、High(r3) 1,674,771
    ///   &gt; 1,500,000——三級皆超支，守門第一次看到接近完整的
    ///   總量。超支語意仍是「上界超過初始預算」：上界含視錐外
    ///   分塊與先到先得截斷的保守成分，預算本身亦未經真機
    ///   profiling 校準；下一步是量測明細實際數與預算校準，
    ///   不得直接調高預算宣稱通過。
    /// - v50 樹冠 LOD 段數分級：TreeCanopySegmentsFor 單一來源
    ///   （Low 5 / Medium 6 / High 7 / Ultra 9 段），規劃
    ///   LodTriangles 與 TileMeshBuilder 實際 AddCanopy 共用；
    ///   樹幹維持 5 段。規劃上界降為 Low(r2) 504,257、
    ///   Medium(r3) 1,305,952，High 不變 1,674,771，三級仍
    ///   超支——段數分級只削減一部分，不得宣稱已達預算。
    /// - v51 infill 補房註冊：tools/measure_infill.py 逐行複刻
    ///   InfillBuilder 確定性規則重演全 2,031 分塊（非期望值
    ///   估計，差異僅 float32/64 邊界個案）：每 tile 中位數 63、
    ///   360 分塊打滿 150 上限；r3 最壞窗口 6,715 棟此前完全
    ///   未註冊（約 39 萬面）。上限 tier 化（InfillCapFor
    ///   Low 75 / Medium 110 / High·Ultra 150，生成器共用），
    ///   各級最壞窗口皆實測重演。註冊後規劃上界 Low(r2)
    ///   613,007、Medium(r3) 1,607,900、High(r3) 2,064,241，
    ///   三級仍超支——守門至此涵蓋建築/明細/街景/補房/行人，
    ///   剩餘未註冊：道路/地面/標線/號誌/地標/車站特區/NPC 車流。
    /// - v52 道路面/標線/斑馬線/號誌註冊：tools/
    ///   measure_road_surface.py 重演 BuildRoad/BuildCrosswalks
    ///   幾何呼叫計數（非估計）。量測揭露人行道伸縮縫佔標線
    ///   quad 約八成（全圖 448 萬/561 萬），故伸縮縫間距
    ///   tier 化（SeamSpacingFor Low 12m / Medium 6m /
    ///   High·Ultra 3m，生成器共用同一來源）；其餘道路幾何
    ///   不分級。註冊後規劃上界 Low(r2) 864,587、Medium(r3)
    ///   2,172,732、High(r3) 2,874,997，三級仍大幅超支——
    ///   上界含視錐外分塊與全部標線，預算未經真機校準；
    ///   下一步是明細/標線實際同屏量測與預算校準，不得調高
    ///   預算宣稱通過。剩餘未註冊：地面/綠地/水體/軌道/
    ///   地標/車站特區/NPC 車流/玩家載具。
    /// - v53 地面/綠地/水體/土地利用/軌道/站牌註冊：tools/
    ///   measure_ground_surface.py 重演 Build 分派幾何呼叫計數
    ///   （含 v38 環拼接、CleanPolygon 抽稀、地標攔截排除）。
    ///   量測揭露軌道面數八成來自隧道環框/高架橋墩（全圖
    ///   16.0 萬/19.6 萬面），故環框間距 tier 化
    ///   （RailFrameSpacingFor Low 72m / Medium 54m /
    ///   High·Ultra 36m，生成器共用同一來源）；綠地/水體/
    ///   土地利用為真實地理不分級。全域地面 Plane 200 面
    ///   另註冊。註冊後規劃上界 Low(r2) 910,298、Medium(r3)
    ///   2,246,584、High(r3) 2,967,389，三級仍大幅超支——
    ///   語意同前，不得調高預算宣稱通過。剩餘未註冊：
    ///   地標/車站特區/NPC 車流/玩家載具/招牌文字面。
    /// - v54–v57 車流/玩家載具/乘客/站牌/站體註冊與人形
    ///   低多邊形球（144 面）後，規劃上界 Low(r2) 1,002,128、
    ///   Medium(r3) 2,338,414、High(r3) 3,059,219。
    /// - v58 地標/特區天棚段註冊（tools/
    ///   measure_landmarks_district.py 鏡像重演，非 Unity
    ///   實測）：地標聚合 1,886 面（八五/大遠百/雄女四棟/
    ///   苓雅市場/光榮碼頭，依現行分塊環邊數計數）；特區
    ///   天棚+綠之丘段 209,201 面（固定座標逐迴圈鏡像，
    ///   植栽 76,554 與綠丘欄杆 44,022 為最大宗）。兩者皆
    ///   固定計入不隨窗口縮放（地標/特區僅在特定分塊，
    ///   窗口未涵蓋時實際為 0，屬上界慣例）。註冊後上界
    ///   Low(r2) 1,213,215、Medium(r3) 2,549,501、
    ///   High(r3) 3,270,306，三級仍大幅超支，不得調高
    ///   預算宣稱通過。特區其餘段（大廳/廣場/公車站/招牌/
    ///   家具）與雄中紅樓尚未註冊：v58 起特區/地標建置
    ///   改 delta 量測 log（首次取桶 baseline 差值，不含
    ///   共享一般幾何），待首次建置執行以 log 實測值
    ///   補註冊全量並校準本鏡像。剩餘未註冊：特區其餘段/
    ///   紅樓/舊站 Meshy GLB/招牌與車輛文字面。
    /// - v59 天棚/綠丘密度分級（RailingPostSpacingFor +
    ///   GreenHillPlantStepScaleFor 單一來源，StationDistrict
    ///   生成器共用）：欄杆直柱間距 Low 1.65m / Medium
    ///   1.10m / High·Ultra 0.55m（特區全域欄杆皆適用，
    ///   含未註冊段）；綠丘草丘/植栽步距倍率 Low 1.6 /
    ///   Medium 1.3 / High·Ultra 1.0。天棚段鏡像重演
    ///   Low 120,712 / Medium 144,480 / High 209,201 面，
    ///   規劃上界 Low(r2) 1,124,726、Medium(r3)
    ///   2,484,780、High(r3) 3,270,306 不變，三級仍超支。
    ///   High 密度與 v58 完全相同（視覺不變）；Low/Medium
    ///   疏密差異未經截圖/真機驗證。
    /// - v60 站體距離串流（StationStreamRadiusFor 單一來源，
    ///   StopSignBuilder.StopStreamer 共用）：站牌/站體逐站
    ///   GameObject、合併家具改每 4 站一 chunk，超出半徑
    ///   （Low 600 / Medium 900 / High 1300 / Ultra 1600m，
    ///   霧 780–1500m、far 1600m 內）整組停用。串流站數
    ///   上界以現行路線 JSON 沿線取樣重演（tools/
    ///   measure_station_streaming.py）：公車 10/13/18/22、
    ///   捷運 2/3/4/4，規劃再加 chunk 溢出 +3 站保守計。
    ///   規劃上界 Low(r2) 1,072,445、Medium(r3) 2,435,622、
    ///   High(r3) 3,225,025，三級仍超支。彈入/彈出與
    ///   停用後乘客/導航不受影響未經截圖/真機驗證。
    /// </summary>
    public static class BuildingTemplateLibrary
    {
        // 每 tile（500m 分塊）明細硬上限（High/Ultra 全量）：單一來源，
        // MapStreaming.TileMeshBuilder 經 CapsFor 引用，改上限只改這裡。
        public const int MaxParapetsPerTile = 50;
        public const int MaxTanksPerTile = 36;
        public const int MaxShedsPerTile = 32;
        public const int MaxStairwellsPerTile = 36;
        public const int MaxArcadesPerTile = 36;

        /// <summary>單一品質級的每 tile 明細上限（v48）。</summary>
        public struct DetailCaps
        {
            public int Arcades, Parapets, Tanks, Sheds, Stairwells;
        }

        /// <summary>
        /// 明細密度分級表（v48）：單調不減（級越高上限越高或相等），
        /// Low/Medium 依上界預算反推並留餘裕，High/Ultra 全量。
        /// </summary>
        public static DetailCaps CapsFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return new DetailCaps { Arcades = 32, Parapets = 35,
                        Tanks = 22, Sheds = 19, Stairwells = 22 };
                case QualityTier.Medium:
                    return new DetailCaps { Arcades = 34, Parapets = 42,
                        Tanks = 30, Sheds = 27, Stairwells = 30 };
                default: // High / Ultra 全量
                    return new DetailCaps {
                        Arcades = MaxArcadesPerTile,
                        Parapets = MaxParapetsPerTile,
                        Tanks = MaxTanksPerTile,
                        Sheds = MaxShedsPerTile,
                        Stairwells = MaxStairwellsPerTile };
            }
        }

        // 街景每 tile 硬上限（High/Ultra 全量，v49 單一來源）：
        // TileMeshBuilder / ShopSignBuilder 經 StreetCapsFor 引用。
        public const int MaxTreesPerTile = 120;
        public const int MaxLampsPerTile = 80;
        public const int MaxParkedPerTile = 90;
        public const int MaxSignsPerTile = 42;
        /// <summary>補房每 tile 硬上限（High/Ultra 全量，v51 單一來源）。</summary>
        public const int MaxInfillPerTile = 150;
        /// <summary>
        /// 人行道伸縮縫間距分級（v52 單一來源）：TileMeshBuilder
        /// 生成與規劃共用。伸縮縫為標線 quad 最大宗，低級拉開
        /// 間距省面；視覺差異未經截圖/真機驗證。
        /// </summary>
        public static float SeamSpacingFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 12f;
                case QualityTier.Medium: return 6f;
                default: return 3f; // High / Ultra 全量
            }
        }

        /// <summary>
        /// 軌道環框/橋墩間距分級（v53 單一來源）：TileMeshBuilder
        /// 生成與規劃共用。環框為軌道面數最大宗，低級拉開間距
        /// 省面；視覺差異未經截圖/真機驗證。
        /// </summary>
        public static float RailFrameSpacingFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 72f;
                case QualityTier.Medium: return 54f;
                default: return 36f; // High / Ultra 全量
            }
        }

        /// <summary>
        /// 特區欄杆直柱間距分級（v59 單一來源）：
        /// StationDistrictBuilder.Railing 生成與天棚段規劃
        /// 共用。直柱為綠丘欄杆面數最大宗，低級拉開間距
        /// 省面（橫桿不變）；視覺差異未經截圖/真機驗證。
        /// </summary>
        public static float RailingPostSpacingFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 1.65f;
                case QualityTier.Medium: return 1.10f;
                default: return 0.55f; // High / Ultra 全量
            }
        }

        /// <summary>
        /// 綠之丘草丘/植栽步距倍率分級（v59 單一來源）：
        /// StationDistrictBuilder 天棚段生成與規劃共用。
        /// 倍率越大植栽越疏（步距等比放大）；High/Ultra
        /// 1.0 與 v58 相同。視覺差異未經截圖/真機驗證。
        /// </summary>
        public static float GreenHillPlantStepScaleFor(
            QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 1.6f;
                case QualityTier.Medium: return 1.3f;
                default: return 1.0f; // High / Ultra 全量
            }
        }

        /// <summary>全域地面面數：Unity Plane primitive 10x10 格。</summary>
        public static int GroundPlaneTriangles() { return 200; }

        /// <summary>行人全域固定數（人行道 6 + 穿越 4，非每 tile）。</summary>
        public const int PedestrianCount = 10;

        /// <summary>單一品質級的每 tile 街景上限（v49）。</summary>
        public struct StreetCaps
        {
            public int Trees, Lamps, Parked, Signs;
        }

        /// <summary>
        /// 街景密度分級表（v49）：單調不減，Low 半量、Medium 約
        /// 三分之二、High/Ultra 全量。先到先得截斷，視覺分佈
        /// 未經截圖/真機驗證。
        /// </summary>
        public static StreetCaps StreetCapsFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return new StreetCaps { Trees = 60, Lamps = 40,
                        Parked = 45, Signs = 21 };
                case QualityTier.Medium:
                    return new StreetCaps { Trees = 90, Lamps = 60,
                        Parked = 68, Signs = 32 };
                default: // High / Ultra 全量
                    return new StreetCaps {
                        Trees = MaxTreesPerTile,
                        Lamps = MaxLampsPerTile,
                        Parked = MaxParkedPerTile,
                        Signs = MaxSignsPerTile };
            }
        }

        /// <summary>
        /// 補房上限分級（v51）：InfillBuilder 生成與規劃共用。
        /// 先到先得截斷（寬路優先排序），低級街景覆蓋變疏，
        /// 視覺分佈未經截圖/真機驗證。
        /// </summary>
        public static int InfillCapFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 75;
                case QualityTier.Medium: return 110;
                default: return MaxInfillPerTile;
            }
        }

        /// <summary>規劃代表邊數（最壞窗口平均約 6.7，向上取整）。</summary>
        public const int RepresentativeEdges = 7;
        /// <summary>騎樓規劃代表面寬（m）；實際依臨路面長度，柱數隨之變。</summary>
        public const float RepresentativeArcadeFrontageM = 12f;

        /// <summary>
        /// 11 種立面變體名稱，順序與 Core.SimMaterials.FacadeTexture
        /// 的 variant 編號一致（v12 六種 + v13 三種 + v17 兩種）。
        /// </summary>
        public static readonly string[] FacadeNames =
        {
            "公寓陽台", "透天鐵窗", "二丁掛磁磚", "玻璃帷幕",
            "洗石子老屋", "現代大樓", "騎樓店面", "磁磚公寓",
            "鐵皮加蓋", "老公寓", "透天新式",
        };

        const int BoxTriangles = 12;

        /// <summary>佔地擠出面數：牆 2×邊數 + 屋頂（邊數-2）。</summary>
        public static int ExtrudedTriangles(int edges)
        {
            return edges < 3 ? 0 : 2 * edges + (edges - 2);
        }

        /// <summary>
        /// 騎樓面數：頂板+楣樑+店面帶 3 盒、柱列（約 4.5m 一柱，
        /// 同 TileMeshBuilder 公式）、地坪 1 quad。
        /// </summary>
        public static int ArcadeTriangles(float frontageM)
        {
            int cols = Math.Max(2,
                (int)Math.Round(frontageM / 4.5f) + 1);
            return 3 * BoxTriangles + cols * BoxTriangles + 2;
        }

        /// <summary>女兒牆面數上界：每邊 1 盒（短邊略過只會更少）。</summary>
        public static int ParapetTriangles(int edges)
        {
            return edges < 3 ? 0 : edges * BoxTriangles;
        }

        /// <summary>水塔面數：基座盒 + 10 段筒身 + 10 段錐蓋。</summary>
        public static int WaterTankTriangles()
        {
            return BoxTriangles + 30 + 100;
        }

        /// <summary>鐵皮加蓋面數：本體+屋頂+門 3 盒。</summary>
        public static int ShedTriangles() { return 3 * BoxTriangles; }

        /// <summary>樓梯間小屋面數：本體+屋頂 2 盒。</summary>
        public static int StairwellTriangles() { return 2 * BoxTriangles; }

        /// <summary>
        /// 樹冠段數分級（v50 單一來源）：TileMeshBuilder 實際
        /// AddCanopy 與規劃面數共用。Low/Medium 減段省面，
        /// High 維持 v49 的 7 段，Ultra 升 9 段保留品質空間。
        /// 視覺差異（低段數稜角）未經截圖/真機驗證。
        /// </summary>
        public static int TreeCanopySegmentsFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 5;
                case QualityTier.Medium: return 6;
                case QualityTier.Ultra: return 9;
                default: return 7; // High
            }
        }

        /// <summary>
        /// 行道樹面數（依級）：樹穴 quad 2 + 5 段樹幹
        /// （側 10 + 頂蓋 5）+ 樹冠（4 環帶 + 兩端 = 10×段數）。
        /// </summary>
        public static int TreeTrianglesFor(QualityTier tier)
        {
            return 2 + 15 + 10 * TreeCanopySegmentsFor(tier);
        }

        /// <summary>High 全量行道樹面數（v49 相容入口）。</summary>
        public static int TreeTriangles()
        {
            return TreeTrianglesFor(QualityTier.High);
        }

        /// <summary>路燈面數：5 段桿 15 + 基座/燈臂/燈頭 3 盒。</summary>
        public static int LampTriangles()
        {
            return 15 + 3 * BoxTriangles;
        }

        /// <summary>
        /// 停放車輛面數上界：汽車 7 盒（車身/玻璃/車頂/4 輪）；
        /// 機車僅 2 盒，取汽車為規劃上界。
        /// </summary>
        public static int ParkedTriangles() { return 7 * BoxTriangles; }

        /// <summary>
        /// 招牌面數估計：Unity Cylinder primitive 約 80 面（估計，
        /// 未實測）+ 燈箱盒 12 + 直排字 quad 2。
        /// </summary>
        public static int SignTriangles() { return 80 + BoxTriangles + 2; }

        /// <summary>
        /// 補房面數上界：矩形擠出 10 + 店面帶/招牌 fascia/
        /// 女兒牆前緣 3 盒 + 鐵皮加蓋 1 盒（實際 34% 機率，
        /// 取上界與停放車一致）。
        /// </summary>
        public static int InfillTriangles()
        {
            return ExtrudedTriangles(4) + 4 * BoxTriangles;
        }

        /// <summary>v57 人形頭部低多邊形球面數：Core
        /// LowPolyPrimitives 共用單位球 12 經度 × 7 緯度帶
        /// = 144 面（公式鏡像驗證，取代 Sphere primitive
        /// 約 768 面估計）。改段數須同步該檔與
        /// tools/measure_lowpoly_sphere.py。</summary>
        public const int HeadSphereTriangles = 12 * 2 * (7 - 1);

        /// <summary>
        /// 行人面數：7 盒（軀幹/頭髮/四肢/背包）+ v57
        /// 低多邊形頭球 144 面。
        /// </summary>
        public static int PedestrianTriangles()
        {
            return 7 * BoxTriangles + HeadSphereTriangles;
        }

        /// <summary>號誌面數：6 段桿（側 12+頂蓋 6）+ 燈箱盒 + 三色燈 3 盒。</summary>
        public static int SignalTriangles()
        {
            return 18 + 4 * BoxTriangles;
        }

        /// <summary>NPC 車流全域固定數（TrafficManager，公車模式）。</summary>
        public const int NpcCarCount = 8;
        public const int NpcScooterCount = 6;

        /// <summary>
        /// NPC 汽車面數（v54，tools/measure_vehicles.py 靜態清點）：
        /// 車身/座艙/車頂/頭燈×2/尾燈×2/車輪×4 = 11 盒。
        /// </summary>
        public static int NpcCarTriangles() { return 11 * BoxTriangles; }

        /// <summary>
        /// NPC 機車面數：車身 8 盒 + 騎士手腳 4 盒 + v57
        /// 低多邊形安全帽球 144 面。
        /// </summary>
        public static int NpcScooterTriangles()
        {
            return 12 * BoxTriangles + HeadSphereTriangles;
        }

        /// <summary>
        /// 玩家公車面數：118 盒（含內裝/座椅/方向盤框 20 段）+
        /// 11 Cylinder primitive（風扇/車輪/輪轂/方向盤轂，
        /// 約 80 面/個估計，未實測）。TextMesh 文字面未計。
        /// </summary>
        public static int PlayerBusTriangles()
        {
            return 118 * BoxTriangles + 11 * 80;
        }

        /// <summary>
        /// 玩家捷運面數：344 盒（3 節車廂 172 + 內裝/隧道殼 172；
        /// 隧道殼僅地下顯示，規劃取上界）。TextMesh 文字面未計。
        /// 公車/捷運模式互斥，規劃同時計兩者為高估上界。
        /// </summary>
        public static int PlayerMetroTriangles()
        {
            return 344 * BoxTriangles;
        }

        /// <summary>候車乘客規劃上界人數（v56）：EnsureWaiting
        /// 維持目標站前後共 3 站、捷運每站最多 10 人
        /// （4 + hash % 7）；公車每站最多 4 人。車上乘客
        /// 模型隱藏不渲染；下車/離開為短暫過渡未計入。</summary>
        public const int PassengerMaxWaiting = 30;

        /// <summary>
        /// 乘客面數上界（v56 清點、v57 球體優化）：學生個性
        /// 最重——背包+雙鞋 3 盒、身體/雙腿/雙臂 5 Cylinder
        /// primitive（約 80 面/個估計，未實測）、頭+頭髮
        /// 2 低多邊形球（144 面/個）。TextMesh 氣泡未計。
        /// </summary>
        public static int PassengerTriangles()
        {
            return 3 * BoxTriangles + 5 * 80 + 2 * HeadSphereTriangles;
        }

        /// <summary>單方向公車站數上界（83 去程 46 站，
        /// 現行路線資料量測；路線擴充後須重測）。</summary>
        public const int BusStopMaxCount = 46;

        /// <summary>
        /// 公車站牌+候車亭面數上界（v56）：站牌桿 Cylinder
        /// 約 80 面 + 牌面/正背色帶 3 盒；完整候車亭合併
        /// mesh 20 盒 + 垃圾桶 7 段圓柱（側 14+頂蓋 7）。
        /// 簡易亭更少，取完整亭為上界。站名文字面未計。
        /// </summary>
        public static int BusStopTriangles()
        {
            return 80 + 3 * BoxTriangles + 20 * BoxTriangles + 21;
        }

        /// <summary>單方向捷運站數（紅線 25 站，現行路線
        /// 資料量測；路線擴充後須重測）。</summary>
        public const int MetroStationMaxCount = 25;

        /// <summary>
        /// 站體串流半徑分級（v60 單一來源）：StopSignBuilder
        /// .StopStreamer 生成/停用與規劃共用。半徑內站牌/
        /// 站體/家具 chunk 啟用、超出停用（遲滯 +80m 防閃爍，
        /// 見 StopStreamer）。Low/Medium 半徑在霧內，彈入
        /// 可能可見，未經截圖/真機驗證。
        /// </summary>
        public static float StationStreamRadiusFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 600f;
                case QualityTier.Medium: return 900f;
                case QualityTier.High: return 1300f;
                default: return 1600f; // Ultra = far plane
            }
        }

        /// <summary>合併家具 chunk 站數（v60）：每 chunk 啟用
        /// 條件為 chunk 內任一站進半徑，規劃溢出上界 = 此值-1。</summary>
        public const int StationFurnitureChunkStops = 4;

        /// <summary>
        /// 串流後同時啟用公車站數規劃上界（v60，依級）：
        /// 沿線取樣最壞 10/13/18/22 + chunk 溢出 3。
        /// 路線擴充後須重跑 measure_station_streaming.py。
        /// </summary>
        public static int StreamedBusStopsFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 13;
                case QualityTier.Medium: return 16;
                case QualityTier.High: return 21;
                default: return 25;
            }
        }

        /// <summary>
        /// 串流後同時啟用捷運站數規劃上界（v60，依級）：
        /// 沿線取樣最壞 2/3/4/4 + chunk 溢出 3。
        /// </summary>
        public static int StreamedMetroStationsFor(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 5;
                case QualityTier.Medium: return 6;
                default: return 7;
            }
        }

        /// <summary>
        /// 捷運站體面數上界（v56，地下站）：站牌 80+3 盒、
        /// 月台座椅合併 mesh 12 盒、站體 51 盒（兩側月台/
        /// 警戒線/月台門/白線/雨棚/牆/色帶/燈列 + 懸掛牌/
        /// 吊桿/出入口）、雨棚柱 14 Cylinder 約 80 面/個。
        /// 高架站無牆/燈列更少，取地下站為上界。文字未計。
        /// </summary>
        public static int MetroStationTriangles()
        {
            return 15 * 80 + 66 * BoxTriangles;
        }

        /// <summary>v58 地標聚合面數（鏡像量測，見類別註解）：
        /// 八五 180 + 大遠百 150 + 雄女四棟 128 + 苓雅市場
        /// 840 + 光榮碼頭 588。招牌文字面未計。改地標幾何
        /// 須重跑 tools/measure_landmarks_district.py。</summary>
        public const int LandmarkTriangles = 1886;

        /// <summary>v58 車站特區天棚+綠之丘段面數（鏡像量測，
        /// 見類別註解）：僅 BuildCanopyAndGreenHill 一段，
        /// 特區全量待 delta log 實測補註冊。改天棚幾何須
        /// 重跑 tools/measure_landmarks_district.py。
        /// v59 起逐級（欄杆柱距/植栽步距分級），本常數為
        /// High/Ultra 全量值。</summary>
        public const int StationCanopyTriangles = 209201;
        public const int StationCanopyTrianglesLow = 120712;
        public const int StationCanopyTrianglesMedium = 144480;

        /// <summary>天棚段逐級面數（v59 鏡像重演）。</summary>
        public static int StationCanopyTrianglesFor(
            QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return StationCanopyTrianglesLow;
                case QualityTier.Medium:
                    return StationCanopyTrianglesMedium;
                default: return StationCanopyTriangles;
            }
        }

        /// <summary>
        /// 載入窗口最壞建築棟數（2026-12-15 實測現行分塊資料，
        /// 見類別註解）；資料擴區後須重測更新，不得沿用舊值宣稱。
        /// </summary>
        public static int WorstCaseBuildings(int radiusTiles)
        {
            switch (radiusTiles)
            {
                case 1: return 975;
                case 2: return 1687;
                case 3: return 2660;
                case 4: return 3562;
                default: return -1; // 未量測半徑：不猜
            }
        }

        /// <summary>
        /// 街景最壞窗口實例數（v49，High 全量上限下以生成規則
        /// 估計，tools/measure_street_assets.py 於現行 2,031 分塊
        /// 量測；順序 樹/路燈/停放/招牌）。未量測半徑回 null 不猜。
        /// </summary>
        public static int[] WorstCaseStreetAssets(int radiusTiles)
        {
            switch (radiusTiles)
            {
                case 1: return new[] { 1080, 720, 495, 168 };
                case 2: return new[] { 3000, 2000, 1069, 351 };
                case 3: return new[] { 5880, 3901, 1693, 598 };
                case 4: return new[] { 9644, 6312, 2372, 817 };
                default: return null;
            }
        }

        /// <summary>
        /// 補房最壞窗口實例數（v51，measure_infill.py 重演量測；
        /// 順序 Low/Medium/High/Ultra 上限 75/110/150/150）。
        /// 未量測半徑回 null 不猜。
        /// </summary>
        public static int[] WorstCaseInfill(int radiusTiles)
        {
            switch (radiusTiles)
            {
                case 1: return new[] { 675, 990, 1350, 1350 };
                case 2: return new[] { 1875, 2750, 3721, 3721 };
                case 3: return new[] { 3659, 5206, 6715, 6715 };
                case 4: return new[] { 5915, 8211, 10443, 10443 };
                default: return null;
            }
        }

        /// <summary>
        /// 道路最壞窗口實例數（v52，measure_road_surface.py 重演
        /// 量測）：四列依序路面/標線/斑馬線（單位 quad=2 面）與
        /// 號誌（單位座=66 面），每列為 Low/Medium/High/Ultra
        /// 實例數（僅標線隨伸縮縫間距分級）。未量測半徑回 null。
        /// </summary>
        public static int[][] WorstCaseRoadSurface(int radiusTiles)
        {
            switch (radiusTiles)
            {
                case 1: return new[] {
                    new[] { 8627, 8627, 8627, 8627 },
                    new[] { 31051, 43350, 68423, 68423 },
                    new[] { 3550, 3550, 3550, 3550 },
                    new[] { 248, 248, 248, 248 } };
                case 2: return new[] {
                    new[] { 22379, 22379, 22379, 22379 },
                    new[] { 80088, 113392, 179926, 179926 },
                    new[] { 7021, 7021, 7021, 7021 },
                    new[] { 494, 494, 494, 494 } };
                case 3: return new[] {
                    new[] { 40621, 40621, 40621, 40621 },
                    new[] { 144178, 205714, 328676, 328676 },
                    new[] { 10737, 10737, 10737, 10737 },
                    new[] { 768, 768, 768, 768 } };
                case 4: return new[] {
                    new[] { 64580, 64580, 64580, 64580 },
                    new[] { 223333, 321427, 517453, 517453 },
                    new[] { 14374, 14374, 14374, 14374 },
                    new[] { 1034, 1034, 1034, 1034 } };
                default: return null;
            }
        }

        /// <summary>
        /// 地表最壞窗口面數（v53，measure_ground_surface.py 重演
        /// 量測，單位三角形）：五列依序綠地/水體/土地利用/軌道/
        /// 站牌，每列為 Low/Medium/High/Ultra 面數（僅軌道隨
        /// 環框間距分級）。未量測半徑回 null 不猜。
        /// </summary>
        public static int[][] WorstCaseGroundSurface(int radiusTiles)
        {
            switch (radiusTiles)
            {
                case 1: return new[] {
                    new[] { 2253, 2253, 2253, 2253 },
                    new[] { 3021, 3021, 3021, 3021 },
                    new[] { 1185, 1185, 1185, 1185 },
                    new[] { 26124, 33216, 47508, 47508 },
                    new[] { 3150, 3150, 3150, 3150 } };
                case 2: return new[] {
                    new[] { 4388, 4388, 4388, 4388 },
                    new[] { 3794, 3794, 3794, 3794 },
                    new[] { 2739, 2739, 2739, 2739 },
                    new[] { 27180, 34272, 48636, 48636 },
                    new[] { 7410, 7410, 7410, 7410 } };
                case 3: return new[] {
                    new[] { 5862, 5862, 5862, 5862 },
                    new[] { 5552, 5552, 5552, 5552 },
                    new[] { 5046, 5046, 5046, 5046 },
                    new[] { 34536, 43752, 62292, 62292 },
                    new[] { 13440, 13440, 13440, 13440 } };
                case 4: return new[] {
                    new[] { 7818, 7818, 7818, 7818 },
                    new[] { 6975, 6975, 6975, 6975 },
                    new[] { 7549, 7549, 7549, 7549 },
                    new[] { 41634, 52902, 75582, 75582 },
                    new[] { 19560, 19560, 19560, 19560 } };
                default: return null;
            }
        }

        static AssetEntry Procedural(string id, int triangles,
            int instanceCount)
        {
            return Procedural(id, triangles, instanceCount, null);
        }

        static AssetEntry Procedural(string id, int triangles,
            int instanceCount, int[] lodInstanceCounts,
            string category = "building-template")
        {
            return Procedural(id, triangles, instanceCount,
                lodInstanceCounts, category, null);
        }

        static AssetEntry Procedural(string id, int triangles,
            int instanceCount, int[] lodInstanceCounts,
            string category, int[] lodTriangles)
        {
            // 程序生成無實體檔：以 procedural:// 識別字註冊，
            // 未來換 AI/手作模型時改填真實 LOD 檔路徑即可。
            // lodTriangles 非 null 時逐級填（v50 樹冠段數分級），
            // 否則四級同 triangles（舊行為不變）。
            var files = new string[4];
            var tris = new int[4];
            string[] tiers = { "low", "medium", "high", "ultra" };
            for (int i = 0; i < 4; i++)
            {
                files[i] = "procedural://" + id + "/" + tiers[i];
                tris[i] = lodTriangles != null && i < lodTriangles.Length
                    ? lodTriangles[i] : triangles;
            }
            return new AssetEntry
            {
                Id = id,
                Category = category,
                Source = "procedural",
                License = "internal",
                LodFiles = files,
                LodTriangles = tris,
                InstanceCount = instanceCount,
                LodInstanceCounts = lodInstanceCounts,
            };
        }

        /// <summary>明細類每級規劃實例數 = CapsFor 各級上限 × 分塊數。</summary>
        static int[] DetailCounts(int tiles,
            Func<DetailCaps, int> pick)
        {
            var counts = new int[4];
            for (int i = 0; i < 4; i++)
                counts[i] = pick(CapsFor((QualityTier)i)) * tiles;
            return counts;
        }

        static int StreetCapOf(StreetCaps caps, int index)
        {
            switch (index)
            {
                case 0: return caps.Trees;
                case 1: return caps.Lamps;
                case 2: return caps.Parked;
                default: return caps.Signs;
            }
        }

        /// <summary>
        /// 規劃資產集：11 立面型錄（不佔預算）+ 擠出聚合 +
        /// 五類明細上界。radiusTiles 未量測（WorstCaseBuildings=-1）
        /// 時擠出實例數為 0（不猜棟數），明細上界仍依分塊數計。
        /// </summary>
        public static List<AssetEntry> PlanningAssets(int radiusTiles)
        {
            int tiles = (2 * radiusTiles + 1) * (2 * radiusTiles + 1);
            int buildings = WorstCaseBuildings(radiusTiles);
            var list = new List<AssetEntry>();
            for (int v = 0; v < FacadeNames.Length; v++)
                list.Add(Procedural("building.facade-" + v,
                    ExtrudedTriangles(RepresentativeEdges), 0));
            list.Add(Procedural("building.extruded",
                ExtrudedTriangles(RepresentativeEdges),
                buildings < 0 ? 0 : buildings));
            // 明細五類：InstanceCount = High 全量上界，
            // LodInstanceCounts 表達 v48 每級密度（守門依級計）。
            list.Add(Procedural("building.arcade",
                ArcadeTriangles(RepresentativeArcadeFrontageM),
                MaxArcadesPerTile * tiles,
                DetailCounts(tiles, c => c.Arcades)));
            list.Add(Procedural("building.parapet",
                ParapetTriangles(RepresentativeEdges),
                MaxParapetsPerTile * tiles,
                DetailCounts(tiles, c => c.Parapets)));
            list.Add(Procedural("building.water-tank",
                WaterTankTriangles(), MaxTanksPerTile * tiles,
                DetailCounts(tiles, c => c.Tanks)));
            list.Add(Procedural("building.shed",
                ShedTriangles(), MaxShedsPerTile * tiles,
                DetailCounts(tiles, c => c.Sheds)));
            list.Add(Procedural("building.stairwell",
                StairwellTriangles(), MaxStairwellsPerTile * tiles,
                DetailCounts(tiles, c => c.Stairwells)));
            // v49 街景四類：InstanceCount = High 最壞窗口估計，
            // 每級實例數依 StreetCaps 比例縮放（上限綁定近似，
            // 樹/燈在密集窗口確實打滿上限；招牌為近似）。
            // 未量測半徑不猜：四類實例數 0。
            int[] street = WorstCaseStreetAssets(radiusTiles);
            string[] streetIds = { "street.tree", "street.lamp",
                "street.parked", "street.sign" };
            string[] streetCats = { "prop", "prop", "vehicle", "prop" };
            int[] streetTris = { TreeTriangles(), LampTriangles(),
                ParkedTriangles(), SignTriangles() };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                int measured = street == null ? 0 : street[idx];
                var counts = new int[4];
                for (int t = 0; t < 4; t++)
                {
                    int cap = StreetCapOf(
                        StreetCapsFor((QualityTier)t), idx);
                    int highCap = StreetCapOf(
                        StreetCapsFor(QualityTier.High), idx);
                    // round-half-up 整數運算，避免浮點/銀行家捨入漂移
                    counts[t] = highCap <= 0 ? 0
                        : (measured * cap * 2 + highCap) / (2 * highCap);
                }
                // v50：樹逐級面數（樹冠段數分級），其餘四級相同。
                int[] lodTris = null;
                if (idx == 0)
                {
                    lodTris = new int[4];
                    for (int t = 0; t < 4; t++)
                        lodTris[t] = TreeTrianglesFor((QualityTier)t);
                }
                list.Add(Procedural(streetIds[idx], streetTris[idx],
                    measured, counts, streetCats[idx], lodTris));
            }
            // v51 補房：每級實例數為各級上限下重演量測值，
            // 未量測半徑不猜（0）。
            int[] infill = WorstCaseInfill(radiusTiles);
            list.Add(Procedural("building.infill", InfillTriangles(),
                infill == null ? 0 : infill[2],
                infill ?? new int[4]));
            // v52 道路四類：quad 類每實例 2 面、號誌每座 66 面；
            // 未量測半徑不猜（0）。
            int[][] road = WorstCaseRoadSurface(radiusTiles);
            string[] roadIds = { "road.surface", "road.marking",
                "road.crosswalk", "street.signal" };
            int[] roadTris = { 2, 2, 2, SignalTriangles() };
            for (int i = 0; i < 4; i++)
                list.Add(Procedural(roadIds[i], roadTris[i],
                    road == null ? 0 : road[i][2],
                    road == null ? new int[4] : road[i],
                    i == 3 ? "prop" : "road"));
            // v53 地表五類：每實例 1 面（實例數即面數）；
            // 未量測半徑不猜（0）。全域地面 1 個不隨窗口縮放。
            int[][] ground = WorstCaseGroundSurface(radiusTiles);
            string[] groundIds = { "ground.green", "ground.water",
                "ground.landuse", "rail.track", "street.transit" };
            string[] groundCats = { "ground", "ground", "ground",
                "rail", "prop" };
            for (int i = 0; i < 5; i++)
                list.Add(Procedural(groundIds[i], 1,
                    ground == null ? 0 : ground[i][2],
                    ground == null ? new int[4] : ground[i],
                    groundCats[i]));
            list.Add(Procedural("ground.plane",
                GroundPlaneTriangles(), 1, null, "ground"));
            // 行人全域固定數，不隨窗口縮放。
            list.Add(Procedural("npc.pedestrian",
                PedestrianTriangles(), PedestrianCount, null, "npc"));
            // v54 車流/玩家載具全域固定數（模式互斥，取上界）。
            list.Add(Procedural("npc.car",
                NpcCarTriangles(), NpcCarCount, null, "vehicle"));
            list.Add(Procedural("npc.scooter",
                NpcScooterTriangles(), NpcScooterCount, null, "vehicle"));
            list.Add(Procedural("player.bus",
                PlayerBusTriangles(), 1, null, "vehicle"));
            list.Add(Procedural("player.metro",
                PlayerMetroTriangles(), 1, null, "vehicle"));
            // v56 乘客/站牌/站體：全域/單方向固定數。
            // 公車站與捷運站模式互斥，規劃同時計入為上界。
            // v60 起站牌/站體距離串流：逐級實例數為串流
            // 上界（含 chunk 溢出），InstanceCount 保留
            // 全方向站數（生成總量/記憶體上界語意）。
            list.Add(Procedural("npc.passenger",
                PassengerTriangles(), PassengerMaxWaiting, null, "npc"));
            var busStopCounts = new int[4];
            var metroCounts = new int[4];
            for (int t = 0; t < 4; t++)
            {
                busStopCounts[t] = StreamedBusStopsFor((QualityTier)t);
                metroCounts[t] =
                    StreamedMetroStationsFor((QualityTier)t);
            }
            list.Add(Procedural("stop.bus",
                BusStopTriangles(), BusStopMaxCount,
                busStopCounts, "prop"));
            list.Add(Procedural("station.metro",
                MetroStationTriangles(), MetroStationMaxCount,
                metroCounts, "prop"));
            // v58 地標聚合（單一條目，面數 < 單資產上限）與
            // 特區天棚段（聚合面數比照地表以每實例 1 面計，
            // 避免單資產上限誤判合併分桶總量）。兩者固定
            // 計入不隨窗口縮放（上界慣例，見類別註解）。
            list.Add(Procedural("landmark.aggregate",
                LandmarkTriangles, 1, null, "landmark"));
            // v59：天棚段逐級實例數（每實例 1 面慣例），
            // 守門依級計 Low/Medium 降密後面數。
            var canopyCounts = new int[4];
            for (int t = 0; t < 4; t++)
                canopyCounts[t] = StationCanopyTrianglesFor(
                    (QualityTier)t);
            list.Add(Procedural("district.station-canopy", 1,
                StationCanopyTriangles, canopyCounts,
                "landmark"));
            return list;
        }
    }
}
