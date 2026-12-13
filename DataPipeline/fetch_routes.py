#!/usr/bin/env python3
"""Fetch bus 83 + Kaohsiung MRT red line route relations from OSM.

Relations verified by search on 2026-12-13:
  bus 83 outbound  rel 3666843  中崙四路 -> 高雄車站(中山路), 46 stop nodes
  bus 83 return    rel 4767931  高雄車站(中山路) -> 中崙四路
  MRT red S->N     rel 4174828  小港 -> 岡山車站
  MRT red N->S     rel 6825396  岡山車站 -> 小港 (OSM 'from' tag still says 南岡山)

Stop-node tags are stripped when a relation query ends with `out skel`,
so stop tags are fetched in a second small Overpass query by node id.
Outputs (Assets/StreamingAssets/Data/Routes/):
  bus_83.json, mrt_red.json
Each direction: ordered stops (name, lat/lon, local x/z, OSM ids) and a
stitched path polyline in local metres for guidance / corridor tiling.
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import overpass, to_local, write_json, base_metadata, ROUTES_DIR

RELATIONS = {
    "bus83_outbound": 3666843,
    "bus83_return": 4767931,
    "mrt_red_south_to_north": 4174828,
    "mrt_red_north_to_south": 6825396,
}

# Canonical red-line station codes in south->north order (public station
# sequence). Used only to label stations; names/coords come from OSM.
# If OSM stop order/count disagrees, the mismatch is reported, not hidden.
MRT_RED_CODES = ["R3", "R4", "R4A", "R5", "R6", "R7", "R8", "R9", "R10",
                 "R11", "R12", "R13", "R14", "R15", "R16", "R17", "R18",
                 "R19", "R20", "R21", "R22", "R22A", "R23", "R24", "RK1"]


def relation_query(rel_id):
    return f"""[out:json][timeout:55];
