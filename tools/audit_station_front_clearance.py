#!/usr/bin/env python3
"""站前截圖區固定建模 vs 車行道路淨空稽核 + 俯視標註圖。

機位 st_plaza_ground: 相機 (98,4.5,-250) -> 注視 (38,11,-178)
(GameRoot.cs)。足跡鏡像 StationDistrictBuilder.cs 的固定座標；
改 builder 時同步改本檔 OBJECTS。淨空 = 足跡邊到道路中心線距離
- 道路半寬；負值 = 壓入車道。車行道路 = secondary/tertiary/
residential/*_link（footway/service 不計，另註）。
用法: python3 tools/audit_station_front_clearance.py [--png out.png]
"""
import glob, json, math, sys
from collections import defaultdict

VEH = {"secondary", "tertiary", "residential", "primary", "trunk",
       "unclassified", "living_street", "motorway"}

def rect(name, cx, cz, w, d, kind="ground"):
    return (name, kind, [(cx-w/2, cz-d/2), (cx+w/2, cz-d/2),
                         (cx+w/2, cz+d/2), (cx-w/2, cz+d/2)])

def circ(name, cx, cz, r, kind="ground"):
    return (name, kind, [(cx + r*math.cos(i*math.pi/8),
                          cz + r*math.sin(i*math.pi/8)) for i in range(16)])

def poly(name, pts, kind="ground"):
    return (name, kind, pts)

def objects():
    o = []
    # 站前廣場鋪面（多邊形，南緣沿建國/站東路北側退讓）
    o.append(poly("站前廣場鋪面", [(-28,-202),(-20,-210),(-4,-220),(20,-227),
                                  (52,-228),(76,-224),(92,-217),(104,-207),
                                  (112,-196),(112,-191),(-28,-191)]))
    for x in (6, 26, 82, 90):
        for z in (-223, -216, -200):
            o.append(rect(f"廣場樹花台({x},{z})", x, z, 3.4, 3.4))
            o.append(circ(f"廣場樹冠({x},{z})", x, z, 3.34, "overhang"))
    for x, z in ((12,-227), (36,-227), (64,-227), (88,-222)):
        o.append(circ(f"廣場燈({x},{z})", x, z, 0.22))
    for x in (16, 28.4, 40.8, 53.2):
        o.append(circ(f"車阻({x},-227.5)", x, -227.5, 0.13))
    for x, z in ((66,-225), (78,-222), (90,-218)):
        o.append(circ(f"車阻({x},{z})", x, z, 0.13))
    o.append(rect("站前廣場牌", -14, -204, 8.5, 0.3))
    o.append(rect("轉乘導引牌", 16, -226, 12, 0.3))
    o.append(rect("客運導引牌", 116, -233, 12, 0.3))
    o.append(circ("計程車牌", 104, -214, 0.4))
    o.append(rect("YouBike列", 24, -229.5, 16, 1.6))
    o.append(rect("捷運入口西", -6, -204, 8.2, 6.2))
    o.append(rect("捷運入口東", 90, -204, 8.2, 6.2))
    o.append(circ("紅鯉魚噴泉", 42, -216, 8.8))
    # 舊站（中心 42,-178，面寬38 進深17，門廊/台階至 frontZ-7.6）
    o.append(rect("舊站本體+門廊", 42, -181.8, 38, 24.6))
    # 兩棟 57.7m 大樓（含裙樓 +9/+8 與南向雨棚柱至 center-26.6）
    o.append(rect("西南商業大樓裙樓", -105, -193, 71, 44))
    o.append(rect("西南大樓雨棚", -105, -219.6, 32.2, 5.2, "overhang"))
    o.append(rect("東南旅館大樓裙樓", 190, -208, 71, 44))
    o.append(rect("東南大樓雨棚", 190, -234.6, 32.2, 5.2, "overhang"))
    # 南大廳（含雨棚柱至 z=-138-21.2）
    o.append(rect("南大廳", 42, -138, 160, 32))
    o.append(rect("北大廳", 42, 48, 132, 32))
    o.append(rect("西翼裙樓", -190, 2, 80, 32))
    o.append(rect("東翼裙樓", 200, -42, 80, 46))
    o.append(rect("南大廳雨棚柱列", 42, -159.2, 80, 0.3))
    # 天棚花柱（鏡像 builder 網格+排除規則，柱基 r=1.25）
    def lobe(x, z, cx, cz, rx, rz):
        return (abs(x-cx)/rx)**2.6 + (abs(z-cz)/rz)**2.6
    def canopy_q(x, z):
        return min(lobe(x,z,42,-42,338,108), lobe(x,z,42,-48,92,168),
                   lobe(x,z,-28,-178,95,58), lobe(x,z,112,-178,95,58))
    def canopy_inside(x, z):
        if lobe(x, z, 42, -204, 42, 54) < 1.0: return False
        ang = math.atan2(z+50, x-42)
        wave = 1 + 0.030*math.sin(ang*9+1.3) + 0.018*math.sin(ang*17)
        return canopy_q(x, z) < wave
    cols = 0
    gx = -262.0
    while gx <= 348:
        gz = -208.0
        while gz <= 108:
            px = gx + ((cols*23) % 9) - 4
            pz = gz + ((cols*37) % 9) - 4
            cols += 1
            if (canopy_inside(px, pz) and canopy_q(px, pz) <= 0.94
                    and abs(px-145) >= 13 and abs(px+40) >= 13
                    and math.hypot(px-42, pz+95) >= 45
                    and not (abs(pz+138) < 21 and -75 < px < 160)
                    and not (abs(pz-48) < 21 and -65 < px < 150)
                    and not (abs(pz+74) < 9 and px > 140)
                    and not (abs(px-276) < 8 and pz > -80)
                    and not (abs(pz-3) < 10 and px > 145)
                    and not (px < -35 and abs(pz-29) < 9)
                    and not (px < -35 and abs(pz-(-43-0.147*(px+112))) < 9)):
                o.append(circ(f"天棚花柱({px:.0f},{pz:.0f})", px, pz, 1.25))
            gz += 35
        gx += 38
    # 號誌門架柱（±19，中心 29）
    for cz in (-252, -262):
        for px in (10, 53):
            o.append(circ(f"門架柱({px},{cz})", px, cz, 0.16))
    # 建國路候車亭/停靠公車
    o.append(rect("建國路北側候車亭", -96, -216, 25, 3.6))
    o.append(rect("建國路南側候車亭", -78, -244, 25, 3.6))
    o.append(rect("停靠83公車", -96, -223.2, 11, 2.55, "vehicle"))
    # 保安宮（屋頂 26x20）
    o.append(rect("保安宮屋頂", -63, -277, 26, 20))
    return o

