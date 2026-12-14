#!/usr/bin/env python3
"""Fetch OSM map features along the bus-83 + MRT-red corridors and emit
500 m Unity tiles.

How it works
------------
1. Read route path polylines from Assets/StreamingAssets/Data/Routes/*.json
   (run fetch_routes.py first).
2. Select every 500 m tile whose square is within CORRIDOR_BUFFER_M
   (600 m) of a path point.
3. Group selected tiles into ~2.2 km fetch blocks (0.02 deg lat/lon grid)
   so Overpass gets far fewer, still-small requests. Each block query is
   cached under raw_cache/ and retried across public mirrors with backoff
   (see common.overpass). Two blocks are fetched concurrently, starting
   from different mirrors, to stay polite but not glacial.
4. Convert features to local metres, de-duplicate globally by OSM id,
   assign each feature to the tile containing its centroid (geometry may
   extend past the tile edge; Unity loads neighbouring tiles anyway),
   and write tile_{x}_{z}.json + manifest.json.

Feature categories: road, building, landuse, water, green, railway,
waterway, transit_node. Building height / road width carry an explicit
*_source flag: "osm" = tagged, "estimated" = derived, "unknown" = null.
"""
import json
import math
import os
import re
import sys
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import (overpass, to_local, to_latlon, tile_index, tile_name,
                    write_json, base_metadata, sha256_file, now_taipei,
                    ROUTES_DIR, TILES_DIR, TILE_SIZE_M, CORRIDOR_BUFFER_M)

FETCH_BLOCK_DEG = 0.02          # ~2.2 km N-S, ~2.1 km E-W at lat 22.6
EMIT_RING = 1                   # emit selected tiles plus one ring around them
WORKERS = 2

ROAD_WIDTH_DEFAULT = {  # metres, only when no width/lanes tag (estimated)
    "motorway": 22, "trunk": 18, "primary": 15, "secondary": 12,
    "tertiary": 10, "unclassified": 7, "residential": 7, "service": 5,
    "living_street": 6, "pedestrian": 6, "footway": 2, "path": 2,
    "cycleway": 2.5, "steps": 2, "track": 3, "motorway_link": 8,
    "trunk_link": 8, "primary_link": 8, "secondary_link": 7,
    "tertiary_link": 7,
}

TAG_WHITELIST = (
    "name", "name:en", "highway", "lanes", "oneway", "maxspeed", "surface",
    "bridge", "tunnel", "layer", "building", "building:levels",
    "building:colour", "roof:colour", "roof:shape", "height", "landuse",
    "natural", "leisure", "railway", "waterway", "public_transport",
    "station", "ref", "operator", "amenity", "shop", "tourism", "man_made",
    "addr:street", "addr:housenumber",
)


def block_query(south, west, north, east):
    b = f"({south:.5f},{west:.5f},{north:.5f},{east:.5f})"
    return f"""[out:json][timeout:110];
(
  way["highway"]{b};
  way["building"]{b};
  way["landuse"]{b};
  way["natural"~"^(water|wood|grassland|scrub|beach|coastline)$"]{b};
  way["leisure"~"^(park|pitch|garden|playground|stadium|sports_centre)$"]{b};
  way["railway"~"^(rail|subway|light_rail|tram|monorail|station)$"]{b};
  way["waterway"~"^(river|stream|canal|drain)$"]{b};
  way["amenity"~"^(school|hospital|university|college|parking|place_of_worship|marketplace)$"]{b};
  relation["landuse"]{b};
  relation["natural"="water"]{b};
  relation["leisure"~"^(park|pitch|garden|stadium)$"]{b};
  relation["building"]{b};
  node["railway"~"^(station|halt|tram_stop)$"]{b};
  node["highway"="bus_stop"]{b};
  node["public_transport"~"^(station|stop_position|platform)$"]{b};
);
out geom;
"""


def load_route_points():
    points = []
    for fname in ("bus_83.json", "mrt_red.json"):
        with open(os.path.join(ROUTES_DIR, fname), encoding="utf-8") as f:
            route = json.load(f)
        for direction in route["directions"].values():
            points.extend(tuple(p) for p in direction["path_local_xz"])
            points.extend((s["x"], s["z"]) for s in direction["stops"]
                          if s["x"] is not None)
    return points


