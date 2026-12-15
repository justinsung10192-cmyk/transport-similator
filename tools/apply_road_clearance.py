#!/usr/bin/env python3
"""v65 道路淨空預計算：全域道路逐邊量測建築侵入，位移寫回分塊 JSON。

每棟建築新增 clear_dx/clear_dz（整棟推離路緣外 0.3m 的位移）或
clear_skip=1（侵入 >7m 或推不開，遊戲略過生成）。遊戲端
TileMeshBuilder 套用位移後再跑同分塊逐邊檢查作防呆。
重跑前先清除舊 clear_* 欄位，冪等。
"""
import glob, json, math, sys
sys.path.insert(0, "tools")
from audit_road_clearance import seg_seg_dist, seg_dist, centroid, rings
from collections import defaultdict

def main():
    files = sorted(glob.glob("Assets/StreamingAssets/Data/MapTiles/tile_*.json"))
    docs = {}
    roads = []
    for fn in files:
        d = json.load(open(fn)); docs[fn] = d
        for f in d["features"]:
            if f["category"] == "road" and f.get("points"):
                hw = (f.get("tags") or {}).get("highway", "")
                # 只淨空車行道路；service/track/步道多為園區內車道，
                # 納入會誤刪夢時代/航廈等大佔地建築
                if hw in ("primary","secondary","tertiary","residential",
                          "unclassified","trunk","motorway","living_street") \
                        or hw.endswith("_link"):
                    roads.append(f)
    grid = defaultdict(list); CELL = 100.0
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
    shifted = skipped = changed_files = 0
    for fn, d in docs.items():
        dirty = False
        for f in d["features"]:
            if f["category"] != "building":
                continue
            for k in ("clear_dx", "clear_dz", "clear_skip"):
                if k in f: del f[k]; dirty = True
            rs = rings(f)
            if not rs: continue
            work = [[list(p) for p in r] for r in rs]
            cand = set()
            for r in work:
                xs = [p[0] for p in r]; ys = [p[1] for p in r]
                for gx in range(int(min(xs)//CELL), int(max(xs)//CELL) + 1):
                    for gy in range(int(min(ys)//CELL), int(max(ys)//CELL) + 1):
                        cand.update(grid.get((gx, gy), []))
            total_dx = total_dz = total = 0.0; ok = True
            for _ in range(4):
                pts_all = [p for r in work for p in r]
                c = (sum(p[0] for p in pts_all) / len(pts_all),
                     sum(p[1] for p in pts_all) / len(pts_all))
                wd = 0.0; wq = None
                for a, b, half in cand:
                    for r in work:
                        for i in range(len(r)):
                            dmin = seg_seg_dist(r[i], r[(i + 1) % len(r)], a, b)
                            depth = half + 0.3 - dmin
                            if depth > wd:
                                wd = depth
                                dx, dy = b[0] - a[0], b[1] - a[1]
                                L = dx * dx + dy * dy
                                t = 0 if L < 1e-9 else max(0, min(1,
                                    ((c[0]-a[0])*dx + (c[1]-a[1])*dy) / L))
                                wq = (a[0] + t * dx, a[1] + t * dy)
                if wd <= 0.02: break
                if wd > 7 or total + wd > 8: ok = False; break
                ax, ay = c[0] - wq[0], c[1] - wq[1]
                n = math.hypot(ax, ay)
                if n < 0.1: ok = False; break
                sx, sz = ax / n * wd, ay / n * wd
                for r in work:
                    for p in r: p[0] += sx; p[1] += sz
                total_dx += sx; total_dz += sz; total += wd
            else:
                ok = False
            if not ok:
                f["clear_skip"] = 1; skipped += 1; dirty = True
            elif total > 0:
                f["clear_dx"] = round(total_dx, 2)
                f["clear_dz"] = round(total_dz, 2)
                shifted += 1; dirty = True
        if dirty:
            changed_files += 1
            with open(fn, "w") as fh:
                json.dump(d, fh, ensure_ascii=False, separators=(",", ":"))
    print(json.dumps({"shifted": shifted, "skipped": skipped,
                      "changed_files": changed_files}, ensure_ascii=False))

if __name__ == "__main__":
    main()
