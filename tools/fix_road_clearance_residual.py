#!/usr/bin/env python3
"""v65 道路淨空第二道：全域複驗殘留侵入（跨分塊盲區修復）。

apply_road_clearance.py 只推離主要車行道路；audit --strict 以全域
車行道路（非 NON_VEHICLE）複驗仍有殘留（2026-12-15 實測 20 棟，
最深 4.11m，含路線走廊 1 棟）。本工具在 apply 之後執行：套用既有
clear_dx/clear_dz 後，以全域車行道路逐邊量測，仍侵入 >0.05m 者
再推離（累計位移上限 8m），推不開標 clear_skip=1。冪等：重跑時
已 clear_skip 者略過，已推離者不再侵入即不動。
"""
import glob, json, math, sys
sys.path.insert(0, "tools")
from audit_road_clearance import seg_seg_dist, rings, NON_VEHICLE
from collections import defaultdict

CELL = 100.0

def main():
    files = sorted(glob.glob("Assets/StreamingAssets/Data/MapTiles/tile_*.json"))
    docs, roads = {}, []
    for fn in files:
        d = json.load(open(fn)); docs[fn] = d
        for f in d["features"]:
            if f["category"] == "road" and f.get("points"):
                hw = (f.get("tags") or {}).get("highway", "")
                if hw not in NON_VEHICLE:
                    roads.append(f)
    grid = defaultdict(list)
    for r in roads:
        half = max(1.5, min(45.0, r.get("width_m") or 0)) / 2
        pts = [tuple(p) for p in r["points"]]
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            for gx in range(int((min(a[0], b[0]) - half - 10) // CELL),
                            int((max(a[0], b[0]) + half + 10) // CELL) + 1):
                for gy in range(int((min(a[1], b[1]) - half - 10) // CELL),
                                int((max(a[1], b[1]) + half + 10) // CELL) + 1):
                    grid[(gx, gy)].append((a, b, half))
    pushed = skipped = changed_files = 0
    for fn, d in docs.items():
        dirty = False
        for f in d["features"]:
            if f["category"] != "building" or f.get("clear_skip"):
                continue
            rs = rings(f)
            if not rs:
                continue
            dx0, dz0 = f.get("clear_dx", 0), f.get("clear_dz", 0)
            work = [[[p[0] + dx0, p[1] + dz0] for p in r] for r in rs]
            cand = set()
            for r in work:
                xs = [p[0] for p in r]; ys = [p[1] for p in r]
                for gx in range(int(min(xs) // CELL) - 1, int(max(xs) // CELL) + 2):
                    for gy in range(int(min(ys) // CELL) - 1, int(max(ys) // CELL) + 2):
                        cand.update(grid.get((gx, gy), []))
            total_dx = total_dz = 0.0
            moved = math.hypot(dx0, dz0)
            ok = True
            for _ in range(6):
                pts_all = [p for r in work for p in r]
                c = (sum(p[0] for p in pts_all) / len(pts_all),
                     sum(p[1] for p in pts_all) / len(pts_all))
                wd, wq = 0.0, None
                for a, b, half in cand:
                    for r in work:
                        for i in range(len(r)):
                            dmin = seg_seg_dist(r[i], r[(i + 1) % len(r)], a, b)
                            depth = half + 0.3 - dmin
                            if depth > wd:
                                wd = depth
                                ddx, ddy = b[0] - a[0], b[1] - a[1]
                                L = ddx * ddx + ddy * ddy
                                t = 0 if L < 1e-9 else max(0, min(1,
                                    ((c[0] - a[0]) * ddx + (c[1] - a[1]) * ddy) / L))
                                wq = (a[0] + t * ddx, a[1] + t * ddy)
                if wd <= 0.05:
                    break
                if moved + wd > 8:
                    ok = False; break
                ax, ay = c[0] - wq[0], c[1] - wq[1]
                n = math.hypot(ax, ay)
                if n < 0.1:
                    ok = False; break
                sx, sz = ax / n * wd, ay / n * wd
                for r in work:
                    for p in r:
                        p[0] += sx; p[1] += sz
                total_dx += sx; total_dz += sz; moved += wd
            else:
                ok = False
            if not ok:
                f["clear_skip"] = 1
                f.pop("clear_dx", None); f.pop("clear_dz", None)
                skipped += 1; dirty = True
            elif total_dx or total_dz:
                f["clear_dx"] = round(dx0 + total_dx, 2)
                f["clear_dz"] = round(dz0 + total_dz, 2)
                pushed += 1; dirty = True
        if dirty:
            changed_files += 1
            with open(fn, "w") as fh:
                json.dump(d, fh, ensure_ascii=False, separators=(",", ":"))
    print(json.dumps({"residual_pushed": pushed, "residual_skipped": skipped,
                      "changed_files": changed_files}, ensure_ascii=False))

if __name__ == "__main__":
    main()
