#!/usr/bin/env python3
"""Fetch Kaohsiung's 38 district (admin_level=7 in Taiwan OSM tagging) boundaries from OSM.

This is the design step for full-Kaohsiung coverage: district polygons
decide which 500 m tiles belong to which Addressables / pre-download
pack. Output: Assets/StreamingAssets/Data/districts.json with each
district's name, OSM relation id, bbox and outer rings in local metres.
Tiles themselves are NOT fetched for all districts by this script;
fetch_tiles.py currently covers the bus-83 + MRT-red corridors only.
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import overpass, to_local, write_json, base_metadata, PROJECT_ROOT

# Kaohsiung City relation 2127079 (admin_level=4); Taiwan districts
# (區) are admin_level=7 in OSM, villages (里) are admin_level=9.
QUERY = """[out:json][timeout:110];
rel(2127079);
map_to_area->.city;
relation(area.city)["admin_level"="7"]["boundary"="administrative"];
out geom;
"""


def main():
    data = overpass(QUERY, "kaohsiung_districts_admin7", timeout=140)
    districts = []
    for el in data["elements"]:
        if el["type"] != "relation":
            continue
        tags = el.get("tags", {})
        rings, lats, lons = [], [], []
        for m in el.get("members", []):
            if m.get("type") == "way" and m.get("role") in ("outer", "") \
                    and m.get("geometry"):
                ring = []
                for p in m["geometry"]:
                    ring.append(list(to_local(p["lat"], p["lon"])))
                    lats.append(p["lat"])
                    lons.append(p["lon"])
                rings.append(ring)
        districts.append({
            "name": tags.get("name"),
            "name_en": tags.get("name:en"),
            "osm_relation_id": el["id"],
            "bounds_latlon": ({"south": min(lats), "north": max(lats),
                               "west": min(lons), "east": max(lons)}
                              if lats else None),
            "outer_rings_local_xz": rings,
        })
    districts.sort(key=lambda d: d["name"] or "")
    out = {
        "metadata": base_metadata({
            "osm_timestamp": data.get("osm3s", {}).get("timestamp_osm_base"),
            "expected_district_count": 38,
            "note": "District polygons for pack assignment only; map tiles "
                    "for all 38 districts are not fetched yet.",
        }),
        "district_count": len(districts),
        "districts": districts,
    }
    path = os.path.join(PROJECT_ROOT, "Assets", "StreamingAssets", "Data",
                        "districts.json")
    size = write_json(path, out, compact=True)
    print(f"districts={len(districts)} wrote {path} ({size} bytes)")
    print("、".join(d["name"] or "?" for d in districts))


if __name__ == "__main__":
    main()
