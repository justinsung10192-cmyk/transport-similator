#!/usr/bin/env python3
"""量測站體距離串流同時啟用站數上界（v60）。

以現行路線 JSON 站點座標（x/z 公尺）沿站間線段取樣
（每段 21 點，近似玩家沿線位置），計算各品質級串流
半徑內同時啟用站數最壞值，斷言與 BuildingTemplateLibrary
StreamedBusStopsFor / StreamedMetroStationsFor（含家具
chunk 溢出 StationFurnitureChunkStops-1）一致；半徑常數
亦自原始碼解析防漂移。路線/半徑變更後重跑並更新常數。
非 Unity 實測：實際啟用數受玩家真實路徑與遲滯影響。
"""
import json
import math
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LIB = (ROOT / "Assets/Scripts/Content/BuildingTemplateLibrary.cs"
       ).read_text(encoding="utf-8")
TIERS = ["Low", "Medium", "High", "Ultra"]


def parse_radius():
    seg = LIB[LIB.index("public static float StationStreamRadiusFor"):]
    seg = seg[:seg.index("StationFurnitureChunkStops")]
    vals = {}
    for tier in TIERS[:3]:
        m = re.search(r"QualityTier\.%s: return ([\d.]+)f" % tier, seg)
        vals[tier] = float(m.group(1))
    m = re.search(r"default: return ([\d.]+)f", seg)
    vals["Ultra"] = float(m.group(1))
    return vals


def parse_counts(func):
    seg = LIB[LIB.index("public static int " + func):]
    seg = seg[:seg.index("}", seg.index("default"))]
    vals = {}
    for tier in TIERS[:3]:
        m = re.search(r"QualityTier\.%s: return (\d+)" % tier, seg)
        if m:
            vals[tier] = int(m.group(1))
    m = re.search(r"default: return (\d+)", seg)
    for tier in TIERS:
        vals.setdefault(tier, int(m.group(1)))
    return vals


def worst_in_radius(route_file, radius):
    data = json.loads((ROOT / route_file).read_text(encoding="utf-8"))
    worst = 0
    for direction in data["directions"].values():
        pts = [(s["x"], s["z"]) for s in direction["stops"]]
        samples = []
        for a, b in zip(pts, pts[1:]):
            for i in range(21):
                t = i / 20
                samples.append((a[0] + (b[0] - a[0]) * t,
                                a[1] + (b[1] - a[1]) * t))
        for p in samples:
            worst = max(worst, sum(
                1 for q in pts if math.dist(p, q) <= radius))
    return worst


def main():
    m = re.search(r"StationFurnitureChunkStops = (\d+)", LIB)
    spill = int(m.group(1)) - 1
    radii = parse_radius()
    bus = parse_counts("StreamedBusStopsFor")
    metro = parse_counts("StreamedMetroStationsFor")
    ok = True
    for tier in TIERS:
        r = radii[tier]
        bw = worst_in_radius(
            "Assets/StreamingAssets/Data/Routes/bus_83.json", r)
        mw = worst_in_radius(
            "Assets/StreamingAssets/Data/Routes/mrt_red.json", r)
        print(f"{tier} radius={r:.0f}m bus worst={bw} "
              f"planned={bus[tier]} (spill {spill}) "
              f"metro worst={mw} planned={metro[tier]}")
        if bw + spill != bus[tier] or mw + spill != metro[tier]:
            print(f"DRIFT {tier}: 重演+溢出與規劃常數不一致，"
                  "更新 BuildingTemplateLibrary")
            ok = False
    print("PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
