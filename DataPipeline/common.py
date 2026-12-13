#!/usr/bin/env python3
"""Shared helpers for the Kaohsiung Unity sim OSM data pipeline.

Standard library only. Coordinate system (must match Unity Core):
  origin  : Kaohsiung Station area, lat 22.6399, lon 120.3021
  x       : metres east of origin   (Unity +X)
  z       : metres north of origin  (Unity +Z; Unity +Y is up)
Projection: local equirectangular tangent plane,
  x = R * cos(lat0) * (lon - lon0) in radians
  z = R * (lat - lat0) in radians,  R = 6378137 m (WGS84 equatorial)
Error is well under 0.1% within Kaohsiung's urban area; the inverse
functions below round-trip exactly for the same formula.
"""
import gzip
import hashlib
import json
import math
import os
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone, timedelta

ORIGIN_LAT = 22.6399
ORIGIN_LON = 120.3021
EARTH_R = 6378137.0
TILE_SIZE_M = 500
CORRIDOR_BUFFER_M = 600

ATTRIBUTION = "© OpenStreetMap contributors"
LICENSE = "ODbL 1.0 (https://opendatacommons.org/licenses/odbl/)"
SOURCE = "OpenStreetMap via Overpass API"

# Public Overpass instances, tried in rotation. overpass-api.de is the
# canonical one; maps.mail.ru is a public mirror that answered faster
# from this machine on 2026-12-13. kumi/nchc were returning errors that
# day but are kept as last-resort fallbacks.
OVERPASS_ENDPOINTS = [
    "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    "https://overpass-api.de/api/interpreter",
]
# Tested 2026-12-13 and NOT in rotation (both returned server errors):
#   https://overpass.kumi.systems/api/interpreter  (missing db file)
#   https://overpass.nchc.org.tw/api/interpreter   (empty reply)
# Re-add them here if they recover.
USER_AGENT = "unity-kaohsiung-sim-datapipeline/0.1 (personal Unity project; OSM ODbL attribution kept in outputs)"

HERE = os.path.dirname(os.path.abspath(__file__))
RAW_CACHE = os.path.join(HERE, "raw_cache")
FETCH_LOG = os.path.join(HERE, "fetch_log.jsonl")
PROJECT_ROOT = os.path.dirname(HERE)
ROUTES_DIR = os.path.join(PROJECT_ROOT, "Assets", "StreamingAssets", "Data", "Routes")
TILES_DIR = os.path.join(PROJECT_ROOT, "Assets", "StreamingAssets", "Data", "MapTiles")

TAIPEI = timezone(timedelta(hours=8))


def now_taipei():
    return datetime.now(TAIPEI).isoformat(timespec="seconds")


def to_local(lat, lon):
    """lat/lon -> (x_east_m, z_north_m) relative to origin."""
    x = EARTH_R * math.cos(math.radians(ORIGIN_LAT)) * math.radians(lon - ORIGIN_LON)
    z = EARTH_R * math.radians(lat - ORIGIN_LAT)
    return round(x, 1), round(z, 1)


def to_latlon(x, z):
    lat = ORIGIN_LAT + math.degrees(z / EARTH_R)
    lon = ORIGIN_LON + math.degrees(x / (EARTH_R * math.cos(math.radians(ORIGIN_LAT))))
    return lat, lon


def tile_index(x, z):
    return math.floor(x / TILE_SIZE_M), math.floor(z / TILE_SIZE_M)


def tile_name(tx, tz):
    return f"tile_{tx}_{tz}.json"


def _log(record):
    record = {"at": now_taipei(), **record}
    try:
        with open(FETCH_LOG, "a", encoding="utf-8") as f:
            f.write(json.dumps(record, ensure_ascii=False) + "\n")
    except OSError:
        pass


def overpass(query, cache_key, attempts=6, timeout=100, start_offset=0, use_cache=True):
    """Run an Overpass QL query with mirror rotation + backoff.

    Raw JSON is cached gzip-compressed under raw_cache/<cache_key>.json.gz
    so re-runs resume instead of re-hitting the API. Delete the cache
    file (or pass use_cache=False) to force a refresh.
    Returns parsed dict. Raises RuntimeError after all attempts fail.
    """
    os.makedirs(RAW_CACHE, exist_ok=True)
    cache_path = os.path.join(RAW_CACHE, cache_key + ".json.gz")
    if use_cache and os.path.exists(cache_path):
        with gzip.open(cache_path, "rt", encoding="utf-8") as f:
            data = json.load(f)
        _log({"cache_key": cache_key, "result": "cache_hit",
              "elements": len(data.get("elements", []))})
        return data

    last_err = None
    for attempt in range(attempts):
        endpoint = OVERPASS_ENDPOINTS[(start_offset + attempt) % len(OVERPASS_ENDPOINTS)]
        started = time.time()
        try:
            body = urllib.parse.urlencode({"data": query}).encode("utf-8")
            req = urllib.request.Request(endpoint, data=body,
                                         headers={"User-Agent": USER_AGENT})
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                raw = resp.read()
            data = json.loads(raw.decode("utf-8"))
            if "elements" not in data:
                raise ValueError(f"no elements key: {str(data)[:200]}")
            with gzip.open(cache_path, "wb") as f:
                f.write(raw)
            _log({"cache_key": cache_key, "result": "ok", "endpoint": endpoint,
                  "attempt": attempt + 1, "seconds": round(time.time() - started, 1),
                  "bytes": len(raw), "elements": len(data["elements"]),
                  "osm_timestamp": data.get("osm3s", {}).get("timestamp_osm_base")})
            return data
        except Exception as exc:  # HTTPError, URLError, timeout, bad JSON (gateway HTML)
            last_err = exc
            _log({"cache_key": cache_key, "result": "fail", "endpoint": endpoint,
                  "attempt": attempt + 1, "seconds": round(time.time() - started, 1),
                  "error": f"{type(exc).__name__}: {exc}"[:300]})
            if attempt + 1 < attempts:
                time.sleep(min(5 * (attempt + 1), 30))
    raise RuntimeError(f"Overpass failed for {cache_key}: {last_err}")


def write_json(path, obj, compact=False):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        if compact:
            json.dump(obj, f, ensure_ascii=False, separators=(",", ":"))
        else:
            json.dump(obj, f, ensure_ascii=False, indent=1)
        f.write("\n")
    return os.path.getsize(path)


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def base_metadata(extra=None):
    meta = {
        "source": SOURCE,
        "attribution": ATTRIBUTION,
        "license": LICENSE,
        "fetched_at_taipei": now_taipei(),
        "projection": {
            "type": "local equirectangular tangent plane",
            "origin_lat": ORIGIN_LAT,
            "origin_lon": ORIGIN_LON,
            "origin_name": "Kaohsiung Station area",
            "axes": "x = metres east (Unity +X), z = metres north (Unity +Z), y = up",
            "formula": "x = 6378137*cos(radians(22.6399))*radians(lon-120.3021); "
                       "z = 6378137*radians(lat-22.6399)",
        },
    }
    if extra:
        meta.update(extra)
    return meta
