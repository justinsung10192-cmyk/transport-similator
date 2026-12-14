#!/usr/bin/env python3
"""量測 NPC 車流/玩家載具實際生成面數（v54，靜態稽核）。

逐段清點 TrafficManager.BuildCar/BuildScooter 與
VehicleModelBuilder.BuildBus/BuildMetro/BuildMetroCar 的
Box/Cylinder/Sphere 呼叫與迴圈倍率；本工具以呼叫點計數與
迴圈常數斷言防止原始碼漂移後沿用舊值（斷言失敗須重新清點，
更新 BuildingTemplateLibrary 的 *Triangles 常數）。

單位三角形：Cube=12；Unity Cylinder primitive 沿用既有估計
80（未實測）；騎士安全帽為 v57 低多邊形球 144 面。
TextMesh 文字面（每字 1 quad）未計，列未註冊。
規劃上界同時計公車+捷運+車流+隧道殼，實際互斥/條件顯示，
故為高估上界，非同屏實測。
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
BOX, CYL, SPHERE = 12, 80, 144


def segment(path, start, end=None):
    text = (ROOT / path).read_text(encoding="utf-8")
    i = text.index(start)
    j = text.index(end, i) if end else len(text)
    return text[i:j]


def expect(name, actual, wanted):
    if actual != wanted:
        print(f"DRIFT {name}: source={actual} audited={wanted} "
              "重新清點後更新本工具與 BuildingTemplateLibrary")
        sys.exit(1)


def main():
    traffic = segment("Assets/Scripts/NPC/TrafficManager.cs",
                      "GameObject BuildCar")
    expect("CarCount", int(re.search(r"CarCount = (\d+)",
           (ROOT / "Assets/Scripts/NPC/TrafficManager.cs")
           .read_text(encoding="utf-8")).group(1)), 8)
    expect("ScooterCount", int(re.search(r"ScooterCount = (\d+)",
           (ROOT / "Assets/Scripts/NPC/TrafficManager.cs")
           .read_text(encoding="utf-8")).group(1)), 6)
    # 汽車：5 單盒 + Tail×2 + Wheel×4 = 11 盒
    car_boxes = 5 + 2 + 4
    # 機車：8 單盒 + Arm/Leg 各×2 = 12 盒 + 騎士頭球×1
    scooter_boxes = 8 + 2 + 2
    expect("traffic Box sites", traffic.count("Box(root.transform"), 17)
    expect("traffic lowpoly sphere sites",
           traffic.count("LowPolyPrimitives.CreateSphere"), 1)
    expect("traffic Sphere primitive sites",
           traffic.count("PrimitiveType.Sphere"), 0)

    bus = segment("Assets/Scripts/Vehicles/VehicleModelBuilder.cs",
                  "public static BusModel BuildBus",
                  "public static MetroModel BuildMetro")
    expect("bus Box sites", bus.count("Box("), 63)
    expect("bus Cylinder sites", bus.count("PrimitiveType.Cylinder"), 4)
    # 63 呼叫點 + 迴圈增量：RoofAcSlat+8、風扇橫桿+2、窗柱+12、
    # 輪拱+2、方向盤框20段+19、輻條+2、雨刷+1、座椅+5/+4 = 118 盒
    bus_boxes = 63 + 8 + 2 + 12 + 2 + 19 + 2 + 1 + 5 + 4
    # 圓柱：屋頂風扇×2 + 車輪×4 + 輪轂×4 + 方向盤轂×1 = 11
    bus_cyl = 2 + 4 + 4 + 1

    metro = segment("Assets/Scripts/Vehicles/VehicleModelBuilder.cs",
                    "public static MetroModel BuildMetro",
                    "static void BuildMetroCar")
    car = segment("Assets/Scripts/Vehicles/VehicleModelBuilder.cs",
                  "static void BuildMetroCar")
    expect("metro Box sites", metro.count("Box("), 19)
    expect("metro-car Box sites", car.count("Box("), 20)
    # 車廂：20 呼叫點 + RoofAc+1、Slat+9、窗柱+15、車門五件+15、
    # 車頭燈具+2 = 62 盒（頭車）；非頭車少 7 盒 = 55，3 節合計 172
    metro_car_boxes = 62 + 55 * 2
    # 其餘：19 呼叫點 + 長椅+6、隧道燈+49、隧道壁燈+98 = 172 盒
    metro_boxes = metro_car_boxes + 19 + 6 + 49 + 98

    rows = [
        ("npc.car", car_boxes * BOX, 8),
        ("npc.scooter", scooter_boxes * BOX + SPHERE, 6),
        ("player.bus", bus_boxes * BOX + bus_cyl * CYL, 1),
        ("player.metro", metro_boxes * BOX, 1),
    ]
    total = 0
    for name, tris, count in rows:
        print(f"{name}: {tris} tris x {count} = {tris * count}")
        total += tris * count
    print(f"vehicles total (planning upper bound): {total}")


if __name__ == "__main__":
    main()
