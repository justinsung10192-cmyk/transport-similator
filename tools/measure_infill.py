#!/usr/bin/env python3
"""量測 infill 補房實際生成數（v51）。

逐行複刻 MapStreaming/InfillBuilder.Build 的確定性規則（雜湊含 C#
int32 溢位、保留率、淨空/排除/特區檢查、每 tile 上限 150），
對現行 MapTiles 全分塊實際跑一遍，取半徑 r 窗口最壞總和。
與 measure_street_assets 的期望值估計不同：本量測是同演算法
重演，差異僅 float32 vs float64 邊界個案。資料擴區或規則
變更後須重跑，更新 BuildingTemplateLibrary.WorstCaseInfill。
"""
import glob
import json
import math
import re
from collections import defaultdict

TILES = "Assets/StreamingAssets/Data/MapTiles/tile_*.json"
MAX_PER_TILE = 150
CELL = 60.0
SIZE = 500.0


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


def clean(ring):
    stride = math.ceil(len(ring) / 220) if len(ring) > 220 else 1
    out = []
    for i in range(0, len(ring), stride):
        p = ring[i]
        if not out or (p[0] - out[-1][0]) ** 2 + (p[1] - out[-1][1]) ** 2 > 1e-6:
            out.append(p)
    if len(out) > 1 and (out[0][0] - out[-1][0]) ** 2 + \
            (out[0][1] - out[-1][1]) ** 2 <= 1e-6:
        out.pop()
    return out


def ends_meet(a, b):
    return abs(a[0] - b[0]) < 1 and abs(a[1] - b[1]) < 1


def stitch(segments):
    pool = [list(s) for s in segments if s and len(s) >= 2]
    result = []
    while pool:
        cur = pool.pop(0)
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
        return stitch(rings)
    pts = f.get("points")
    return [pts] if pts and len(pts) >= 3 else []


def ring_bounds(ring, pad):
    xs = [p[0] for p in ring]
    ys = [p[1] for p in ring]
    return (min(xs) - pad, min(ys) - pad, max(xs) + pad, max(ys) + pad)


def intersects(a, b):
    return a[0] <= b[2] and a[2] >= b[0] and a[1] <= b[3] and a[3] >= b[1]


def point_in_poly(poly, p):
    inside = False
    j = len(poly) - 1
    for i in range(len(poly)):
        a, b = poly[i], poly[j]
        if (a[1] > p[1]) != (b[1] > p[1]) and \
                p[0] < (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]) + a[0]:
            inside = not inside
        j = i
    return inside


def dist_seg(p, a, b):
    abx, aby = b[0] - a[0], b[1] - a[1]
    ls = abx * abx + aby * aby
    t = max(0.0, min(1.0, ((p[0] - a[0]) * abx + (p[1] - a[1]) * aby) / ls)) \
        if ls > 1e-9 else 0.0
    return math.hypot(p[0] - (a[0] + abx * t), p[1] - (a[1] + aby * t))


def is_exclusion(f):
    if f["category"] in ("green", "water"):
        return True
    tags = f.get("tags") or {}
    if tags.get("amenity") in ("school", "hospital", "parking", "marketplace"):
        return True
    if f["category"] == "landuse":
        if tags.get("landuse") in ("forest", "grass", "meadow", "farmland",
                                   "farmyard", "recreation_ground",
                                   "cemetery", "railway", "military"):
            return True
        if tags.get("leisure") in ("park", "pitch", "playground", "stadium"):
            return True
    return False


def is_infill_road(hw, width):
    return 5 <= width <= 40 and hw in (
        "primary", "secondary", "tertiary", "residential",
        "unclassified", "living_street")


def lobe_q(x, z, cx, cz, rx, rz):
    return (abs(x - cx) / rx) ** 2.6 + (abs(z - cz) / rz) ** 2.6


def in_station_district(x, y):
    q = min(lobe_q(x, y, 42, -42, 338, 108), lobe_q(x, y, 42, -48, 92, 168),
            lobe_q(x, y, -28, -178, 95, 58), lobe_q(x, y, 112, -178, 95, 58))
    notch = lobe_q(x, y, 42, -204, 42, 54) < 1.0
    if q < 1.02 and not notch:
        return True
    if -35 < x < 120 and -248 < y < -148:
        return True
    if -145 < x < 230 and -248 < y < -196:
        return True
    if -520 < x < -150 and -225 < y < -25:
        return True
    return q < 1.28 and not notch


