#!/usr/bin/env python3
"""v58 地標/車站特區面數鏡像量測（v59 天棚分級）。

兩部分（誠實標註性質）：
1. LandmarkBuilder 地標（八五大樓/大遠百/雄女/苓雅市場/光榮碼頭）：
   依現行 MapTiles 分塊資料重演名稱+座標匹配與幾何呼叫計數，
   為公式鏡像（非 Unity 實測）；雄中紅樓與高雄車站屬特區，
   不在此列；舊高雄車站為 Meshy GLB，未註冊。
2. StationDistrictBuilder 天棚/綠之丘段（BuildCanopyAndGreenHill）：
   固定座標確定性幾何，逐迴圈鏡像重演（格網/fascia/欄杆/步道/
   植栽/天窗/花柱/拱肋/燈籠）。特區其餘段（大廳/廣場/公車站/
   招牌/家具）與雄中紅樓尚未鏡像，待 v58 delta log 實測值
   （StationDistrictBuilder.LogTriangleBudget 已改 delta 量測，
   首次建置執行後以 log 數字補註冊全量）。

原語面數公式（Core.MeshBuilder）：Box/OrientedBox 12、Quad 2、
Cylinder/FrustumCylinder 3*seg、Canopy 10*seg、PyramidFrustum 10、
Disc seg、Ring 2*seg、SweepTube 2*seg*points、Lathe 2*seg*(profile-1)、
RoundedBox(cs) 32*(cs+1)、HeightFieldGrid 每 inside 格 2、
ExtrudedPolygon(e 邊) 3e-2、FlatPolygon(e) e-2。
float32/64 邊界個案可能差個位數（同 measure_infill 註記）。
"""
import glob
import json
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TILES = os.path.join(ROOT, "Assets/StreamingAssets/Data/MapTiles")


def clean_polygon(pts):
    result = []
    stride = math.ceil(len(pts) / 220) if len(pts) > 220 else 1
    for i in range(0, len(pts), stride):
        p = pts[i]
        if not result or (p[0] - result[-1][0]) ** 2 + \
                (p[1] - result[-1][1]) ** 2 > 1e-6:
            result.append(p)
    if len(result) > 1 and (result[0][0] - result[-1][0]) ** 2 + \
            (result[0][1] - result[-1][1]) ** 2 <= 1e-6:
        result.pop()
    return result


def centroid(ring):
    # MeshBuilder.Centroid 近似：頂點平均（僅供 Near 匹配判定，
    # 匹配半徑 60-220m，平均與面積重心差異不影響命中與否）
    return (sum(p[0] for p in ring) / len(ring),
            sum(p[1] for p in ring) / len(ring))


def near(c, x, z, r):
    return (c[0] - x) ** 2 + (c[1] - z) ** 2 <= r * r


def extruded(e):
    return 3 * e - 2


def scale_ring(ring, c, f):
    return [(c[0] + (p[0] - c[0]) * f, c[1] + (p[1] - c[1]) * f)
            for p in ring]


def point_in_polygon(poly, p):
    inside = False
    j = len(poly) - 1
    for i in range(len(poly)):
        a, b = poly[i], poly[j]
        if (a[1] > p[1]) != (b[1] > p[1]) and \
                p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]:
            inside = not inside
        j = i
    return inside