def load_roads():
    roads = {}
    for fn in glob.glob("Assets/StreamingAssets/Data/MapTiles/tile_*.json"):
        d = json.load(open(fn))
        for f in d["features"]:
            if f["category"] == "road" and f.get("points"):
                roads[f["id"]] = f
    segs = []
    for r in roads.values():
        hw = (r.get("tags") or {}).get("highway", "")
        if hw not in VEH and not hw.endswith("_link"):
            continue
        half = max(1.5, min(45.0, r.get("width_m") or 0)) / 2
        name = (r.get("tags") or {}).get("name", "") or hw
        pts = [tuple(p) for p in r["points"]]
        for a, b in zip(pts, pts[1:]):
            if max(a[0], b[0]) < -220 or min(a[0], b[0]) > 300: continue
            if max(a[1], b[1]) < -420 or min(a[1], b[1]) > 180: continue
            segs.append((a, b, half, name))
    return segs

def seg_dist(p, a, b):
    dx, dy = b[0]-a[0], b[1]-a[1]
    L = dx*dx + dy*dy
    t = 0 if L < 1e-9 else max(0, min(1, ((p[0]-a[0])*dx+(p[1]-a[1])*dy)/L))
    return math.hypot(p[0]-(a[0]+t*dx), p[1]-(a[1]+t*dy))

def seg_seg(p1, p2, p3, p4):
    def orient(a, b, c):
        return (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])
    d1, d2 = orient(p3, p4, p1), orient(p3, p4, p2)
    d3, d4 = orient(p1, p2, p3), orient(p1, p2, p4)
    if ((d1 > 0) != (d2 > 0)) and ((d3 > 0) != (d4 > 0)):
        return 0.0
    return min(seg_dist(p1, p3, p4), seg_dist(p2, p3, p4),
               seg_dist(p3, p1, p2), seg_dist(p4, p1, p2))

def point_in_poly(p, poly):
    inside = False
    j = len(poly) - 1
    for i in range(len(poly)):
        a, b = poly[i], poly[j]
        if ((a[1] > p[1]) != (b[1] > p[1])
                and p[0] < (b[0]-a[0])*(p[1]-a[1])/(b[1]-a[1]) + a[0]):
            inside = not inside
        j = i
    return inside

