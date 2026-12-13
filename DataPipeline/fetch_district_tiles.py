#!/usr/bin/env python3
"""Expand map tiles from the 83/red-line corridors to whole districts.

Usage:
  python3 fetch_district_tiles.py --plan-only 新興 前金 鹽埕
  python3 fetch_district_tiles.py 新興區 前金區 鹽埕區 苓雅區 前鎮區

Design (see README.md "擴大到全高雄 38 區的作法"):
- A 500 m tile belongs to a district when the tile *centre* is inside the
  district polygon (districts.json outer member ways stitched back into
  rings; inner holes are not in districts.json and are ignored, so tile
  assignment is centre-based, geometry is never cut).
- Fetch blocks are the same 0.02-degree grid as fetch_tiles.py, fetched
  through common.overpass (raw gzip cache = resume, mirror rotation,
  backoff, at most 2 concurrent requests).
- Output is a *union merge* with the existing MapTiles: every previously
  emitted tile and feature is kept (asserted), new features are added by
  OSM id, and target-district tiles are emitted even when empty so that
  "district downloaded but empty" differs from "not downloaded".
  Features whose centroid falls outside (existing tiles + target tiles)
  are dropped and counted; they belong to a neighbouring district's
  pack by the centroid rule.
- manifest.json stays backward compatible (same top-level keys) and
  gains a cumulative "districts" section: per district status
  (complete/incomplete), tiles, feature/category counts, bytes,
  pack_sha256 (hash of the sorted per-tile sha256 list), fetch blocks,
  failures, OSM timestamps and fetch time. Each tile entry also gains
  district / in_district_selection / source / attribution / license /
  osm_timestamp_max. The manifest is authoritative for those fields;
  legacy corridor-only tile files that did not change are left
  byte-for-byte untouched and may lack the new in-file fields.
- Re-running the same districts resumes from raw_cache and only
  re-fetches blocks that previously failed. Exit code 1 if any fetch
  block failed (data is still emitted, district marked incomplete).
"""
import argparse
import hashlib
import json
import math
import os
import shutil
import sys
import time
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import (overpass, to_latlon, tile_index, tile_name, write_json,
                    sha256_file, now_taipei, PROJECT_ROOT, TILES_DIR,
                    TILE_SIZE_M, CORRIDOR_BUFFER_M, SOURCE, ATTRIBUTION,
                    LICENSE, RAW_CACHE)
from fetch_tiles import (block_query, convert_element, feature_centroid,
                         fetch_blocks_for_tiles, FETCH_BLOCK_DEG)

DISTRICTS_PATH = os.path.join(PROJECT_ROOT, "Assets", "StreamingAssets",
                              "Data", "districts.json")
WORKERS = 2  # polite cap for public Overpass, same as fetch_tiles.py


def stitch_rings(segments):
    """Join district outer member ways (unstitched in districts.json)
    into closed rings by matching endpoints."""
    segs = [list(s) for s in segments if len(s) >= 2]
    rings = []
    while segs:
        cur = segs.pop()
        changed = True
        while changed and not (len(cur) > 2 and cur[0] == cur[-1]):
            changed = False
            for i, s in enumerate(segs):
                if s[0] == cur[-1]:
                    cur += s[1:]
                elif s[-1] == cur[-1]:
                    cur += list(reversed(s[:-1]))
                elif s[-1] == cur[0]:
                    cur = s[:-1] + cur
                elif s[0] == cur[0]:
                    cur = list(reversed(s[1:])) + cur
                else:
                    continue
                segs.pop(i)
                changed = True
                break
        rings.append(cur)
    return rings


def point_in_rings(x, z, rings):
    """Even-odd ray casting over all outer rings of a district."""
    inside = False
    for ring in rings:
        n = len(ring)
        for i in range(n):
            x1, z1 = ring[i]
            x2, z2 = ring[(i + 1) % n]
            if (z1 > z) != (z2 > z):
                if x < x1 + (z - z1) * (x2 - x1) / (z2 - z1):
                    inside = not inside
    return inside