def measure_landmarks():
    found = {}
    for fn in sorted(glob.glob(os.path.join(TILES, "tile_*.json"))):
        with open(fn, encoding="utf-8") as fh:
            data = json.load(fh)
        for f in data["features"]:
            tags = f.get("tags") or {}
            name = tags.get("name") or ""
            cat = f["category"]
            pts = f.get("points") or []
            if cat == "building" and len(pts) >= 3:
                ring = clean_polygon([tuple(p) for p in pts])
                if len(ring) < 3:
                    continue
                c = centroid(ring)
                e = len(ring)
                if "八五大樓" in name and near(c, -196, -3152, 140):
                    # 裙樓擠出 + 8 翼階梯矩形擠出 + 中央塔矩形擠出
                    # + 2 玻璃帶盒 + 2 金字塔冠
                    found["tower85"] = extruded(e) + 9 * extruded(4) \
                        + 2 * 12 + 2 * 10
                elif "大遠百" in name and near(c, 226, -2995, 120):
                    found["far_eastern"] = 3 * extruded(e) + 12
                elif name in ("東樓", "西樓", "綜合大樓", "教學大樓") \
                        and -1040 < c[0] < -790 and -2130 < c[1] < -2020:
                    found["girls_" + name] = 2 * extruded(e)
            elif cat == "landuse" and name == "苓雅公有市場" \
                    and len(pts) >= 3:
                ring = clean_polygon([tuple(p) for p in pts])
                c = centroid(ring)
                if not near(c, -416, -2592, 120):
                    continue
                e = len(ring)
                inner = scale_ring(ring, c, 0.94)
                cols = 0
                for i in range(e):
                    a, b = inner[i], inner[(i + 1) % e]
                    length = math.hypot(b[0] - a[0], b[1] - a[1])
                    cols += max(1, math.floor(length / 14.0))
                ridge = scale_ring(ring, c, 0.80)
                pv = 0
                gx = -42.0
                while gx <= 42.0:
                    gz = -36.0
                    while gz <= 36.0:
                        if point_in_polygon(ridge, (c[0] + gx, c[1] + gz)):
                            pv += 1
                        gz += 6.0
                    gx += 7.0
                # 地坪 + 低牆擠出 + 柱列(6段圓柱18) + 屋頂/脊擠出
                # + 光電板格(框+板各 1 quad)
                found["market"] = (e - 2) + 3 * extruded(e) \
                    + cols * 18 + pv * 4
            elif cat == "transit_node" and name == "光榮碼頭" \
                    and tags.get("railway") == "station" and f.get("point"):
                c = tuple(f["point"])
                if not near(c, -917, -2579, 60):
                    continue
                # 雙側：月台盒+警戒盒 + 2 候車亭(頂盒+玻璃盒
                # +5 柱6段圓柱+長椅盒)；站名柱8段圓柱+牌盒
                shelter = 12 + 12 + 5 * 18 + 12
                found["lrt_glory_pier"] = 2 * (12 + 12 + 2 * shelter) \
                    + 24 + 12
    return found


# ---- 特區天棚/綠之丘鏡像（StationDistrictBuilder 固定座標） ----

def lobe_q(x, z, cx, cz, rx, rz):
    return (abs(x - cx) / rx) ** 2.6 + (abs(z - cz) / rz) ** 2.6


def canopy_q(x, z):
    return min(lobe_q(x, z, 42, -42, 338, 108),
               lobe_q(x, z, 42, -48, 92, 168),
               lobe_q(x, z, -28, -178, 95, 58),
               lobe_q(x, z, 112, -178, 95, 58))


def canopy_inside(x, z):
    if lobe_q(x, z, 42, -204, 42, 54) < 1.0:
        return False
    ang = math.atan2(z + 50, x - 42)
    wave = 1.0 + 0.030 * math.sin(ang * 9 + 1.3) \
        + 0.018 * math.sin(ang * 17)
    return canopy_q(x, z) < wave


def canopy_height(x, z):
    t = max(0.0, min(1.0, 1.0 - canopy_q(x, z)))
    arch = t ** 0.85
    wing = 1.0 - 0.35 * min(1.0, abs(x - 42) / 338.0) ** 2
    return 12.9 + 10.1 * arch * wing


def green_inside(x, z):
    if not canopy_inside(x, z):
        return False
    if canopy_q(x, z) > 0.90:
        return False
    if abs(z + 42) < 4.6 or abs(z + 34.5) < 2.2:
        return False
    if abs(x - 42) < 3.8 and z > -150:
        return False
    return True


def green_height(x, z):
    return canopy_height(x, z) + 0.42 \
        + 0.35 * math.sin(x * 0.021 + z * 0.013) \
        + 0.25 * math.sin(x * 0.007 - z * 0.017)


def railing(length, post_spacing=0.55):
    n = max(2, math.floor(length / post_spacing))
    return 24 + 20 + (n + 1) * 15  # 兩橫桿掃掠 + 直欄杆5段圓柱


def tree(variant):
    clusters = 5 + variant % 3
    return 36 + clusters * (30 + 80)  # 主幹掃掠 + 枝掃掠/樹冠8段


SHRUB = 3 * 70          # 3 團 7 段樹冠
BENCH = 13 * 12         # 4 座條+3 背條+6 側架盒
LAMP = 18 + 24 + 72 + 24  # 桿+基座錐台+燈罩lathe+頂錐台
PLANTER = 128 + 12 + 2 * SHRUB + 70


