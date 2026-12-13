#!/usr/bin/env python3
"""Sanity-check generated route + tile JSON. Exit 1 on hard failures.

Tile checks cover the corridor tiles and any whole-district expansion
(fetch_district_tiles.py): manifest/file feature counts and category
counts, per-tile bytes + sha256, source/license/timestamp fields, no
duplicate feature ids, no orphan tile files, and per-district pack
totals (tiles/features/bytes/pack_sha256/status) in manifest["districts"].
"""
import hashlib
import json
import os
import re
import sys
from collections import Counter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import ROUTES_DIR, TILES_DIR, sha256_file

failures, warnings = [], []


def check(cond, msg):
    print(("OK   " if cond else "FAIL ") + msg)
    if not cond:
        failures.append(msg)


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


bus = load(os.path.join(ROUTES_DIR, "bus_83.json"))
out = bus["directions"]["outbound"]["stops"]
ret = bus["directions"]["return"]["stops"]
check(len(out) == 46, f"bus83 outbound stops = {len(out)} (expect 46)")
check(len(ret) == 45, f"bus83 return stops = {len(ret)} (expect 45)")
check(all(s["name"] and s["lat"] for s in out + ret),
      "bus83 every stop has OSM name + coords")
out_names = {s["name"] for s in out}
ret_names = {s["name"] for s in ret}
print("     outbound-only:", sorted(out_names - ret_names))
print("     return-only:  ", sorted(ret_names - out_names))
for name in ("中崙一路", "中崙二路一", "高雄中學"):
    if name not in out_names - ret_names:
        warnings.append(f"expected outbound-only stop {name} not confirmed by OSM names")
for name in ("七賢二路", "自立路口"):
    if name not in ret_names - out_names:
        warnings.append(f"expected return-only stop {name} not confirmed by OSM names")
check(any("鳳甲二街" == s["name"] for s in out + ret),
      "bus83 stop 鳳甲二街 present with exact name")

mrt = load(os.path.join(ROUTES_DIR, "mrt_red.json"))
sn = mrt["directions"]["south_to_north"]["stops"]
ns = mrt["directions"]["north_to_south"]["stops"]
check(len(sn) == 25, f"mrt red S->N stations = {len(sn)} (expect 25)")
check(len(ns) == 25, f"mrt red N->S stations = {len(ns)} (expect 25)")
check(all(s["name"] and s["lat"] for s in sn + ns),
      "mrt red every station has OSM name + coords")
print("     S->N:", " -> ".join(f"{s.get('station_code','?')}{s['name']}" for s in sn))

manifest_path = os.path.join(TILES_DIR, "manifest.json")
if os.path.exists(manifest_path):
    man = load(manifest_path)
    check(man["metadata"]["fetch_blocks_failed"] == [],
          f"tile fetch blocks failed = {man['metadata']['fetch_blocks_failed']}")
    seen_ids, tile_features = set(), 0
    dup = 0
    total_counts = Counter()
    bad_tiles = []
    for t in man["tiles"]:
        path = os.path.join(TILES_DIR, t["file"])
        if not os.path.exists(path):
            bad_tiles.append(f"{t['file']}: missing")
            continue
        tile = load(path)
        tile_features += tile["feature_count"]
        counts = Counter(f["category"] for f in tile["features"])
        total_counts.update(counts)
        if tile["feature_count"] != len(tile["features"]) or \
                tile["feature_count"] != t["feature_count"] or \
                dict(counts) != t["counts"] or \
                tile.get("counts") != t["counts"]:
            bad_tiles.append(f"{t['file']}: count mismatch")
        if os.path.getsize(path) != t["bytes"] or \
                sha256_file(path) != t["sha256"]:
            bad_tiles.append(f"{t['file']}: bytes/sha256 mismatch")
        if "districts" in man and not (
                t.get("source") and t.get("attribution")
                and t.get("license") and t.get("osm_timestamp_max")):
            bad_tiles.append(f"{t['file']}: missing source/license/timestamp")
        for feat in tile["features"]:
            if feat["id"] in seen_ids:
                dup += 1
            seen_ids.add(feat["id"])
    check(tile_features == man["total_feature_count"],
          f"manifest total {man['total_feature_count']} == sum tiles {tile_features}")
    check(dict(total_counts) == man["total_counts"],
          f"manifest total_counts == sum tile counts {dict(total_counts)}")
    check(dup == 0, f"duplicate feature ids across tiles = {dup}")
    check(not bad_tiles,
          f"tile files match manifest (counts/bytes/sha256/meta): "
          f"{bad_tiles[:5]}{'...' if len(bad_tiles) > 5 else ''}")
    check(man["emitted_tile_count"] == len(man["tiles"]),
          f"emitted_tile_count {man['emitted_tile_count']} == "
          f"manifest tiles {len(man['tiles'])}")
    on_disk = {n for n in os.listdir(TILES_DIR)
               if re.match(r"tile_-?\d+_-?\d+\.json$", n)}
    orphans = sorted(on_disk - {t["file"] for t in man["tiles"]})
    check(not orphans, f"orphan tile files not in manifest = {orphans[:5]}")
    print(f"     tiles={man['emitted_tile_count']} selected={man['selected_tile_count']} "
          f"features={man['total_feature_count']} counts={man['total_counts']}")
    print(f"     bounds={man['bounds_latlon']}")

    # Whole-district expansion packs (fetch_district_tiles.py).
    by_coord = {(t["x"], t["z"]): t for t in man["tiles"]}
    for name, info in sorted(man.get("districts", {}).items()):
        tiles = [tuple(t) for t in info["tiles"]]
        missing = [t for t in tiles if t not in by_coord]
        counts = Counter()
        for t in tiles:
            if t in by_coord:
                counts.update(by_coord[t]["counts"])
        pack_hash = hashlib.sha256("\n".join(
            f"{by_coord[t]['file']}:{by_coord[t]['sha256']}"
            for t in sorted(tiles) if t in by_coord
        ).encode("utf-8")).hexdigest()
        ok = (not missing
              and info["tile_count"] == len(tiles)
              and info["feature_count"] == sum(
                  by_coord[t]["feature_count"] for t in tiles
                  if t in by_coord)
              and info["counts"] == dict(counts)
              and info["bytes"] == sum(by_coord[t]["bytes"] for t in tiles
                                       if t in by_coord)
              and info["pack_sha256"] == pack_hash
              and all(by_coord[t].get("district") == name
                      and by_coord[t].get("in_district_selection")
                      for t in tiles if t in by_coord))
        check(ok, f"district {name}: pack totals/sha256/assignment "
                  f"(tiles={info['tile_count']} "
                  f"features={info['feature_count']} "
                  f"bytes={info['bytes']} status={info['status']})")
        check(info["status"] == "complete"
              and info["fetch_blocks_failed"] == [],
              f"district {name}: complete, failed blocks = "
              f"{info['fetch_blocks_failed']}")
else:
    warnings.append("MapTiles/manifest.json not generated yet")

for w in warnings:
    print("WARN " + w)
print(f"\n{len(failures)} failures, {len(warnings)} warnings")
sys.exit(1 if failures else 0)
