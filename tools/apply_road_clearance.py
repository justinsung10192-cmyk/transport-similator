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
            for k in ("clear_dx", "clear_dz", "clear_skip", "clear_scale"):
                if k in f: del f[k]; dirty = True
            # 地標專屬建模豁免：量體由 LandmarkBuilder 控制，
            # 大佔地（如高雄車站）不可被淨空誤刪（v65 實測根因）
            tags = f.get("tags") or {}
            if f["id"] in ("relation/14940189",) or \
                    (tags.get("name") == "高雄車站"
                     and tags.get("building") == "train_station") or \
                    "八五大樓" in (tags.get("name") or "") or \
                    "大遠百" in (tags.get("name") or "") or \
                    "舊高雄車站" in (tags.get("name") or ""):
                continue
            rs = rings(f)
            if not rs: continue
            work = [[list(p) for p in r] for r in rs]
            cand = set()
            for r in work:
                xs = [p[0] for p in r]; ys = [p[1] for p in r]
                for gx in range(int(min(xs)//CELL) - 2, int(max(xs)//CELL) + 3):
                    for gy in range(int(min(ys)//CELL) - 2, int(max(ys)//CELL) + 3):
                        cand.update(grid.get((gx, gy), []))
            total_dx = total_dz = total = 0.0; ok = True
            # 使用者規則：侵入建築移回路緣外正確位置保留，不移除。
            # 深侵入也推離（上限放寬至 45m），僅推不開才略過。
            for _ in range(16):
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
                if wd > 45 or total + wd > 48: ok = False; break
                ax, ay = c[0] - wq[0], c[1] - wq[1]
                n = math.hypot(ax, ay)
                if n < 0.1:
                    # 重心壓在中心線上：沿道路垂直方向推離
                    ax, ay = -(b[1] - a[1]), (b[0] - a[0])
                    n = math.hypot(ax, ay) or 1.0
                sx, sz = ax / n * wd, ay / n * wd
                for r in work:
                    for p in r: p[0] += sx; p[1] += sz
                total_dx += sx; total_dz += sz; total += wd
            else:
                ok = False
            if not ok:
                # 推離迭代失敗（夾在多條路之間震盪）：螺旋搜尋
                # 最小位移的淨空位置，保留建築不移除（使用者規則）
                base = [[list(p) for p in r] for r in rs]
                def max_depth(ox, oz):
                    wd2 = 0.0
                    for a, b, half in cand:
                        for r in base:
                            for i in range(len(r)):
                                p = (r[i][0] + ox, r[i][1] + oz)
                                q = (r[(i + 1) % len(r)][0] + ox,
                                     r[(i + 1) % len(r)][1] + oz)
                                dmin = seg_seg_dist(p, q, a, b)
                                if half + 0.3 - dmin > 0.02:
                                    return 1.0  # 提早結束
                    return wd2
                found = None
                for radius in [x * 2.0 for x in range(1, 41)] + \
                        [80.0 + x * 5.0 for x in range(1, 25)]:
                    for k in range(24):
                        ang = k * math.pi / 12
                        ox, oz = radius * math.cos(ang), radius * math.sin(ang)
                        if max_depth(ox, oz) <= 0.02:
                            found = (ox, oz); break
                    if found: break
                if found:
                    f["clear_dx"] = round(found[0], 2)
                    f["clear_dz"] = round(found[1], 2)
                    shifted += 1; dirty = True
                else:
                    # 大型佔地（廠區/園區，道路穿佔地）：縮回路緣內保留
                    cx, cy = centroid(base[0])  # 與遊戲/稽核多邊形重心一致
                    scaled = None
                    for sc in (0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3, 0.2, 0.15):
                        def depth_sc(ox, oz, sc=sc):
                            for a, b, half in cand:
                                for r in base:
                                    for i in range(len(r)):
                                        p = (cx + (r[i][0]-cx)*sc + ox,
                                             cy + (r[i][1]-cy)*sc + oz)
                                        q0 = r[(i+1) % len(r)]
                                        q = (cx + (q0[0]-cx)*sc + ox,
                                             cy + (q0[1]-cy)*sc + oz)
                                        if half + 0.3 - seg_seg_dist(p, q, a, b) > 0.02:
                                            return 1.0
                            return 0.0
                        if depth_sc(0, 0) <= 0.02:
                            scaled = (sc, 0.0, 0.0); break
                        for radius in (10.0, 20.0, 40.0, 80.0):
                            hit = None
                            for k in range(24):
                                ang = k * math.pi / 12
                                ox, oz = radius*math.cos(ang), radius*math.sin(ang)
                                if depth_sc(ox, oz) <= 0.02:
                                    hit = (sc, ox, oz); break
                            if hit: scaled = hit; break
                        if scaled: break
                    if scaled:
                        f["clear_scale"] = scaled[0]
                        if scaled[1] or scaled[2]:
                            f["clear_dx"] = round(scaled[1], 2)
                            f["clear_dz"] = round(scaled[2], 2)
                        shifted += 1; dirty = True
                    else:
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