def add_grid(grid, box, item):
    x0, x1 = math.floor(box[0] / CELL), math.floor(box[2] / CELL)
    z0, z1 = math.floor(box[1] / CELL), math.floor(box[3] / CELL)
    if (x1 - x0 + 1) * (z1 - z0 + 1) > 400:
        return
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            grid[(x, z)].append(item)


def try_place(at, d, perp, side, front_off, major, h, tmin, ctx):
    apartment = (h >> 5) % 100 < (26 if major else 15)
    front_w = 15 + h % 5 if apartment else 9.5 + h % 3
    depth = 12 + ((h >> 3) % 4) if apartment else 9.5 + ((h >> 3) % 4)
    center_off = front_off + 1.6 + depth * 0.5
    cx = at[0] + perp[0] * side * center_off
    cy = at[1] + perp[1] * side * center_off
    if in_station_district(cx, cy):
        return False
    if not (tmin[0] <= cx < tmin[0] + SIZE and tmin[1] <= cy < tmin[1] + SIZE):
        return False
    corners = [
        (cx - d[0] * front_w / 2 - perp[0] * depth / 2,
         cy - d[1] * front_w / 2 - perp[1] * depth / 2),
        (cx + d[0] * front_w / 2 - perp[0] * depth / 2,
         cy + d[1] * front_w / 2 - perp[1] * depth / 2),
        (cx + d[0] * front_w / 2 + perp[0] * depth / 2,
         cy + d[1] * front_w / 2 + perp[1] * depth / 2),
        (cx - d[0] * front_w / 2 + perp[0] * depth / 2,
         cy - d[1] * front_w / 2 + perp[1] * depth / 2),
    ]
    box = ring_bounds(corners, 0.6)
    if any(intersects(box, o) for o in ctx["placed"]):
        return False
    test_pts = corners + [(cx, cy)]
    key = (math.floor(cx / CELL), math.floor(cy / CELL))
    for ring, pbox in ctx["big"] + ctx["poly_grid"].get(key, []):
        if not intersects(box, pbox):
            continue
        if any(point_in_poly(ring, tp) for tp in test_pts):
            return False
        if any(box[0] < v[0] < box[2] and box[1] < v[1] < box[3]
               and point_in_poly(corners, v) for v in ring):
            return False
    edge_pts = test_pts + [((corners[i][0] + corners[(i + 1) % 4][0]) / 2,
                             (corners[i][1] + corners[(i + 1) % 4][1]) / 2)
                            for i in range(4)]
    for a, b, half_w, sbox in ctx["seg_grid"].get(key, []):
        if not intersects(box, sbox):
            continue
        if any(dist_seg(tp, a, b) < half_w + 0.8 for tp in edge_pts):
            return False
    ctx["placed"].append(box)
    return True


RANK = {"primary": 0, "secondary": 1, "tertiary": 2,
        "residential": 3, "unclassified": 4}


