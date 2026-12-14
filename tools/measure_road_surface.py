#!/usr/bin/env python3
"""量測道路面/標線/斑馬線/號誌實際生成面數（v52）。

逐行複刻 TileMeshBuilder.BuildRoad 與 BuildCrosswalks 的幾何
呼叫計數（ribbon 每段 1 quad、AddFlatQuad 1 quad、號誌桿
6 段圓柱+4 盒），對現行 MapTiles 全分塊重演，取半徑 r 窗口
最壞總和。單位：surface/marking/crosswalk 以 quad 計（2 面），
signal 以座計（66 面）。與 Unity 差異僅 float32/64 邊界個案
（虛線/伸縮縫/路口判定門檻）。資料擴區或規則變更後須重跑，
更新 BuildingTemplateLibrary.WorstCaseRoadSurface。
"""
import glob
import json
import math
import re
from collections import defaultdict

TILES = "Assets/StreamingAssets/Data/MapTiles/tile_*.json"
PATH_HW = ("footway", "path", "cycleway", "pedestrian", "steps", "track")
MAJOR_HW = ("primary", "trunk", "motorway", "secondary", "tertiary")


def i32(v):
    v &= 0xFFFFFFFF
    return v - 0x100000000 if v >= 0x80000000 else v


def hash_cs(s, salt):
    h = i32(salt * 374761393 + 668265263)
    if s:
        for ch in s:
            h = i32(h * 31 + ord(ch))
    h ^= (h & 0xFFFFFFFF) >> 13
    h = i32(h * 1274126177)
    h ^= (h & 0xFFFFFFFF) >> 16
    return h & 0x7FFFFFFF


def seg_lens(points):
    return [math.hypot(points[i + 1][0] - points[i][0],
                       points[i + 1][1] - points[i][1])
            for i in range(len(points) - 1)]


def count_dashes(points, dash, gap, phase=0.0):
    """複刻 AddDashes 的 quad 數（整數週期區間）。"""
    period = dash + gap
    acc = phase
    count = 0
    for seg_len in seg_lens(points):
        if seg_len < 0.01:
            continue
        k_start = math.floor(acc / period)
        k_end = math.floor((acc + seg_len) / period)
        for k in range(k_start, k_end + 1):
            s = max(k * period - acc, 0.0)
            e = min(k * period - acc + dash, seg_len)
            if e - s >= 0.05:
                count += 1
        acc += seg_len
    return count


def count_seams(points, spacing=3.0):
    """複刻 AddSidewalkSeams 的 quad 數（間距依品質級，v52）。"""
    acc = 0.0
    count = 0
    for seg_len in seg_lens(points):
        if seg_len < 0.01:
            continue
        k_start = math.ceil(acc / spacing)
        k_end = math.floor((acc + seg_len) / spacing)
        if k_end >= k_start:
            count += k_end - k_start + 1
        acc += seg_len
    return count


def count_road(f, seam_spacing=3.0):
    """回傳 (surface_quads, marking_quads)。"""
    points = f.get("points") or []
    if len(points) < 2:
        return 0, 0
    hw = (f.get("tags") or {}).get("highway", "")
    width = max(1.2, min(45.0, f.get("width_m") or 6))
    is_path = hw in PATH_HW
    is_major = hw in MAJOR_HW or hw.endswith("_link")
    if hw in ("proposed", "construction"):
        return 0, 0
    segs = len(points) - 1
    surface = segs  # 路面 ribbon
    marking = 0
    if not is_path and width >= 5:
        surface += 2 * segs  # 人行道 + 路緣 ribbon
        marking += 2 * segs  # 兩側導盲磚 ribbon
        marking += 2 * count_seams(points, seam_spacing)
    if not is_path and width >= 7:
        if is_major:
            marking += 4 * segs  # 雙黃 + 兩側白邊線
            if width >= 13:
                marking += 2 * count_dashes(points, 3, 6)
            marking += count_dashes(points, 12, 18,
                                    hash_cs(f.get("id"), 31000) % 30)
            marking += count_dashes(points, 12, 18,
                                    hash_cs(f.get("id"), 32000) % 30)
        else:
            marking += count_dashes(points, 3, 6)
            marking += 2 * segs  # 兩側白邊線
    return surface, marking