def hill_path(fx, fz, tx, tz):
    length = math.hypot(tx - fx, tz - fz)
    steps = max(2, math.floor(length / 7.0))
    quads = 0
    curb_pts = 0
    has_prev = False
    for i in range(steps + 1):
        t = i / steps
        x, z = fx + (tx - fx) * t, fz + (tz - fz) * t
        if not canopy_inside(x, z):
            has_prev = False
            continue
        if has_prev:
            quads += 1
        has_prev = True
        curb_pts += 1
    tubes = 2 * (2 * 5 * curb_pts) if curb_pts > 1 else 0
    return quads * 2 + tubes


def frange(start, stop, step):
    v = start
    while v <= stop:
        yield v
        v += step


def measure_canopy(post_spacing=0.55, plant_scale=1.0):
    parts = {}
    step, ox, oz, nx, nz = 7.0, -308.0, -245.0, 100, 54
    canopy_cells = green_cells = 0
    fascia = rail = 0
    for iz in range(nz):
        for ix in range(nx):
            cx = ox + (ix + 0.5) * step
            cz = oz + (iz + 0.5) * step
            if canopy_inside(cx, cz):
                canopy_cells += 1
                for dx, dz in ((0, -step), (0, step),
                               (-step, 0), (step, 0)):
                    if not canopy_inside(cx + dx, cz + dz):
                        fascia += 1
            if green_inside(cx, cz):
                green_cells += 1
                if canopy_q(cx, cz) < 0.80:
                    continue
                x0, x1 = ox + ix * step, ox + (ix + 1) * step
                z0, z1 = oz + iz * step, oz + (iz + 1) * step
                for (ax, az, bx, bz, gx, gz) in (
                        (x0, z0, x1, z0, cx, cz - step),
                        (x0, z1, x1, z1, cx, cz + step),
                        (x0, z0, x0, z1, cx - step, cz),
                        (x1, z0, x1, z1, cx + step, cz)):
                    if not green_inside(gx, gz) and canopy_inside(gx, gz):
                        length = math.hypot(
                            bx - ax, bz - az,
                            green_height(bx, bz) - green_height(ax, az))
                        rail += railing(length, post_spacing)
    parts["canopy_top_under"] = canopy_cells * 2 * 2
    parts["green_hill"] = green_cells * 2
    parts["fascia"] = fascia * (2 + 20)  # quad + 壓條掃掠
    parts["green_railing"] = rail
    parts["hill_paths"] = hill_path(-272, -42, 356, -42) \
        + hill_path(-272, -34.5, 356, -34.5) \
        + hill_path(42, -148, 42, 108)

    mound = mounds = 0
    for gx in frange(-260.0, 350.0, 21.0 * plant_scale):
        for gz in frange(-210.0, 110.0, 20.0 * plant_scale):
            p = (gx + ((mound * 37) % 15) - 7.0,
                 gz + ((mound * 53) % 13) - 6.0)
            mound += 1
            if green_inside(p[0], p[1]):
                mounds += 1
    parts["mounds"] = mounds * 80  # 8 段樹冠

    idx = planting = 0
    for gx in frange(-255.0, 345.0, 26.0 * plant_scale):
        for gz in frange(-205.0, 105.0, 25.0 * plant_scale):
            p = (gx + ((idx * 29) % 11) - 5.0,
                 gz + ((idx * 41) % 9) - 4.0)
            idx += 1
            if not green_inside(p[0], p[1]):
                continue
            planting += tree(idx) if idx % 3 == 0 else SHRUB
            if idx % 7 == 0:
                planting += BENCH
            if idx % 9 == 0:
                planting += LAMP
    parts["planting"] = planting

    deck = 28 + 56  # disc28 + ring28
    for i in range(20):
        a0 = i * math.pi * 2 / 20
        if abs(math.sin(a0)) < 0.32 and math.cos(a0) < 0:
            continue
        a1 = (i + 1) * math.pi * 2 / 20
        length = 2 * 14.6 * math.sin((a1 - a0) / 2)
        deck += railing(length, post_spacing)
    parts["deck"] = deck + 2 * BENCH + PLANTER

    sky = skylights = 0
    for gx in frange(-250.0, 350.0, 46.0):
        for gz in frange(-205.0, 105.0, 44.0):
            p = (gx + ((sky * 31) % 15) - 7.0,
                 gz + ((sky * 47) % 13) - 6.0)
            sky += 1
            if canopy_inside(p[0], p[1]) and canopy_q(p[0], p[1]) >= 0.88:
                skylights += 1
    parts["skylights"] = skylights * (40 + 20 + 24)  # ring/disc/十字框

    cols = columns = 0
    for gx in frange(-262.0, 348.0, 38.0):
        for gz in frange(-208.0, 108.0, 35.0):
            p = (gx + ((cols * 23) % 9) - 4.0,
                 gz + ((cols * 37) % 9) - 4.0)
            if not canopy_inside(p[0], p[1]) or canopy_q(p[0], p[1]) > 0.94:
                continue
            if abs(p[0] - 145) < 13 or abs(p[0] + 40) < 13:
                continue
            if math.hypot(p[0] - 42, p[1] + 95) < 45:
                continue
            if abs(p[1] + 138) < 21 and -75 < p[0] < 160:
                continue
            if abs(p[1] - 48) < 21 and -65 < p[0] < 150:
                continue
            if min(15.0, canopy_height(p[0], p[1]) - 1.6) < 7:
                continue
            columns += 1
            cols += 1
    parts["flower_columns"] = columns * (154 + 33)  # lathe8/11段+基座

    ribs = 0
    for gx in frange(-250.0, 340.0, 49.0):
        pts = 0
        for gz in frange(-225.0, 125.0, 14.0):
            if not canopy_inside(gx, gz):
                if pts > 1:
                    ribs += 2 * 6 * pts
                pts = 0
                continue
            pts += 1
        if pts > 1:
            ribs += 2 * 6 * pts
    for gz in frange(-196.0, 98.0, 42.0):
        pts = 0
        for gx in frange(-295.0, 380.0, 16.0):
            if not canopy_inside(gx, gz):
                if pts > 1:
                    ribs += 2 * 6 * pts
                pts = 0
                continue
            pts += 1
        if pts > 1:
            ribs += 2 * 6 * pts
    parts["arch_ribs"] = ribs

    lanterns = 0
    for gx in frange(-225.0, 330.0, 42.0):
        for gz in frange(-190.0, 90.0, 40.0):
            if not canopy_inside(gx, gz):
                continue
            if math.hypot(gx - 42, gz + 95) < 42:
                continue
            lanterns += 1
    parts["lanterns"] = lanterns * (15 + 80 + 24)
    parts["_counts"] = {"canopy_cells": canopy_cells,
                        "green_cells": green_cells,
                        "fascia_edges": fascia, "mounds": mounds,
                        "skylights": skylights, "columns": columns,
                        "lanterns": lanterns}
    return parts