def count_tile(data, tx, tz, cap=MAX_PER_TILE):
    polys, segs, roads = [], [], []
    existing = 0
    for f in data["features"]:
        cat = f["category"]
        tags = f.get("tags") or {}
        if cat == "building":
            existing += 1
            for ring in polygon_rings(f):
                c = clean(ring)
                if len(c) >= 3:
                    polys.append((c, ring_bounds(c, 1.5)))
        elif is_exclusion(f):
            for ring in polygon_rings(f):
                c = clean(ring)
                if len(c) >= 3:
                    polys.append((c, ring_bounds(c, 1.0)))
        elif cat == "road" and f.get("points") and len(f["points"]) >= 2:
            width = max(1.2, min(45.0, f.get("width_m") or 6))
            hw = tags.get("highway", "")
            if hw in ("proposed", "construction"):
                continue
            pts = f["points"]
            for i in range(len(pts) - 1):
                segs.append((pts[i], pts[i + 1], width / 2,
                             ring_bounds([pts[i], pts[i + 1]],
                                         width / 2 + 16)))
            if is_infill_road(hw, width):
                roads.append(f)
        elif cat == "railway" and f.get("points") and len(f["points"]) >= 2:
            if tags.get("tunnel") == "yes":
                continue
            pts = f["points"]
            for i in range(len(pts) - 1):
                segs.append((pts[i], pts[i + 1], 5.5,
                             ring_bounds([pts[i], pts[i + 1]], 22)))
    if not roads:
        return 0
    poly_grid, big = defaultdict(list), []
    for p in polys:
        cells = (math.floor(p[1][2] / CELL) - math.floor(p[1][0] / CELL) + 1) * \
                (math.floor(p[1][3] / CELL) - math.floor(p[1][1] / CELL) + 1)
        if cells > 400:
            big.append(p)
        else:
            add_grid(poly_grid, p[1], p)
    seg_grid = defaultdict(list)
    for s in segs:
        add_grid(seg_grid, s[3], s)
    keep = 0.94 if existing < 60 else 0.82 if existing < 120 else \
        0.55 if existing < 220 else 0.30
    roads.sort(key=lambda r: (RANK.get((r.get("tags") or {}).get("highway", ""), 5),
                              r.get("id") or ""))
    ctx = {"placed": [], "big": big, "poly_grid": poly_grid,
           "seg_grid": seg_grid}
    tmin = (tx * SIZE, tz * SIZE)
    count = 0
    for road in roads:
        if count >= cap:
            break
        width = max(5.0, min(40.0, road.get("width_m") or 6))
        half = width / 2
        hw = (road.get("tags") or {}).get("highway", "")
        major = hw in ("primary", "secondary", "tertiary")
        pts = road["points"]
        total = sum(math.hypot(pts[i + 1][0] - pts[i][0],
                               pts[i + 1][1] - pts[i][1])
                    for i in range(len(pts) - 1))
        if total < 30:
            continue
        step_len = 12 if major else 11
        phase = 4 + hash_cs(road.get("id"), 71000) % step_len
        step, acc = 0, 0.0
        for i in range(len(pts) - 1):
            if count >= cap:
                break
            a, b = pts[i], pts[i + 1]
            seg_len = math.hypot(b[0] - a[0], b[1] - a[1])
            if seg_len < 0.01:
                continue
            d = ((b[0] - a[0]) / seg_len, (b[1] - a[1]) / seg_len)
            perp = (d[1], -d[0])
            while phase + step * step_len <= acc + seg_len and count < cap:
                dist = phase + step * step_len
                s = step
                step += 1
                if dist < 9 or dist > total - 9:
                    continue
                off = max(0.0, dist - acc)
                at = (a[0] + d[0] * off, a[1] + d[1] * off)
                for side_i in range(2):
                    if count >= cap:
                        break
                    side = 1 if side_i == 0 else -1
                    h = hash_cs(road.get("id"), 72000 + s * 2 + side_i)
                    if h % 1000 >= keep * 1000:
                        continue
                    if try_place(at, d, perp, side, half, major, h,
                                 tmin, ctx):
                        count += 1
                    if count < cap and existing < 120 and (h >> 9) % 100 < 38:
                        h2 = hash_cs(road.get("id"), 73000 + s * 2 + side_i)
                        at2 = (at[0] + perp[0] * side * 17,
                               at[1] + perp[1] * side * 17)
                        if try_place(at2, d, perp, side, half + 17, major,
                                     h2, tmin, ctx):
                            count += 1
            acc += seg_len
    return count


def main():
    # v51 tier 上限：Low 75 / Medium 110 / High·Ultra 150
    caps = (75, 110, MAX_PER_TILE)
    tiles = {c: {} for c in caps}
    for fn in glob.glob(TILES):
        m = re.search(r"tile_(-?\d+)_(-?\d+)", fn)
        if not m:
            continue
        tx, tz = int(m.group(1)), int(m.group(2))
        with open(fn) as fh:
            data = json.load(fh)
        for c in caps:
            tiles[c][(tx, tz)] = count_tile(data, tx, tz, c)
    for c in caps:
        vals = sorted(tiles[c].values())
        print("cap", c, "tiles", len(vals), "total", sum(vals),
              "median", vals[len(vals) // 2], "max", vals[-1],
              "at-cap", sum(1 for v in vals if v >= c))
        for r in (1, 2, 3, 4):
            worst = 0
            for (x, z) in tiles[c]:
                total = sum(tiles[c].get((x + dx, z + dz), 0)
                            for dx in range(-r, r + 1)
                            for dz in range(-r, r + 1))
                worst = max(worst, total)
            print(" cap%d r%d worst-window infill" % (c, r), worst)


if __name__ == "__main__":
    main()
