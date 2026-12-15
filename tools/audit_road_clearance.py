#!/usr/bin/env python3
"""道路淨空稽核：建築佔地多邊形 vs 道路中心線半寬。

現行遊戲規則（BuildingGenerator.IntrudesRoad）只查重心；本稽核量測
「重心通過、但佔地邊/角壓入路面」的漏網數量，並區分車行道路與
步道類。--strict 模擬修復後規則（任一邊距中心線 < 半寬+0.3 即略過），
侵入應歸零。座標為地圖本地公尺（原點高雄車站）。
"""
import glob, json, math, sys
from collections import defaultdict

NON_VEHICLE = {"footway", "path", "pedestrian", "steps", "cycleway",
               "bridleway", "corridor", "platform", "service", "track",
               "proposed", "construction", "raceway", "pitline"}

def load():
    roads, buildings = {}, {}
    for fn in glob.glob("Assets/StreamingAssets/Data/MapTiles/tile_*.json"):
        d = json.load(open(fn))
        for f in d["features"]:
            f["_tile"] = fn
            if f["category"] == "road" and f.get("points"):
                roads.setdefault(f["id"], f)
            elif f["category"] == "building":
                buildings.setdefault(f["id"], f)
    return list(roads.values()), list(buildings.values())

def rings(f):
    if f.get("rings"):
        return [r for r in f["rings"] if len(r) >= 3]
    p = f.get("points")
    return [p] if p and len(p) >= 3 else []

def centroid(ring):
    a = cx = cy = 0.0
    for i in range(len(ring)):
        x1, y1 = ring[i]; x2, y2 = ring[(i + 1) % len(ring)]
        cr = x1 * y2 - x2 * y1; a += cr; cx += (x1 + x2) * cr; cy += (y1 + y2) * cr
    if abs(a) < 1e-6:
        return (sum(p[0] for p in ring) / len(ring),
                sum(p[1] for p in ring) / len(ring))
    return (cx / (3 * a), cy / (3 * a))

def seg_dist(p, a, b):
    ax, ay = a; bx, by = b; px, py = p
    dx, dy = bx - ax, by - ay
    L = dx * dx + dy * dy
    t = 0 if L < 1e-9 else max(0, min(1, ((px - ax) * dx + (py - ay) * dy) / L))
    return math.hypot(px - (ax + t * dx), py - (ay + t * dy))

def seg_seg_dist(p1, p2, p3, p4):
    def orient(a, b, c):
        return (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])
    d1, d2 = orient(p3, p4, p1), orient(p3, p4, p2)
    d3, d4 = orient(p1, p2, p3), orient(p1, p2, p4)
    if ((d1 > 0) != (d2 > 0)) and ((d3 > 0) != (d4 > 0)):
        return 0.0
    return min(seg_dist(p1, p3, p4), seg_dist(p2, p3, p4),
               seg_dist(p3, p1, p2), seg_dist(p4, p1, p2))