def load_districts():
    with open(DISTRICTS_PATH, encoding="utf-8") as f:
        data = json.load(f)
    districts = {}
    for d in data["districts"]:
        rings = stitch_rings(d["outer_rings_local_xz"])
        xs = [p[0] for r in rings for p in r]
        zs = [p[1] for r in rings for p in r]
        area_km2 = sum(
            abs(sum(r[i][0] * r[i + 1][1] - r[i + 1][0] * r[i][1]
                    for i in range(len(r) - 1))) / 2 / 1e6
            for r in rings)
        districts[d["name"]] = {
            "name": d["name"], "name_en": d.get("name_en"),
            "osm_relation_id": d.get("osm_relation_id"),
            "rings": rings,
            "bbox_xz": (min(xs), min(zs), max(xs), max(zs)),
            "area_km2": area_km2,
            "rings_closed": sum(1 for r in rings if r[0] == r[-1]),
            "rings_total": len(rings),
        }
    return districts


def district_tiles(dist):
    minx, minz, maxx, maxz = dist["bbox_xz"]
    tiles = set()
    for tx in range(math.floor(minx / TILE_SIZE_M),
                    math.floor(maxx / TILE_SIZE_M) + 1):
        for tz in range(math.floor(minz / TILE_SIZE_M),
                        math.floor(maxz / TILE_SIZE_M) + 1):
            cx, cz = (tx + 0.5) * TILE_SIZE_M, (tz + 0.5) * TILE_SIZE_M
            if point_in_rings(cx, cz, dist["rings"]):
                tiles.add((tx, tz))
    return tiles


def tile_district(tx, tz, districts):
    """District containing the tile centre, or None (sea / outside)."""
    cx, cz = (tx + 0.5) * TILE_SIZE_M, (tz + 0.5) * TILE_SIZE_M
    for name in sorted(districts):
        d = districts[name]
        minx, minz, maxx, maxz = d["bbox_xz"]
        if minx <= cx <= maxx and minz <= cz <= maxz and \
                point_in_rings(cx, cz, d["rings"]):
            return name
    return None