def clearance(foot, segs):
    best, bname = 1e9, ""
    for a, b, half, name in segs:
        d = min(seg_seg(foot[i], foot[(i+1) % len(foot)], a, b)
                for i in range(len(foot)))
        if d > 0 and (point_in_poly(a, foot) or point_in_poly(b, foot)):
            d = 0.0
        c = d - half
        if c < best:
            best, bname = c, name
    return best, bname

def main():
    segs = load_roads()
    rows = []
    for name, kind, foot in objects():
        c, road = clearance(foot, segs)
        rows.append((c, name, kind, road))
    rows.sort()
    bad = [r for r in rows if r[0] < 0 and r[2] == "ground"]
    print(f"objects={len(rows)} ground_intrusions={len(bad)}")
    for c, name, kind, road in rows[:25]:
        print(f"{c:+7.2f}m  {kind:8s} {name}  最近車行道路:{road}")
    if "--png" in sys.argv:
        draw_png(sys.argv[sys.argv.index("--png") + 1], segs, rows)
    return 1 if bad else 0

def draw_png(path, segs, rows):
    from PIL import Image, ImageDraw, ImageFont
    W, H = 1500, 1050
    x0, x1, z0, z1 = -190, 270, -330, -120  # z0 南 z1 北
    img = Image.new("RGB", (W, H), (238, 240, 236))
    dr = ImageDraw.Draw(img, "RGBA")
    def X(x): return (x - x0) / (x1 - x0) * W
    def Y(z): return H - (z - z0) / (z1 - z0) * H
    def S(m): return m / (x1 - x0) * W
    font = ImageFont.truetype(
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc", 25)
    small = ImageFont.truetype(
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc", 20)
    # 道路面（依實際寬度）+ 中心線
    for a, b, half, name in segs:
        dr.line([X(a[0]), Y(a[1]), X(b[0]), Y(b[1])],
                fill=(70, 74, 82), width=max(2, int(S(half*2))))
    for a, b, half, name in segs:
        dr.line([X(a[0]), Y(a[1]), X(b[0]), Y(b[1])],
                fill=(245, 200, 60), width=2)
    cmap = {r[1]: r[0] for r in rows}
    for name, kind, foot in objects():
        c = cmap[name]
        pts = [(X(x), Y(z)) for x, z in foot]
        if kind == "overhang":
            dr.polygon(pts, outline=(40, 130, 60), width=2)
        elif c < 0:
            dr.polygon(pts, fill=(220, 40, 40, 170), outline=(160, 0, 0), width=3)
        else:
            dr.polygon(pts, fill=(60, 160, 90, 110), outline=(30, 110, 60), width=2)
    # 相機與視線
    cam, tgt = (98, -250), (38, -178)
    dr.line([X(cam[0]), Y(cam[1]), X(tgt[0]), Y(tgt[1])],
            fill=(30, 90, 220), width=3)
    dr.ellipse([X(cam[0])-9, Y(cam[1])-9, X(cam[0])+9, Y(cam[1])+9],
               fill=(30, 90, 220))
    dr.text((X(cam[0])+14, Y(cam[1])-12), "截圖相機(98,-250)",
            fill=(20, 60, 160), font=small)
    dr.text((X(tgt[0])+12, Y(tgt[1])-10), "注視舊站(38,-178)",
            fill=(20, 60, 160), font=small)
    for txt, x, z in [("建國三路", -120, -222), ("建國二路", 92, -258),
                      ("站東路", 140, -205), ("站西路", -62, -190),
                      ("中山一路", 30, -312), ("站前廣場", 18, -208),
                      ("西南商業大樓", -140, -190), ("東南旅館大樓", 158, -198)]:
        dr.text((X(x), Y(z)), txt, fill=(25, 25, 25), font=font)
    bad = [r for r in rows if r[0] < 0 and r[2] == "ground"]
    dr.rectangle([0, 0, W, 46], fill=(255, 255, 255, 220))
    dr.text((14, 8), f"高雄車站站前道路淨空俯視圖（灰=車道面 黃=中心線 "
            f"綠=淨空 紅=壓入車道） 地面侵入 {len(bad)} 處",
            fill=(15, 15, 15), font=font)
    img.save(path)
    print("png:", path)

if __name__ == "__main__":
    sys.exit(main())