def main():
    strict = "--strict" in sys.argv
    roads, buildings = load()
    # 空間格：道路段（中心線, 半寬, 是否車行, 名稱）
    grid = defaultdict(list); CELL = 100.0
    for r in roads:
        hw = (r.get("tags") or {}).get("highway", "")
        half = max(1.5, min(45.0, r.get("width_m") or 0)) / 2
        veh = hw not in NON_VEHICLE
        pts = r["points"]
        for i in range(len(pts) - 1):
            a, b = tuple(pts[i]), tuple(pts[i + 1])
            x0 = int((min(a[0], b[0]) - half - 2) // CELL)
            x1 = int((max(a[0], b[0]) + half + 2) // CELL)
            y0 = int((min(a[1], b[1]) - half - 2) // CELL)
            y1 = int((max(a[1], b[1]) + half + 2) // CELL)
            for gx in range(x0, x1 + 1):
                for gy in range(y0, y1 + 1):
                    grid[(gx, gy)].append((a, b, half, veh, hw,
                                            (r.get("tags") or {}).get("name", ""), r["id"], r.get("_tile","")))
    # 路線走廊點（83 去返 + 紅線）
    route_pts = []
    for fn in ("bus_83", "mrt_red"):
        d = json.load(open(f"Assets/StreamingAssets/Data/Routes/{fn}.json"))
        def walk(o):
            if isinstance(o, dict):
                if "path_local_xz" in o and isinstance(o["path_local_xz"], list):
                    route_pts.extend(o["path_local_xz"])
                for v in o.values(): walk(v)
            elif isinstance(o, list):
                for v in o: walk(v)
        walk(d)
    rgrid = defaultdict(list)
    for p in route_pts:
        if isinstance(p, list) and len(p) >= 2 and isinstance(p[0], (int, float)):
            rgrid[(int(p[0] // 100), int(p[1] // 100))].append(p)
    def near_route(c, rad=80):
        gx, gy = int(c[0] // 100), int(c[1] // 100)
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for p in rgrid.get((gx + dx, gy + dy), []):
                    if math.hypot(p[0] - c[0], p[1] - c[1]) < rad:
                        return True
        return False

    stats = defaultdict(int); worst = []
    for b in buildings:
        if b.get("clear_skip"):
            stats["clear_skip"] += 1; continue
        for ring0 in rings(b):
            sc = b.get("clear_scale", 1)
            cc = centroid(ring0)
            ring = [[cc[0] + (p[0]-cc[0])*sc + b.get("clear_dx", 0),
                     cc[1] + (p[1]-cc[1])*sc + b.get("clear_dz", 0)]
                    for p in ring0]
            c = centroid(ring)
            cand = set()
            xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
            for gx in range(int(min(xs)//CELL), int(max(xs)//CELL) + 1):
                for gy in range(int(min(ys)//CELL), int(max(ys)//CELL) + 1):
                    for s in grid.get((gx, gy), []):
                        cand.add(id(s) if False else s)
            # 現行規則：重心侵入任一道路（半寬+0.3）→ 略過
            centroid_hit = any(seg_dist(c, s[0], s[1]) < s[2] + 0.3 for s in cand)
            # 多邊形邊侵入（車行 / 步道分開）
            veh_depth = path_depth = 0.0; veh_name = ""
            for s in cand:
                dmin = min(seg_seg_dist(ring[i], ring[(i+1) % len(ring)], s[0], s[1])
                           for i in range(len(ring)))
                depth = s[2] - dmin
                if depth > 0:
                    if s[3] and depth > veh_depth:
                        veh_depth, veh_name = depth, s[5] or s[4]
                    elif not s[3]:
                        path_depth = max(path_depth, depth)
            stats["rings_total"] += 1
            if centroid_hit:
                stats["skipped_by_centroid_rule"] += 1
                continue
            if strict:
                # 模擬 v65 推離規則（僅同分塊道路，如遊戲實作）
                ring2 = [list(p) for p in ring]; total = 0.0; ok = True
                # 與遊戲一致：只推離同分塊主要車行道路子集（TileMeshBuilder.vehicleRoads），
                # 全域複驗才用全部車行道路；舊版以全部道路推離會高估殘留
                VEH_SUBSET = {"primary","secondary","tertiary","residential",
                              "unclassified","trunk","motorway","living_street"}
                same = [s for s in cand if s[7] == b.get("_tile", "")
                        and (s[4] in VEH_SUBSET or s[4].endswith("_link"))]
                for _ in range(4):
                    c2 = centroid(ring2); wd = 0.0; wq = None
                    for s in same:
                        for i in range(len(ring2)):
                            dmin = seg_seg_dist(ring2[i], ring2[(i+1)%len(ring2)], s[0], s[1])
                            depth = s[2] + 0.3 - dmin
                            if depth > wd:
                                wd = depth
                                # 最近道路點近似：段上距重心最近點
                                ax, ay = s[0]; bx, by = s[1]
                                dx, dy = bx-ax, by-ay; L = dx*dx+dy*dy
                                t = 0 if L < 1e-9 else max(0, min(1, ((c2[0]-ax)*dx+(c2[1]-ay)*dy)/L))
                                wq = (ax+t*dx, ay+t*dy)
                    if wd <= 0.02: break
                    if wd > 7 or total + wd > 8: ok = False; break
                    ax_, ay_ = c2[0]-wq[0], c2[1]-wq[1]
                    n = math.hypot(ax_, ay_)
                    if n < 0.1: ok = False; break
                    for p in ring2: p[0] += ax_/n*wd; p[1] += ay_/n*wd
                    total += wd
                else:
                    ok = False
                if not ok:
                    stats["skipped_by_strict_rule"] += 1
                    continue
                if total > 0: stats["shifted_by_strict_rule"] += 1
                # 推離後以全域道路複驗殘留（含跨分塊盲區）
                veh_depth = path_depth = 0.0; veh_name = ""
                for s in cand:
                    dmin = min(seg_seg_dist(ring2[i], ring2[(i+1)%len(ring2)], s[0], s[1])
                               for i in range(len(ring2)))
                    depth = s[2] - dmin
                    if depth > 0:
                        if s[3] and depth > veh_depth: veh_depth, veh_name = depth, s[5] or s[4]
                        elif not s[3]: path_depth = max(path_depth, depth)
                c = centroid(ring2)
            stats["built"] += 1
            if veh_depth > 0.05:
                stats["intrude_vehicle_road"] += 1
                if veh_depth > 1.0: stats["intrude_vehicle_gt1m"] += 1
                if veh_depth > 3.0: stats["intrude_vehicle_gt3m"] += 1
                if near_route(c): stats["intrude_near_route"] += 1
                if math.hypot(c[0], c[1]) < 700: stats["intrude_station_district"] += 1
                worst.append((round(veh_depth, 2), b["id"], veh_name,
                              [round(c[0]), round(c[1])],
                              (b.get("tags") or {}).get("name", "")))
            if path_depth > 0.05:
                stats["intrude_path_only"] += 1
    worst.sort(reverse=True)
    print(json.dumps({"mode": "strict" if strict else "current",
                      "roads": len(roads), "buildings": len(buildings),
                      **stats, "worst10": worst[:10]}, ensure_ascii=False, indent=1))

if __name__ == "__main__":
    main()