def select_tiles(points):
    """Tiles whose square is within the corridor buffer of any point."""
    tiles = set()
    r = CORRIDOR_BUFFER_M
    for x, z in points:
        tx0, tz0 = tile_index(x - r, z - r)
        tx1, tz1 = tile_index(x + r, z + r)
        for tx in range(tx0, tx1 + 1):
            for tz in range(tz0, tz1 + 1):
                # distance from point to tile square
                dx = max(tx * TILE_SIZE_M - x, 0, x - (tx + 1) * TILE_SIZE_M)
                dz = max(tz * TILE_SIZE_M - z, 0, z - (tz + 1) * TILE_SIZE_M)
                if math.hypot(dx, dz) <= r:
                    tiles.add((tx, tz))
    return tiles


def fetch_blocks_for_tiles(tiles):
    """0.01-deg lat/lon blocks covering the selected tiles (+small margin)."""
    blocks = set()
    for tx, tz in tiles:
        for cx, cz in ((tx * TILE_SIZE_M, tz * TILE_SIZE_M),
                       ((tx + 1) * TILE_SIZE_M, tz * TILE_SIZE_M),
                       (tx * TILE_SIZE_M, (tz + 1) * TILE_SIZE_M),
                       ((tx + 1) * TILE_SIZE_M, (tz + 1) * TILE_SIZE_M)):
            lat, lon = to_latlon(cx, cz)
            blocks.add((math.floor(lat / FETCH_BLOCK_DEG),
                        math.floor(lon / FETCH_BLOCK_DEG)))
    return sorted(blocks)


def parse_number(value):
    if value is None:
        return None
    m = re.match(r"^\s*([\d.]+)", str(value))
    return float(m.group(1)) if m else None


def categorise(tags):
    if "building" in tags:
        return "building"
    if "highway" in tags and tags["highway"] != "bus_stop":
        return "road"
    if "railway" in tags and tags["railway"] in (
            "rail", "subway", "light_rail", "tram", "monorail"):
        return "railway"
    if tags.get("natural") == "water" or tags.get("landuse") in ("reservoir", "basin"):
        return "water"
    if "waterway" in tags:
        return "waterway"
    if tags.get("natural") in ("wood", "grassland", "scrub", "beach") or \
            tags.get("leisure") in ("park", "garden", "pitch", "playground",
                                    "stadium", "sports_centre") or \
            tags.get("landuse") in ("forest", "grass", "meadow", "recreation_ground",
                                    "village_green", "cemetery"):
        return "green"
    if "landuse" in tags or "amenity" in tags:
        return "landuse"
    if tags.get("natural") == "coastline":
        return "coastline"
    return "other"


def enrich(feature, tags):
    cat = feature["category"]
    if cat == "building":
        height = parse_number(tags.get("height"))
        levels = parse_number(tags.get("building:levels"))
        if height:
            feature["height_m"], feature["height_source"] = round(height, 1), "osm"
        elif levels:
            feature["height_m"] = round(levels * 3.2, 1)
            feature["height_source"] = "estimated_from_levels"
        else:
            feature["height_m"], feature["height_source"] = None, "unknown"
        feature["levels"] = levels
        # Unity still needs something to extrude; keep the guess separate
        # from the honest height_m so it can be restyled/replaced later.
        feature["suggested_height_m"] = feature["height_m"] or 9.0
    elif cat == "road":
        width = parse_number(tags.get("width"))
        lanes = parse_number(tags.get("lanes"))
        if width:
            feature["width_m"], feature["width_source"] = width, "osm"
        elif lanes:
            feature["width_m"] = round(lanes * 3.5, 1)
            feature["width_source"] = "estimated_from_lanes"
        else:
            feature["width_m"] = ROAD_WIDTH_DEFAULT.get(tags.get("highway"), 6)
            feature["width_source"] = "estimated_from_class"
    return feature


def stitch_relation_rings(segments):
    """Join relation outer member ways into closed rings by endpoint.

    Member ways are open segments, not polygons; emitting them raw made
    the client fill the land enclosed by each segment's chord (Love River
    flooding blocks west of Kaohsiung Station, fixed client-side in v38).
    Segments that cannot close (clipped by the fetch bbox) are dropped.
    """
    def meet(a, b):
        return abs(a[0] - b[0]) < 1 and abs(a[1] - b[1]) < 1
    pool = [list(seg) for seg in segments if len(seg) >= 2]
    out = []
    while pool:
        cur = pool.pop(0)
        changed = True
        while changed and not meet(cur[0], cur[-1]):
            changed = False
            for i, seg in enumerate(pool):
                if meet(cur[-1], seg[0]):
                    cur += seg[1:]
                elif meet(cur[-1], seg[-1]):
                    cur += list(reversed(seg))[1:]
                elif meet(cur[0], seg[-1]):
                    cur = seg[:-1] + cur
                elif meet(cur[0], seg[0]):
                    cur = list(reversed(seg))[:-1] + cur
                else:
                    continue
                pool.pop(i)
                changed = True
                break
        if len(cur) >= 4 and meet(cur[0], cur[-1]):
            out.append(cur)
    return out