def count_crosswalks(features):
    """複刻 BuildCrosswalks：回傳 (crosswalk_quads, signals)。"""
    nodes = defaultdict(list)
    for f in features:
        if f["category"] != "road":
            continue
        points = f.get("points") or []
        if len(points) < 2:
            continue
        hw = (f.get("tags") or {}).get("highway", "")
        major = hw in ("primary", "secondary", "tertiary", "trunk")
        minor = hw in ("residential", "unclassified", "living_street")
        if not major and not minor:
            continue
        width = max(1.2, min(45.0, f.get("width_m") or 6))
        for i, p in enumerate(points):
            # C# Mathf.RoundToInt 為 banker's rounding，同 Python round
            key = (round(p[0] * 2), round(p[1] * 2))
            for j in (i - 1, i + 1):
                if j < 0 or j >= len(points):
                    continue
                dx = points[j][0] - p[0]
                dy = points[j][1] - p[1]
                length = math.hypot(dx, dy)
                if length < 3:
                    continue
                nodes[key].append((f.get("id"), hw, width,
                                   (dx / length, dy / length), length))
    # C# 以 long key 排序：((long)rx << 32) ^ (uint)ry；
    # 排序序僅影響 120 臂/40 號誌上限截斷時誰先畫，
    # 總數除上限邊界外不受影響；此處以等價 long 值排序。
    def long_key(k):
        return (k[0] << 32) ^ (k[1] & 0xFFFFFFFF)

    quads = 0
    signals = 0
    drawn = 0
    for key in sorted(nodes, key=long_key):
        if drawn >= 120:
            break
        uniq = []
        for arm in nodes[key]:
            if any(arm[3][0] * u[3][0] + arm[3][1] * u[3][1] > 0.94
                   for u in uniq):
                continue
            uniq.append(arm)
        if len(uniq) < 3:
            continue
        ids = {a[0] for a in uniq}
        any_major = any(a[1] not in ("residential", "unclassified",
                                     "living_street") for a in uniq)
        if len(ids) < 2 or not any_major:
            continue
        for arm in uniq:
            if drawn >= 120:
                break
            major = arm[1] in ("primary", "secondary",
                               "tertiary", "trunk")
            if not major or arm[2] < 8:
                continue
            cross_half = 3.0
            for other in uniq:
                if abs(arm[3][0] * other[3][0]
                       + arm[3][1] * other[3][1]) < 0.7:
                    cross_half = max(cross_half, other[2] * 0.5)
            offset = cross_half + 2.2
            if offset + 2.6 > arm[4]:
                continue
            usable = arm[2] - 1.6
            bars = max(1, math.floor((usable + 0.45) / 0.9))
            quads += bars + 3  # 斑馬條 + 停止線 + 待轉格兩邊
            if signals < 40:
                signals += 1
            drawn += 1
    return quads, signals


def count_tile(data, seam_spacing=3.0):
    surface = marking = 0
    for f in data["features"]:
        if f["category"] == "road":
            s, m = count_road(f, seam_spacing)
            surface += s
            marking += m
    crosswalk, signals = count_crosswalks(data["features"])
    return surface, marking, crosswalk, signals


def main():
    # v52 伸縮縫間距分級：Low 12m / Medium 6m / High·Ultra 3m
    spacings = (12.0, 6.0, 3.0)
    raw = {}
    for fn in glob.glob(TILES):
        m = re.search(r"tile_(-?\d+)_(-?\d+)", fn)
        if not m:
            continue
        with open(fn) as fh:
            raw[(int(m.group(1)), int(m.group(2)))] = json.load(fh)
    for spacing in spacings:
        tiles = {k: count_tile(v, spacing) for k, v in raw.items()}
        print("seam_spacing", spacing)
        report(tiles)
    return


def report(tiles):
    names = ("surface_quads", "marking_quads",
             "crosswalk_quads", "signals")
    print("tiles", len(tiles))
    for i, name in enumerate(names):
        vals = sorted(v[i] for v in tiles.values())
        print(name, "total", sum(vals), "median",
              vals[len(vals) // 2], "max", vals[-1])
        for r in (1, 2, 3, 4):
            worst = 0
            for (x, z) in tiles:
                total = sum(tiles.get((x + dx, z + dz),
                                      (0, 0, 0, 0))[i]
                            for dx in range(-r, r + 1)
                            for dz in range(-r, r + 1))
                worst = max(worst, total)
            print(" r%d worst-window" % r, name, worst)


if __name__ == "__main__":
    main()