def block_key(blat, blon):
    return f"block_{blat}_{blon}"


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("districts", nargs="+",
                    help="district names, with or without the 區 suffix")
    ap.add_argument("--plan-only", action="store_true",
                    help="print tile/block plan, fetch and write nothing")
    ap.add_argument("--allow-anomalous-district", action="store_true",
                    help="allow districts whose OSM polygon is anomalously "
                         "huge (see below); default refuses")
    args = ap.parse_args()

    districts = load_districts()
    names = []
    for raw in args.districts:
        name = raw if raw in districts else raw + "區"
        if name not in districts:
            ap.error(f"unknown district: {raw}")
        if name not in names:
            names.append(name)

    # Cost guard: 旗津區's OSM polygon spans a ~618x1367 km bbox /
    # ~3566 km2 (huge sea area), which would select ~14k tiles and
    # ~856 fetch blocks. Refuse anomalous polygons until they are
    # clipped to land; no other Kaohsiung district is near these limits
    # (largest legitimate: 桃源區 ~984 km2, bbox ~39x55 km).
    if not args.allow_anomalous_district:
        for n in names:
            d = districts[n]
            minx, minz, maxx, maxz = d["bbox_xz"]
            if (maxx - minx) > 100_000 or (maxz - minz) > 100_000 \
                    or d["area_km2"] > 1500:
                print(f"REFUSED {n}: anomalous OSM polygon "
                      f"bbox {(maxx-minx)/1000:.0f}x{(maxz-minz)/1000:.0f} km, "
                      f"area {d['area_km2']:.0f} km2. Clip it to land "
                      f"first, or pass --allow-anomalous-district.")
                return 2

    manifest_path = os.path.join(TILES_DIR, "manifest.json")
    with open(manifest_path, encoding="utf-8") as f:
        prev_manifest = json.load(f)
    prev_tiles = {(t["x"], t["z"]): t for t in prev_manifest["tiles"]}
    prev_districts = prev_manifest.get("districts", {})

    target_by_district = {n: district_tiles(districts[n]) for n in names}
    target_tiles = set().union(*target_by_district.values())
    blocks = fetch_blocks_for_tiles(target_tiles)
    cached = [b for b in blocks if os.path.exists(
        os.path.join(RAW_CACHE, block_key(*b) + ".json.gz"))]

    print(f"districts={names}")
    for n in names:
        t = target_by_district[n]
        dblocks = fetch_blocks_for_tiles(t)
        dnew = [b for b in dblocks if not os.path.exists(
            os.path.join(RAW_CACHE, block_key(*b) + ".json.gz"))]
        print(f"  {n}: target_tiles={len(t)} "
              f"already_emitted={len(t & set(prev_tiles))} "
              f"new_tiles={len(t - set(prev_tiles))} "
              f"fetch_blocks={len(dblocks)} uncached_blocks={len(dnew)} "
              f"rings_closed={districts[n]['rings_closed']}/"
              f"{districts[n]['rings_total']}")
    print(f"union target_tiles={len(target_tiles)} "
          f"fetch_blocks={len(blocks)} cached={len(cached)} "
          f"to_fetch={len(blocks) - len(cached)} workers={WORKERS}")
    if args.plan_only:
        return 0

    # Back up the previous manifest (raw_cache is gitignored) for rollback.
    os.makedirs(RAW_CACHE, exist_ok=True)
    shutil.copyfile(manifest_path,
                    os.path.join(RAW_CACHE, "manifest_prev.json"))

    def fetch_one(item):
        idx, (blat, blon) = item
        key = block_key(blat, blon)
        south, west = blat * FETCH_BLOCK_DEG, blon * FETCH_BLOCK_DEG
        query = block_query(south, west, south + FETCH_BLOCK_DEG,
                            west + FETCH_BLOCK_DEG)
        if not os.path.exists(os.path.join(RAW_CACHE, key + ".json.gz")):
            time.sleep(idx % WORKERS)  # stagger uncached request starts
        try:
            data = overpass(query, key, start_offset=idx % 2, timeout=170)
            print(f"[{idx + 1}/{len(blocks)}] {key} ok "
                  f"elements={len(data['elements'])}", flush=True)
            return key, data, None
        except Exception as exc:
            print(f"[{idx + 1}/{len(blocks)}] {key} FAILED: {exc}",
                  flush=True)
            return key, None, str(exc)

    results, failures = {}, []
    with ThreadPoolExecutor(max_workers=WORKERS) as pool:
        for key, data, err in pool.map(fetch_one, enumerate(blocks)):
            if data is not None:
                results[key] = data
            else:
                failures.append({"block": key, "error": err})
    failed_keys = {f["block"] for f in failures}

    # Convert + de-dupe this run's features.
    new_features = {}
    block_osm_ts = {}
    for key, data in results.items():
        ts = data.get("osm3s", {}).get("timestamp_osm_base")
        if ts:
            block_osm_ts[key] = ts
        for el in data["elements"]:
            for feat in convert_element(el):
                new_features.setdefault(feat["id"], feat)

    # Load existing tiles; union merge must never lose a feature.
    emit_tiles = set(prev_tiles) | target_tiles
    by_tile = {t: {} for t in emit_tiles}
    prev_feature_ids = set()
    for (tx, tz), entry in prev_tiles.items():
        with open(os.path.join(TILES_DIR, entry["file"]),
                  encoding="utf-8") as f:
            tile = json.load(f)
        for feat in tile["features"]:
            by_tile[(tx, tz)][feat["id"]] = feat
            prev_feature_ids.add(feat["id"])

    added = already = dropped = 0
    for feat in new_features.values():
        cx, cz = feature_centroid(feat)
        t = tile_index(cx, cz)
        if t not in emit_tiles:
            dropped += 1
        elif feat["id"] in by_tile[t]:
            already += 1
        elif feat["id"] in prev_feature_ids:
            already += 1  # centroid tile differs; keep original placement
        else:
            by_tile[t][feat["id"]] = feat
            added += 1
    print(f"features this run: unique={len(new_features)} added={added} "
          f"already_present={already} dropped_outside_emit={dropped} "
          f"failed_blocks={len(failures)}", flush=True)

    cumulative_target = set()
    for info in prev_districts.values():
        cumulative_target |= {tuple(t) for t in info.get("tiles", [])}
    cumulative_target |= target_tiles

    manifest_tiles = []
    tile_entry = {}
    written = unchanged = 0
    for (tx, tz) in sorted(emit_tiles):
        feats = sorted(by_tile[(tx, tz)].values(), key=lambda f: f["id"])
        counts = Counter(f["category"] for f in feats)
        south_lat, west_lon = to_latlon(tx * TILE_SIZE_M, tz * TILE_SIZE_M)
        north_lat, east_lon = to_latlon((tx + 1) * TILE_SIZE_M,
                                        (tz + 1) * TILE_SIZE_M)
        bounds = {"south": round(south_lat, 6), "west": round(west_lon, 6),
                  "north": round(north_lat, 6), "east": round(east_lon, 6)}
        dist_name = tile_district(tx, tz, districts)
        in_corridor = bool(prev_tiles.get((tx, tz), {})
                           .get("in_corridor_selection"))
        path = os.path.join(TILES_DIR, tile_name(tx, tz))
        prev_entry = prev_tiles.get((tx, tz))
        prev_ids, prev_tile_meta = None, {}
        if prev_entry and os.path.exists(path):
            with open(path, encoding="utf-8") as f:
                prev_tile_obj = json.load(f)
            prev_ids = {f["id"] for f in prev_tile_obj["features"]}
            prev_tile_meta = prev_tile_obj.get("tile", {})
        features_changed = prev_ids != {f["id"] for f in feats}
        # Rewrite when features changed, when a target tile still lacks
        # district fields, or when in-file district flags went stale
        # (tile written by an earlier batch before its district ran).
        # Legacy corridor-only tiles that never changed stay untouched.
        meta_stale = "district" in prev_tile_meta and (
            prev_tile_meta.get("district") != dist_name or
            prev_tile_meta.get("in_district_selection")
            != ((tx, tz) in cumulative_target))
        if features_changed or meta_stale or (
                (tx, tz) in target_tiles
                and "district" not in prev_tile_meta):
            tile_obj = {
                "tile": {"x": tx, "z": tz, "size_m": TILE_SIZE_M,
                         "min_x": tx * TILE_SIZE_M,
                         "min_z": tz * TILE_SIZE_M,
                         "in_corridor_selection": in_corridor,
                         "in_district_selection":
                             (tx, tz) in cumulative_target,
                         "district": dist_name,
                         "bounds_latlon": bounds},
                "source": SOURCE,
                "attribution": "© OpenStreetMap contributors (ODbL)",
                "license": LICENSE,
                "feature_count": len(feats),
                "counts": dict(counts),
                "features": feats,
            }
            size = write_json(path, tile_obj, compact=True)
            written += 1
        else:
            size = os.path.getsize(path)
            unchanged += 1

        # Latest OSM base timestamp among fetch blocks covering this tile
        # (this run); fall back to the previous manifest value, then to
        # the corridor run's max timestamp for legacy tiles.
        tile_block_keys = [block_key(*b) for b in
                           fetch_blocks_for_tiles({(tx, tz)})]
        ts_candidates = [block_osm_ts[k] for k in tile_block_keys
                         if k in block_osm_ts]
        if ts_candidates:
            osm_ts = max(ts_candidates)
        elif prev_entry and prev_entry.get("osm_timestamp_max"):
            osm_ts = prev_entry["osm_timestamp_max"]
        else:
            osm_ts = prev_manifest["metadata"].get("osm_timestamp_max")

        entry = {
            "file": tile_name(tx, tz), "x": tx, "z": tz,
            "in_corridor_selection": in_corridor,
            "in_district_selection": (tx, tz) in cumulative_target,
            "district": dist_name,
            "bounds_latlon": bounds,
            "feature_count": len(feats), "counts": dict(counts),
            "bytes": size, "sha256": sha256_file(path),
            "source": SOURCE, "attribution": ATTRIBUTION,
            "license": LICENSE, "osm_timestamp_max": osm_ts,
        }
        manifest_tiles.append(entry)
        tile_entry[(tx, tz)] = entry

    final_ids = {fid for t in by_tile.values() for fid in t}
    assert prev_feature_ids <= final_ids, "union merge lost features!"
    assert set(prev_tiles) <= emit_tiles

    # Cumulative per-district section.
    districts_section = dict(prev_districts)
    for n in names:
        tiles = sorted(target_by_district[n])
        dblocks = [block_key(*b) for b in
                   fetch_blocks_for_tiles(target_by_district[n])]
        dfailures = [f for f in failures if f["block"] in dblocks]
        dts = [block_osm_ts[k] for k in dblocks if k in block_osm_ts]
        counts = Counter()
        for t in tiles:
            counts.update(tile_entry[t]["counts"])
        pack_hash = hashlib.sha256("\n".join(
            f"{tile_entry[t]['file']}:{tile_entry[t]['sha256']}"
            for t in tiles).encode("utf-8")).hexdigest()
        districts_section[n] = {
            "name": n, "name_en": districts[n]["name_en"],
            "osm_relation_id": districts[n]["osm_relation_id"],
            "status": "complete" if not dfailures else "incomplete",
            "tile_assignment": "tile centre inside district polygon "
                               "(outer rings only, holes ignored)",
            "tile_count": len(tiles),
            "empty_tile_count": sum(
                1 for t in tiles if tile_entry[t]["feature_count"] == 0),
            "tiles": [list(t) for t in tiles],
            "feature_count": sum(tile_entry[t]["feature_count"]
                                 for t in tiles),
            "counts": dict(counts),
            "bytes": sum(tile_entry[t]["bytes"] for t in tiles),
            "pack_sha256": pack_hash,
            "source": SOURCE, "attribution": ATTRIBUTION,
            "license": LICENSE,
            "fetched_at_taipei": now_taipei(),
            "osm_timestamp_min": min(dts) if dts else None,
            "osm_timestamp_max": max(dts) if dts else None,
            "fetch_blocks": dblocks,
            "fetch_blocks_failed": dfailures,
        }

    # Refresh pack totals for districts fetched in earlier batches too:
    # a later batch may have added features to their tiles, which would
    # otherwise leave counts/bytes/pack_sha256 stale in the manifest.
    for info in districts_section.values():
        tiles = sorted(tuple(t) for t in info["tiles"])
        counts = Counter()
        for t in tiles:
            counts.update(tile_entry[t]["counts"])
        info["tile_count"] = len(tiles)
        info["empty_tile_count"] = sum(
            1 for t in tiles if tile_entry[t]["feature_count"] == 0)
        info["feature_count"] = sum(tile_entry[t]["feature_count"]
                                    for t in tiles)
        info["counts"] = dict(counts)
        info["bytes"] = sum(tile_entry[t]["bytes"] for t in tiles)
        info["pack_sha256"] = hashlib.sha256("\n".join(
            f"{tile_entry[t]['file']}:{tile_entry[t]['sha256']}"
            for t in tiles).encode("utf-8")).hexdigest()

    total_counts = Counter()
    for e in manifest_tiles:
        total_counts.update(e["counts"])
    all_lat = [e["bounds_latlon"]["south"] for e in manifest_tiles] + \
              [e["bounds_latlon"]["north"] for e in manifest_tiles]
    all_lon = [e["bounds_latlon"]["west"] for e in manifest_tiles] + \
              [e["bounds_latlon"]["east"] for e in manifest_tiles]

    prev_meta = prev_manifest["metadata"]
    corridor_meta = prev_meta.get("corridor") or {
        "coverage": prev_meta.get("coverage"),
        "buffer_m": CORRIDOR_BUFFER_M,
        "selected_tile_count": prev_manifest.get("selected_tile_count"),
        "fetch_blocks": prev_meta.get("fetch_blocks"),
        "fetched_at_taipei": prev_meta.get("fetched_at_taipei"),
        "osm_timestamp_min": prev_meta.get("osm_timestamp_min"),
        "osm_timestamp_max": prev_meta.get("osm_timestamp_max"),
    }
    # Corridor fetch blocks are reproducible from its selected tiles.
    corridor_blocks = {block_key(*b) for b in fetch_blocks_for_tiles(
        {(t["x"], t["z"]) for t in prev_manifest["tiles"]
         if t["in_corridor_selection"]})}
    all_block_keys = sorted(
        set(prev_meta.get("fetch_block_keys", [])) | corridor_blocks |
        {block_key(*b) for b in blocks})
    complete = sorted(n for n, i in districts_section.items()
                      if i["status"] == "complete")
    incomplete = sorted(n for n, i in districts_section.items()
                        if i["status"] != "complete")
    osm_all = [t for t in (prev_meta.get("osm_timestamp_min"),
                           prev_meta.get("osm_timestamp_max"),
                           *block_osm_ts.values()) if t]
    metadata = {
        "source": SOURCE, "attribution": ATTRIBUTION, "license": LICENSE,
        "fetched_at_taipei": now_taipei(),
        "projection": prev_meta["projection"],
        "coverage": "bus 83 + MRT red corridors (600 m buffer) union "
                    f"whole-district tiles, complete districts: "
                    f"{', '.join(complete) or 'none'}"
                    + (f"; incomplete: {', '.join(incomplete)}"
                       if incomplete else ""),
        "corridor": corridor_meta,
        "districts_complete": complete,
        "districts_incomplete": incomplete,
        "osm_timestamp_min": min(osm_all) if osm_all else None,
        "osm_timestamp_max": max(osm_all) if osm_all else None,
        "fetch_blocks": len(all_block_keys),
        "fetch_block_keys": all_block_keys,
        "fetch_blocks_failed": [f for info in districts_section.values()
                                for f in info["fetch_blocks_failed"]],
        "features_dropped_outside_emit_area":
            prev_meta.get("features_dropped_outside_emit_area"),
        "last_district_run": {
            "districts": names, "at_taipei": now_taipei(),
            "fetch_blocks": len(blocks),
            "fetch_blocks_from_cache": len(cached),
            "fetch_blocks_failed": failures,
            "features_added": added,
            "features_dropped_outside_emit_area": dropped,
            "tile_files_written": written,
            "tile_files_unchanged": unchanged,
        },
        "generated_at_taipei": now_taipei(),
    }
    manifest = {
        "metadata": metadata,
        "tile_size_m": TILE_SIZE_M,
        "corridor_buffer_m": CORRIDOR_BUFFER_M,
        "selected_tile_count": prev_manifest["selected_tile_count"],
        "district_target_tile_count": len(cumulative_target),
        "emitted_tile_count": len(manifest_tiles),
        "total_feature_count": sum(total_counts.values()),
        "total_counts": dict(total_counts),
        "total_bytes": sum(e["bytes"] for e in manifest_tiles),
        "bounds_latlon": {"south": min(all_lat), "north": max(all_lat),
                          "west": min(all_lon), "east": max(all_lon)},
        "districts": districts_section,
        "tiles": manifest_tiles,
    }
    write_json(manifest_path, manifest)

    print(f"tiles emitted={len(manifest_tiles)} "
          f"(was {len(prev_tiles)}, written={written}, "
          f"unchanged={unchanged}) features="
          f"{manifest['total_feature_count']} "
          f"(was {prev_manifest['total_feature_count']}) "
          f"bytes={manifest['total_bytes']}")
    for n in names:
        i = districts_section[n]
        print(f"  {n}: status={i['status']} tiles={i['tile_count']} "
              f"(empty={i['empty_tile_count']}) "
              f"features={i['feature_count']} bytes={i['bytes']} "
              f"failed_blocks={len(i['fetch_blocks_failed'])}")
    if failures:
        print(f"WARNING failed blocks: {failures}")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
