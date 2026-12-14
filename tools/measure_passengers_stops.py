#!/usr/bin/env python3
"""量測乘客/公車站牌/捷運站體生成面數（v56，靜態稽核）。

清點 NpcAgent.BuildModel、NpcManager 候車窗口、
StopSignBuilder 站牌/候車亭/月台座椅/站體的 primitive 與
合併 mesh 盒呼叫點及迴圈倍率，並以現行路線 JSON 站數為
實例數上界。呼叫點/常數斷言防止原始碼漂移後沿用舊值；
斷言失敗須重新清點，更新 BuildingTemplateLibrary 常數。

單位三角形：Cube/合併盒=12；Unity Cylinder primitive 沿用
既有估計 80（未實測）；頭/頭髮為 v57 低多邊形球 144 面
（LowPolyPrimitives，measure_lowpoly_sphere.py 驗證）；
合併 7 段圓柱=側14+頂蓋7。
TextMesh 文字面未計。公車站與捷運站模式互斥，規劃同時
計入為高估上界，非同屏實測（遠處站體靠視錐剔除，未實測）。
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
BOX, CYL, SPHERE = 12, 80, 144


def read(path):
    return (ROOT / path).read_text(encoding="utf-8")


def segment(path, start, end=None):
    text = read(path)
    i = text.index(start)
    j = text.index(end, i) if end else len(text)
    return text[i:j]


def expect(name, actual, wanted):
    if actual != wanted:
        print(f"DRIFT {name}: source={actual} audited={wanted} "
              "重新清點後更新本工具與 BuildingTemplateLibrary")
        sys.exit(1)


def max_stops(path):
    data = json.loads(read(path))
    return max(len(d["stops"]) for d in data["directions"].values())


def main():
    # 乘客：呼叫點 Cube2（背包+鞋，鞋迴圈x2）/Cylinder5
    # （身體/帽/腿/左臂/右臂，腿迴圈x2）/Sphere3（頭/長者髮/
    # 一般髮）。個性互斥取最重學生：3盒+5圓柱+2球。
    agent = segment("Assets/Scripts/NPC/NpcAgent.cs", "void BuildModel")
    expect("passenger Cube sites", agent.count("PrimitiveType.Cube"), 2)
    expect("passenger Cylinder sites",
           agent.count("PrimitiveType.Cylinder"), 5)
    expect("passenger lowpoly sphere sites",
           agent.count("LowPolyPrimitives.CreateSphere"), 3)
    expect("passenger Sphere primitive sites",
           agent.count("PrimitiveType.Sphere"), 0)
    passenger = 3 * BOX + 5 * CYL + 2 * SPHERE

    # 候車窗口：EnsureWaiting 維持 3 站；每站人數
    # 公車 1+hash%4（最多4）、捷運 4+hash%7（最多10）。
    manager = read("Assets/Scripts/NPC/NpcManager.cs")
    expect("waiting window stops",
           int(re.search(r"fromStopIndex \+ (\d+)\)", manager).group(1)), 3)
    expect("waiting base metro/bus",
           re.search(r"baseCount = mode == TransportMode\.Metro"
                     r" \? (\d+) : (\d+)", manager).groups(), ("4", "1"))
    expect("waiting range metro/bus",
           re.search(r"range = mode == TransportMode\.Metro"
                     r" \? (\d+) : (\d+)", manager).groups(), ("7", "4"))
    expect("prune hook present",
           "PruneWaitingBehind(targetStopIndex);" in manager, True)
    passenger_max = 3 * (4 + 7 - 1)

    # 公車站：站牌桿圓柱+3盒；完整候車亭 MergedBox 呼叫點14
    # +迴圈增量（dz迴圈4盒x2、縱樑2、框條2 => 共20盒）
    # +垃圾桶7段圓柱21面。
    shelter = segment("Assets/Scripts/Routes/StopSignBuilder.cs",
                      "static void BuildBusShelter",
                      "static void AddBin")
    full = shelter[:shelter.index("            else")]
    expect("shelter full MergedBox sites",
           full.count("MergedBox(merged"), 14)
    expect("shelter AddBin sites", shelter.count("AddBin(merged"), 2)
    bus_stop = CYL + 3 * BOX + 20 * BOX + 21

    # 捷運站：站牌同上；座椅 MergedBox 3呼叫點x2側x2張=12盒；
    # 站體 AddBox 12呼叫點，迴圈展開地下站共51盒
    # （兩側各23 + 懸掛牌/吊桿x2/出入口x2=5），柱圓柱
    # 1呼叫點x7x2側=14，合計圓柱15、盒66。
    benches = segment("Assets/Scripts/Routes/StopSignBuilder.cs",
                      "static void BuildMetroBenches",
                      "static void BuildMetroStation")
    expect("bench MergedBox sites", benches.count("MergedBox(merged"), 3)
    station = segment("Assets/Scripts/Routes/StopSignBuilder.cs",
                      "static void BuildMetroStation",
                      "static Material boardMatWhite")
    expect("station AddBox sites", station.count("AddBox(sign"), 12)
    expect("station Cylinder sites",
           station.count("PrimitiveType.Cylinder"), 1)
    metro_station = 15 * CYL + 66 * BOX

    bus_stops = max_stops("Assets/StreamingAssets/Data/Routes/bus_83.json")
    metro_stops = max_stops(
        "Assets/StreamingAssets/Data/Routes/mrt_red.json")
    expect("bus max stops", bus_stops, 46)
    expect("metro max stops", metro_stops, 25)

    rows = [
        ("npc.passenger", passenger, passenger_max),
        ("stop.bus", bus_stop, bus_stops),
        ("station.metro", metro_station, metro_stops),
    ]
    total = 0
    for name, tris, count in rows:
        print(f"{name}: {tris} tris x {count} = {tris * count}")
        total += tris * count
    print(f"passengers/stops total (planning upper bound): {total}")


if __name__ == "__main__":
    main()
