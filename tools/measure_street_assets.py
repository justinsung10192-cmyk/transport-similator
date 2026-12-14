#!/usr/bin/env python3
"""量測街景資產（樹/路燈/停放車/招牌）最壞載入窗口實例數（v49）。

依 TileMeshBuilder / ShopSignBuilder 的生成規則，以現行 MapTiles
道路長度估計每 tile 實例數（間距與雜湊保留率取期望值、上限截斷），
再取半徑 r 窗口 (2r+1)^2 分塊的最壞總和。估計值非實測生成數：
實際值受雜湊相位、路段切分與幾何條件影響。資料擴區後須重跑，
更新 BuildingTemplateLibrary.WorstCaseStreetAssets，不得沿用舊值。
"""
import glob
import json
import math
import re

TILES = "Assets/StreamingAssets/Data/MapTiles/tile_*.json"


def per_tile():
    tiles = {}
    for fn in glob.glob(TILES):
        m = re.search(r"tile_(-?\d+)_(-?\d+)", fn)
        if not m:
            continue
        key = (int(m.group(1)), int(m.group(2)))
        with open(fn) as fh:
            data = json.load(fh)
        tree_len = lamp_len = park_len = 0.0
        signs = 0
        for f in data["features"]:
            cat = f["category"]
            tags = f.get("tags") or {}
            pts = f.get("points") or []
            if cat == "road" and len(pts) > 1:
                length = sum(
                    math.hypot(pts[i + 1][0] - pts[i][0],
                               pts[i + 1][1] - pts[i][1])
                    for i in range(len(pts) - 1))
                hw = tags.get("highway", "")
                width = f.get("width_m") or 0
                wide_minor = hw in ("residential", "unclassified") \
                    and width >= 7
                tree_road = hw in ("primary", "secondary", "tertiary") \
                    or wide_minor
                if (tree_road or hw == "trunk") \
                        and (width >= 8 or wide_minor):
                    if tree_road:
                        tree_len += length
                    lamp_len += length
                is_major = hw in ("primary", "secondary", "tertiary",
                                  "trunk")
                if (is_major or wide_minor) and width >= 9:
                    park_len += length
            elif cat == "building":
                name = tags.get("name") or ""
                if len(name) >= 2:
                    signs += 1
        tiles[key] = {
            # 樹：22m 間距雙側、雜湊保留 82%、上限 120/tile
            "trees": min(120, tree_len / 22 * 2 * 0.82),
            # 路燈：30m 間距單側交錯、保留 92%、上限 80/tile
            "lamps": min(80, lamp_len / 30 * 0.92),
            # 停放：26m 間距、保留 55%、上限 90/tile
            "parked": min(90, park_len / 26 * 0.55),
            # 招牌：具名建築近似候選、上限 42/tile（商業優先未細分）
            "signs": min(42, signs),
        }
    return tiles


def worst_windows(tiles):
    keys = ("trees", "lamps", "parked", "signs")
    for r in (1, 2, 3, 4):
        worst = {k: 0.0 for k in keys}
        for (x, z) in tiles:
            total = {k: 0.0 for k in keys}
            for dx in range(-r, r + 1):
                for dz in range(-r, r + 1):
                    t = tiles.get((x + dx, z + dz))
                    if t:
                        for k in keys:
                            total[k] += t[k]
            for k in keys:
                worst[k] = max(worst[k], total[k])
        print("r%d" % r, {k: round(v) for k, v in worst.items()})


if __name__ == "__main__":
    tiles = per_tile()
    print("tiles", len(tiles))
    worst_windows(tiles)
