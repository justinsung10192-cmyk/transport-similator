#!/usr/bin/env python3
"""量測地面/綠地/水體/土地利用/軌道/站牌實際生成面數（v53）。

逐行複刻 TileMeshBuilder.Build 分派與 BuildLanduse/BuildRailway/
BuildTransitNode 的幾何呼叫計數，對現行 MapTiles 全分塊重演，
取半徑 r 窗口最壞總和。單位一律三角形：
- AddFlatPolygon：CleanPolygon 後 n 點耳切 = n-2 面（三角化失敗
  時實際更少，故為上界；CleanPolygon >220 點等距抽稀已複刻）。
- AddRibbon：每段 1 quad = 2 面。
- AddBox = 12 面；6 段圓柱 = 側 12 + 頂蓋 6 = 18 面。
- PolygonRings 的 relation 環拼接（StitchRings，v38）已複刻：
  拼不閉合的環不填，與遊戲一致。
- 地標攔截（苓雅公有市場 landuse、光榮碼頭 transit_node）排除
  於本量測，改列入「地標/車站特區未註冊」；攔截判定複刻
  LandmarkBuilder.TryBuildLanduse/TryBuildTransit 條件。
- 全域地面 Plane（MapStreamingManager.CreateGround，Unity Plane
  10x10 格 = 200 面）為全域固定 1 個，不隨窗口縮放，另行註冊。
資料擴區或規則變更後須重跑，更新
BuildingTemplateLibrary.WorstCaseGroundSurface。
"""
import glob
import json
import math
import re

TILES = "Assets/StreamingAssets/Data/MapTiles/tile_*.json"
NAMES = ("green_tris", "water_tris", "landuse_tris",
         "rail_tris", "transit_tris")


def ends_meet(a, b):
    return abs(a[0] - b[0]) < 1 and abs(a[1] - b[1]) < 1


def stitch_rings(segments):
    pool = [list(s) for s in segments if s and len(s) >= 2]
    result = []
    while pool:
        cur = list(pool.pop(0))
        changed = True
        while changed and not ends_meet(cur[0], cur[-1]):
            changed = False
            for i, seg in enumerate(pool):
                if ends_meet(cur[-1], seg[0]):
                    cur += seg[1:]
                elif ends_meet(cur[-1], seg[-1]):
                    cur += seg[-2::-1]
                elif ends_meet(cur[0], seg[-1]):
                    cur = seg[:-1] + cur
                elif ends_meet(cur[0], seg[0]):
                    cur = seg[:0:-1] + cur
                else:
                    continue
                pool.pop(i)
                changed = True
                break
        if len(cur) >= 4 and ends_meet(cur[0], cur[-1]):
            result.append(cur)
    return result


def polygon_rings(f):
    rings = f.get("rings")
    if rings:
        return stitch_rings(rings)
    points = f.get("points")
    return [points] if points and len(points) >= 3 else []


def clean_polygon(polygon):
    if not polygon:
        return []
    stride = math.ceil(len(polygon) / 220) if len(polygon) > 220 else 1
    result = []
    for i in range(0, len(polygon), stride):
        p = polygon[i]
        if not result or ((p[0] - result[-1][0]) ** 2
                          + (p[1] - result[-1][1]) ** 2) > 1e-6:
            result.append(p)
    if len(result) > 1 and ((result[0][0] - result[-1][0]) ** 2
                            + (result[0][1] - result[-1][1]) ** 2) <= 1e-6:
        result.pop()
    return result


def flat_tris(ring):
    n = len(clean_polygon(ring))
    return n - 2 if n >= 3 else 0


def ribbon_tris(points):
    return 2 * (len(points) - 1) if points and len(points) >= 2 else 0


def near(p, x, z, radius):
    return (p[0] - x) ** 2 + (p[1] - z) ** 2 <= radius * radius


def is_market_landmark(f):
    if (f.get("tags") or {}).get("name") != "苓雅公有市場":
        return False
    rings = polygon_rings(f)
    if not rings:
        return False
    ring = clean_polygon(rings[0])
    if len(ring) < 3:
        return False
    c = (sum(p[0] for p in ring) / len(ring),
         sum(p[1] for p in ring) / len(ring))
    return near(c, -416, -2592, 120)


def is_lrt_landmark(f):
    tags = f.get("tags") or {}
    if not f.get("point"):
        return False
    if tags.get("name") != "光榮碼頭" or tags.get("railway") != "station":
        return False
    return near(f["point"], -917, -2579, 60)


def rail_tris(f, frame_spacing=36.0):
    points = f.get("points") or []
    if len(points) < 2:
        return 0
    tags = f.get("tags") or {}
    tunnel = tags.get("tunnel") == "yes"
    layer = tags.get("layer") or ""
    viaduct = not tunnel and (tags.get("bridge") is not None
                              or layer.startswith("1"))
    tris = 3 * ribbon_tris(points)  # 道碴/隧道底 + 雙鋼軌
    if not tunnel and not viaduct:
        return tris
    acc = 0.0
    next_at = 0.0
    frames = 0
    for i in range(len(points) - 1):
        length = math.hypot(points[i + 1][0] - points[i][0],
                            points[i + 1][1] - points[i][1])
        if length < 0.01:
            continue
        while next_at <= acc + length:
            frames += 1
            next_at += frame_spacing
        acc += length
    # 隧道環框 3 盒 = 36 面；高架橋墩 2 盒 = 24 面
    return tris + frames * (36 if tunnel else 24)


def count_tile(data, frame_spacing=36.0):
    green = water = landuse = rail = transit = 0
    for f in data["features"]:
        cat = f["category"]
        if cat == "green":
            green += sum(flat_tris(r) for r in polygon_rings(f))
        elif cat == "water":
            for ring in polygon_rings(f):
                water += ribbon_tris(ring) + flat_tris(ring)
        elif cat in ("waterway", "coastline"):
            water += ribbon_tris(f.get("points"))
        elif cat == "landuse":
            if not is_market_landmark(f):
                landuse += sum(flat_tris(r) for r in polygon_rings(f))
        elif cat == "railway":
            rail += rail_tris(f, frame_spacing)
        elif cat == "transit_node":
            if f.get("point") and not is_lrt_landmark(f):
                transit += 30  # 6 段桿 18 + 站牌盒 12
    return green, water, landuse, rail, transit


def main():
    # v53 環框/橋墩間距分級：Low 72m / Medium 54m / High·Ultra 36m
    raw = {}
    for fn in glob.glob(TILES):
        m = re.search(r"tile_(-?\d+)_(-?\d+)", fn)
        if not m:
            continue
        with open(fn) as fh:
            raw[(int(m.group(1)), int(m.group(2)))] = json.load(fh)
    for spacing in (72.0, 54.0, 36.0):
        print("frame_spacing", spacing)
        report({k: count_tile(v, spacing) for k, v in raw.items()})


def report(tiles):
    print("tiles", len(tiles))
    for i, name in enumerate(NAMES):
        vals = sorted(v[i] for v in tiles.values())
        print(name, "total", sum(vals), "median",
              vals[len(vals) // 2], "max", vals[-1])
        for r in (1, 2, 3, 4):
            worst = 0
            for (x, z) in tiles:
                total = sum(tiles.get((x + dx, z + dz),
                                      (0, 0, 0, 0, 0))[i]
                            for dx in range(-r, r + 1)
                            for dz in range(-r, r + 1))
                worst = max(worst, total)
            print(" r%d worst-window" % r, name, worst)


if __name__ == "__main__":
    main()