def convert_element(el):
    """OSM element (out geom) -> list of Unity features (relations fan out)."""
    tags = el.get("tags", {})
    keep = {k: tags[k] for k in TAG_WHITELIST if k in tags}
    out = []
    if el["type"] == "node":
        x, z = to_local(el["lat"], el["lon"])
        out.append({"id": f"node/{el['id']}", "category": "transit_node",
                    "tags": keep, "point": [x, z]})
    elif el["type"] == "way":
        geom = el.get("geometry") or []
        if len(geom) < 2:
            return out
        pts = [list(to_local(p["lat"], p["lon"])) for p in geom]
        closed = len(pts) > 2 and pts[0] == pts[-1]
        feat = {"id": f"way/{el['id']}", "category": categorise(tags),
                "tags": keep, "points": pts, "closed": closed}
        out.append(enrich(feat, tags))
    elif el["type"] == "relation":
        rings = []
        for m in el.get("members", []):
            if m.get("type") == "way" and m.get("role") in ("outer", "") \
                    and m.get("geometry"):
                rings.append([list(to_local(p["lat"], p["lon"]))
                              for p in m["geometry"]])
        rings = stitch_relation_rings(rings)
        if not rings:
            return out
        feat = {"id": f"relation/{el['id']}", "category": categorise(tags),
                "tags": keep, "rings": rings, "closed": True}
        out.append(enrich(feat, tags))
    return out


def feature_centroid(feat):
    if "point" in feat:
        return feat["point"]
    pts = feat.get("points") or [p for ring in feat.get("rings", []) for p in ring]
    return (sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts))