rel({rel_id})->.r;
(
  .r;
  node(r.r);
  way(r.r);
);
out body;
>;
out skel qt;
"""


def fetch_relation(key, rel_id):
    data = overpass(relation_query(rel_id), f"route_{key}_{rel_id}")
    rel = next(e for e in data["elements"] if e["type"] == "relation")
    nodes = {e["id"]: e for e in data["elements"] if e["type"] == "node"}
    ways = {e["id"]: e for e in data["elements"] if e["type"] == "way"}
    stop_ids = [m["ref"] for m in rel["members"]
                if m["type"] == "node" and "stop" in m.get("role", "")]
    platform_ids = [m["ref"] for m in rel["members"]
                    if m["type"] == "node" and "platform" in m.get("role", "")]
    # If a relation uses platform roles only, fall back to those.
    if not stop_ids:
        stop_ids = platform_ids
    way_ids = [m["ref"] for m in rel["members"] if m["type"] == "way"]
    return data, rel, nodes, ways, stop_ids, way_ids


def fetch_stop_tags(key, stop_ids):
    ids = ",".join(str(i) for i in stop_ids)
    query = f"[out:json][timeout:55];\nnode(id:{ids});\nout body;\n"
    data = overpass(query, f"route_{key}_stoptags")
    return {e["id"]: e for e in data["elements"] if e["type"] == "node"}


def stitch_path(way_ids, ways, nodes):
    """Join member ways end-to-end (reversing as needed) into one polyline.

    Returns (points_latlon, gaps) where gaps counts joins that did not
    connect within 30 m (kept as a straight jump, flagged in metadata).
    """
    segments = []
    for wid in way_ids:
        w = ways.get(wid)
        if not w:
            continue
        pts = [(nodes[n]["lat"], nodes[n]["lon"]) for n in w.get("nodes", [])
               if n in nodes]
        if len(pts) >= 2:
            segments.append(pts)
    if not segments:
        return [], 0

    def dist_m(a, b):
        ax, az = to_local(*a)
        bx, bz = to_local(*b)
        return math.hypot(ax - bx, az - bz)

    path = list(segments.pop(0))
    gaps = 0
    while segments:
        # Greedy nearest-end join; route ways are near-sequential in OSM,
        # so this normally consumes them in order.
        best = None
        for i, seg in enumerate(segments):
            for rev in (False, True):
                head = seg[-1] if rev else seg[0]
                d = dist_m(path[-1], head)
                if best is None or d < best[0]:
                    best = (d, i, rev)
        d, i, rev = best
        seg = segments.pop(i)
        if rev:
            seg = seg[::-1]
        if d > 30:
            gaps += 1
        if d < 1.0:
            seg = seg[1:]
        path.extend(seg)
    return path, gaps


def build_direction(key, rel_id):
    data, rel, nodes, ways, stop_ids, way_ids = fetch_relation(key, rel_id)
    tagged = fetch_stop_tags(key, stop_ids)
    stops = []
    for seq, nid in enumerate(stop_ids, 1):
        node = tagged.get(nid) or nodes.get(nid, {})
        tags = node.get("tags", {})
        lat, lon = node.get("lat"), node.get("lon")
        x, z = to_local(lat, lon) if lat is not None else (None, None)
        stops.append({
            "seq": seq,
            "name": tags.get("name"),
            "name_en": tags.get("name:en"),
            "lat": lat,
            "lon": lon,
            "x": x,
            "z": z,
            "osm_node_id": nid,
            "osm_ref": tags.get("ref"),
            "coordinate_quality": "osm_node" if lat is not None else "missing",
            "tags": {k: tags[k] for k in
                     ("highway", "public_transport", "railway", "station",
                      "bus", "shelter", "bench") if k in tags},
        })
    path, gaps = stitch_path(way_ids, ways, nodes)
    path_local = [list(to_local(lat, lon)) for lat, lon in path]
    length_m = sum(math.hypot(b[0] - a[0], b[1] - a[1])
                   for a, b in zip(path_local, path_local[1:]))
    return {
        "osm_relation_id": rel_id,
        "osm_name": rel["tags"].get("name"),
        "from": rel["tags"].get("from"),
        "to": rel["tags"].get("to"),
        "operator": rel["tags"].get("operator"),
        "osm_timestamp": data.get("osm3s", {}).get("timestamp_osm_base"),
        "stop_count": len(stops),
        "stops": stops,
        "path_point_count": len(path_local),
        "path_length_m": round(length_m),
        "path_join_gaps_over_30m": gaps,
        "path_local_xz": path_local,
    }


def main():
    dirs = {key: build_direction(key, rid) for key, rid in RELATIONS.items()}
    for key, d in dirs.items():
        names = [s["name"] for s in d["stops"]]
        print(f"{key}: rel {d['osm_relation_id']} {d['osm_name']} "
              f"stops={d['stop_count']} path_pts={d['path_point_count']} "
              f"len={d['path_length_m']}m gaps={d['path_join_gaps_over_30m']}")
        print("   ", " -> ".join(str(n) for n in names))

    out_names = {s["name"] for s in dirs["bus83_outbound"]["stops"]}
    ret_names = {s["name"] for s in dirs["bus83_return"]["stops"]}
    bus = {
        "route_id": "bus_83",
        "name": "83 一心自強幹線",
        "mode": "bus",
        "metadata": base_metadata({
            "expected": {"outbound_stops": 46, "return_stops": 45,
                         "outbound_only": ["中崙一路", "中崙二路一", "高雄中學"],
                         "return_only": ["七賢二路", "自立路口"],
                         "user_confirmed_stop_name": "鳳甲二街"},
            "checks": {
                "outbound_count_ok": dirs["bus83_outbound"]["stop_count"] == 46,
                "return_count_ok": dirs["bus83_return"]["stop_count"] == 45,
                "outbound_only_in_osm": sorted(out_names - ret_names),
                "return_only_in_osm": sorted(ret_names - out_names),
                "fengjia_2nd_street_present": any(
                    s["name"] and "鳳甲" in s["name"]
                    for d in (dirs["bus83_outbound"], dirs["bus83_return"])
                    for s in d["stops"]),
            },
        }),
        "directions": {
            "outbound": {"label": "去程 中崙四路 -> 高雄車站", **dirs["bus83_outbound"]},
            "return": {"label": "返程 高雄車站 -> 中崙四路", **dirs["bus83_return"]},
        },
    }
    # Station codes by order for the red line (south->north canonical).
    sn = dirs["mrt_red_south_to_north"]
    codes_ok = sn["stop_count"] == len(MRT_RED_CODES)
    if codes_ok:
        for stop, code in zip(sn["stops"], MRT_RED_CODES):
            stop["station_code"] = code
        code_by_name = {s["name"]: s["station_code"] for s in sn["stops"]}
        for stop in dirs["mrt_red_north_to_south"]["stops"]:
            stop["station_code"] = code_by_name.get(stop["name"])
    mrt = {
        "route_id": "mrt_red",
        "name": "高雄捷運紅線",
        "mode": "mrt",
        "metadata": base_metadata({
            "expected": {"stations": 25, "range": "R3 小港 – RK1 岡山車站"},
            "checks": {
                "south_to_north_count": sn["stop_count"],
                "north_to_south_count": dirs["mrt_red_north_to_south"]["stop_count"],
                "station_codes_assigned_by_canonical_order": codes_ok,
                "station_code_osm_ref_matches": sum(
                    1 for s in sn["stops"] if s["osm_ref"] == s.get("station_code")),
                "note": "station_code by canonical public sequence order; 20/25 also "
                        "match the OSM node ref tag directly, 5 nodes carry no ref. "
                        "Names/coords are OSM (R16 左營, R19 楠梓科技園區).",
            },
        }),
        "directions": {
            "south_to_north": {"label": "小港 -> 岡山車站", **sn},
            "north_to_south": {"label": "岡山車站 -> 小港",
                               **dirs["mrt_red_north_to_south"]},
        },
    }
    for fname, obj in (("bus_83.json", bus), ("mrt_red.json", mrt)):
        path = os.path.join(ROUTES_DIR, fname)
        size = write_json(path, obj)
        print(f"wrote {path} ({size} bytes)")
    print(json.dumps(bus["metadata"]["checks"], ensure_ascii=False))
    print(json.dumps(mrt["metadata"]["checks"], ensure_ascii=False))


if __name__ == "__main__":
    main()