def main():
    landmarks = measure_landmarks()
    expected = {"tower85", "far_eastern", "market", "lrt_glory_pier"}
    missing = expected - set(landmarks)
    if missing:
        print("FAIL landmark match missing:", sorted(missing))
        return 1
    canopy = measure_canopy()
    counts = canopy.pop("_counts")
    # v59 分級：Low 欄杆柱距 1.65m/植栽步距 x1.6、
    # Medium 1.10m/x1.3、High/Ultra 維持 0.55m/x1.0
    # （與 BuildingTemplateLibrary RailingPostSpacingFor /
    # GreenHillPlantStepScaleFor 單一來源對齊）
    tier_totals = {}
    for tier, spacing, scale in (("Low", 1.65, 1.6),
                                 ("Medium", 1.10, 1.3),
                                 ("High", 0.55, 1.0)):
        parts = measure_canopy(spacing, scale)
        parts.pop("_counts")
        tier_totals[tier] = sum(parts.values())
        print(f"canopy tier {tier}: {tier_totals[tier]}"
              f" (railing={parts['green_railing']}"
              f" planting={parts['planting']}"
              f" mounds={parts['mounds']} deck={parts['deck']})")
    lm_total = sum(landmarks.values())
    canopy_total = sum(canopy.values())
    for k in sorted(landmarks):
        print(f"landmark {k}: {landmarks[k]}")
    print(f"landmark total: {lm_total}")
    for k in sorted(canopy):
        print(f"canopy {k}: {canopy[k]}")
    print(f"canopy counts: {counts}")
    print(f"canopy total: {canopy_total}")
    # 與 BuildingTemplateLibrary 註冊常數防漂移
    lib = open(os.path.join(
        ROOT, "Assets/Scripts/Content/BuildingTemplateLibrary.cs"),
        encoding="utf-8").read()
    for const, value in (("LandmarkTriangles", lm_total),
                         ("StationCanopyTriangles", canopy_total),
                         ("StationCanopyTrianglesLow",
                          tier_totals["Low"]),
                         ("StationCanopyTrianglesMedium",
                          tier_totals["Medium"])):
        needle = f"public const int {const} = {value};"
        if needle not in lib:
            print(f"FAIL drift: {needle} not in BuildingTemplateLibrary")
            return 1
    print("PASS measure_landmarks_district")
    return 0


if __name__ == "__main__":
    sys.exit(main())