def main():
    # Safety: this script deletes every tile file and re-emits corridor
    # tiles only. Once fetch_district_tiles.py has expanded coverage,
    # re-running it would silently destroy the district tiles.
    manifest_path = os.path.join(TILES_DIR, "manifest.json")
    if os.path.exists(manifest_path) and \
            "--force-corridor-only" not in sys.argv:
        with open(manifest_path, encoding="utf-8") as f:
            if json.load(f).get("districts"):
                sys.exit("manifest.json already contains district packs; "
                         "fetch_tiles.py would delete them. Use "
                         "fetch_district_tiles.py, or pass "
                         "--force-corridor-only to rebuild corridor-only.")
    points = load_route_points()
    tiles = select_tiles(points)
    blocks = fetch_blocks_for_tiles(tiles)
    print(f"route points={len(points)} selected_tiles={len(tiles)} "
          f"fetch_blocks={len(blocks)} buffer={CORRIDOR_BUFFER_M}m", flush=True)

    def fetch_one(args):
        idx, (blat, blon) = args
        south, west = blat * FETCH_BLOCK_DEG, blon * FETCH_BLOCK_DEG
        query = block_query(south, west, south + FETCH_BLOCK_DEG,
                            west + FETCH_BLOCK_DEG)
        key = f"block_{blat}_{blon}"
        try:
            data = overpass(query, key, start_offset=idx % 2, timeout=170)
            print(f"[{idx + 1}/{len(blocks)}] {key} ok "
                  f"elements={len(data['elements'])}", flush=True)
            return key, data, None
        except Exception as exc:
            print(f"[{idx + 1}/{len(blocks)}] {key} FAILED: {exc}", flush=True)
            return key, None, str(exc)

    results, failures = [], []
    with ThreadPoolExecutor(max_workers=WORKERS) as pool:
        for key, data, err in pool.map(fetch_one, enumerate(blocks)):
            if data is not None:
                results.append((key, data))
            else:
                failures.append({"block": key, "error": err})

    # Convert + global de-dupe by OSM id (blocks overlap at edges).
    features = {}
    osm_timestamps = []
    for _key, data in results:
        ts = data.get("osm3s", {}).get("timestamp_osm_base")
        if ts:
            osm_timestamps.append(ts)
        for el in data["elements"]:
            for feat in convert_element(el):
                features.setdefault(feat["id"], feat)
    print(f"unique features={len(features)} failed_blocks={len(failures)}",
          flush=True)

    # Assign to centroid tile; only emit selected tiles, but a feature
    # whose centroid falls in an unselected neighbour tile is still kept
    # in that tile file (marked in manifest) rather than dropped, so
    # roads/buildings crossing the corridor edge do not vanish.
    emit_tiles = set()
    for tx, tz in tiles:
        for dx in range(-EMIT_RING, EMIT_RING + 1):
            for dz in range(-EMIT_RING, EMIT_RING + 1):
                emit_tiles.add((tx + dx, tz + dz))
    by_tile = defaultdict(list)
    dropped_outside = 0
    for feat in features.values():
        cx, cz = feature_centroid(feat)
        t = tile_index(cx, cz)
        if t in emit_tiles:
            by_tile[t].append(feat)
        else:
            dropped_outside += 1
    print(f"emit_tiles={len(emit_tiles)} dropped_outside_emit_area={dropped_outside}",
          flush=True)

    os.makedirs(TILES_DIR, exist_ok=True)
    # Remove stale tile files from previous runs of this pipeline.
    for name in os.listdir(TILES_DIR):
        if re.match(r"tile_-?\d+_-?\d+\.json$", name):
            os.remove(os.path.join(TILES_DIR, name))

    manifest_tiles = []
    total_counts = Counter()
    for (tx, tz) in sorted(by_tile):
        feats = sorted(by_tile[(tx, tz)], key=lambda f: f["id"])
        counts = Counter(f["category"] for f in feats)
        total_counts.update(counts)
        south_lat, west_lon = to_latlon(tx * TILE_SIZE_M, tz * TILE_SIZE_M)
        north_lat, east_lon = to_latlon((tx + 1) * TILE_SIZE_M,
                                        (tz + 1) * TILE_SIZE_M)
        tile_obj = {
            "tile": {"x": tx, "z": tz, "size_m": TILE_SIZE_M,
                     "min_x": tx * TILE_SIZE_M, "min_z": tz * TILE_SIZE_M,
                     "in_corridor_selection": (tx, tz) in tiles,
                     "bounds_latlon": {"south": round(south_lat, 6),
                                       "west": round(west_lon, 6),
                                       "north": round(north_lat, 6),
                                       "east": round(east_lon, 6)}},
            "attribution": "© OpenStreetMap contributors (ODbL)",
            "feature_count": len(feats),
            "counts": dict(counts),
            "features": feats,
        }
        path = os.path.join(TILES_DIR, tile_name(tx, tz))
        size = write_json(path, tile_obj, compact=True)
        manifest_tiles.append({
            "file": tile_name(tx, tz), "x": tx, "z": tz,
            "in_corridor_selection": (tx, tz) in tiles,
            "bounds_latlon": tile_obj["tile"]["bounds_latlon"],
            "feature_count": len(feats), "counts": dict(counts),
            "bytes": size, "sha256": sha256_file(path),
        })

    all_lat = [t["bounds_latlon"]["south"] for t in manifest_tiles] + \
              [t["bounds_latlon"]["north"] for t in manifest_tiles]
    all_lon = [t["bounds_latlon"]["west"] for t in manifest_tiles] + \
              [t["bounds_latlon"]["east"] for t in manifest_tiles]
    manifest = {
        "metadata": base_metadata({
            "coverage": "bus 83 corridor + Kaohsiung MRT red line corridor, "
                        f"{CORRIDOR_BUFFER_M} m buffer around route paths, "
                        f"{TILE_SIZE_M} m tiles",
            "osm_timestamp_min": min(osm_timestamps) if osm_timestamps else None,
            "osm_timestamp_max": max(osm_timestamps) if osm_timestamps else None,
            "fetch_blocks": len(blocks),
            "fetch_blocks_failed": failures,
            "features_dropped_outside_emit_area": dropped_outside,
            "generated_at_taipei": now_taipei(),
        }),
        "tile_size_m": TILE_SIZE_M,
        "corridor_buffer_m": CORRIDOR_BUFFER_M,
        "selected_tile_count": len(tiles),
        "emitted_tile_count": len(manifest_tiles),
        "total_feature_count": sum(total_counts.values()),
        "total_counts": dict(total_counts),
        "bounds_latlon": {"south": min(all_lat), "north": max(all_lat),
                          "west": min(all_lon), "east": max(all_lon)},
        "tiles": manifest_tiles,
    }
    mpath = os.path.join(TILES_DIR, "manifest.json")
    write_json(mpath, manifest)
    print(f"tiles emitted={len(manifest_tiles)} (selected={len(tiles)}) "
          f"features={manifest['total_feature_count']} {dict(total_counts)}")
    print(f"manifest: {mpath}")
    if failures:
        print(f"WARNING failed blocks: {failures}")


if __name__ == "__main__":
    main()
