#!/usr/bin/env python3
"""verify_publish_manifest 合成情境測試（離線、暫存目錄）。"""
import hashlib, json, pathlib, sys, tempfile
sys.path.insert(0, str(pathlib.Path(__file__).parent))
from verify_publish_manifest import verify

def build(root, mutate=None):
    root = pathlib.Path(root)
    (root / "update").mkdir(parents=True)
    (root / "ContentPacks").mkdir()
    (root / "tools").mkdir()
    pack = b"fake-map-pack-bytes"
    (root / "ContentPacks/map-v3.zip").write_bytes(pack)
    sha = hashlib.sha256(pack).hexdigest()
    version = {
        "versionCode": 66, "versionName": "7.5",
        "apkUrl": "https://example.com/releases/download/v66/App-v66.apk",
        "apkSha256": "a" * 64, "apkSizeBytes": 12345,
        "dataPacks": [{"id": "map", "version": 3, "sizeBytes": len(pack),
                       "sha256": sha,
                       "url": "https://cdn.example.com/packs/map-v3.zip"}],
    }
    frag = {"dataPacks": [{"id": "map", "version": 3,
                           "sizeBytes": len(pack), "sha256": sha}]}
    catalog = {"packs": [
        {"id": "core", "dependencies": []},
        {"id": "kaohsiung.base", "dependencies": ["core"],
         "downloadUrl": "https://cdn.example.com/packs/map-v3.zip"}]}
    if mutate:
        mutate(version, frag, catalog, root)
    (root / "update/version.json").write_text(json.dumps(version))
    (root / "update/data-packs.json").write_text(json.dumps(frag))
    (root / "update/catalog.json").write_text(json.dumps(catalog))
    return version

def run(name, mutate=None, live=None, expect_fail=False):
    with tempfile.TemporaryDirectory() as td:
        version = build(td, mutate)
        errors, warnings = verify(td, live(version) if callable(live) else live)
        ok = bool(errors) == expect_fail
        print(("PASS" if ok else "FAIL"), name,
              "" if ok else f"errors={errors}")
        return ok

results = [
    run("good manifest passes"),
    run("apkUrl points at old version fails",
        lambda v, f, c, r: v.update(
            apkUrl="https://example.com/releases/download/v65/App-v65.apk"),
        expect_fail=True),
    run("placeholder apkUrl fails",
        lambda v, f, c, r: v.update(apkUrl="<待上傳>"), expect_fail=True),
    run("pack sha mismatch fails",
        lambda v, f, c, r: v["dataPacks"][0].update(sha256="b" * 64),
        expect_fail=True),
    run("pack size mismatch fails",
        lambda v, f, c, r: v["dataPacks"][0].update(sizeBytes=999),
        expect_fail=True),
    run("pack url filename mismatch fails",
        lambda v, f, c, r: v["dataPacks"][0].update(
            url="https://cdn.example.com/packs/map-v2.zip"),
        expect_fail=True),
    run("duplicate pack id fails",
        lambda v, f, c, r: v["dataPacks"].append(dict(v["dataPacks"][0])),
        expect_fail=True),
    run("fragment drift fails",
        lambda v, f, c, r: f["dataPacks"][0].update(version=2),
        expect_fail=True),
    run("catalog dangling dependency fails",
        lambda v, f, c, r: c["packs"][1].update(dependencies=["nope"]),
        expect_fail=True),
    run("catalog downloadUrl missing locally fails",
        lambda v, f, c, r: c["packs"][1].update(
            downloadUrl="https://cdn.example.com/packs/map-v9.zip"),
        expect_fail=True),
    run("live downgrade fails",
        live=lambda v: {**v, "versionCode": 67}, expect_fail=True),
    run("live same version identical passes",
        live=lambda v: json.loads(json.dumps(v))),
    run("live same version different pack sha fails",
        live=lambda v: {**json.loads(json.dumps(v)),
                        "dataPacks": [{**v["dataPacks"][0],
                                       "sha256": "c" * 64}]},
        expect_fail=True),
    run("v67 slim apk fails legacy floor gate",
        lambda v, f, c, r: v.update(
            versionCode=67, apkSizeBytes=32_102_812,
            apkUrl="https://example.com/releases/download/v67/App-v67.apk"),
        expect_fail=True),
    run("v67 transition apk passes legacy floor gate",
        lambda v, f, c, r: v.update(
            versionCode=67, apkSizeBytes=50 * 1024 * 1024 + 1,
            apkUrl="https://example.com/releases/download/v67/App-v67.apk")),
    run("v68 slim apk fails (laggards skip v67)",
        lambda v, f, c, r: v.update(
            versionCode=68, apkSizeBytes=32_102_812,
            apkUrl="https://example.com/releases/download/v68/App-v68.apk"),
        expect_fail=True),
    run("v67 missing apkSizeBytes fails legacy floor gate",
        lambda v, f, c, r: (v.update(
            versionCode=67,
            apkUrl="https://example.com/releases/download/v67/App-v67.apk"),
            v.pop("apkSizeBytes")),
        expect_fail=True),
    run("v68 transition top + slim variant min68 passes",
        lambda v, f, c, r: v.update(
            versionCode=68, apkSizeBytes=50 * 1024 * 1024 + 1,
            apkUrl="https://example.com/releases/download/v68/App-v68.apk",
            apkVariants=[{"id": "slim", "minClientVersionCode": 68,
                          "apkUrl": "https://example.com/releases/download/v68/App-slim-v68.apk",
                          "apkSha256": "b" * 64,
                          "apkSizeBytes": 32_102_812}])),
    run("slim variant covering legacy clients fails",
        lambda v, f, c, r: v.update(
            versionCode=68, apkSizeBytes=50 * 1024 * 1024 + 1,
            apkUrl="https://example.com/releases/download/v68/App-v68.apk",
            apkVariants=[{"id": "slim", "minClientVersionCode": 65,
                          "apkUrl": "https://example.com/releases/download/v68/App-slim-v68.apk",
                          "apkSha256": "b" * 64,
                          "apkSizeBytes": 32_102_812}]),
        expect_fail=True),
    run("variant missing sha fails",
        lambda v, f, c, r: v.update(
            versionCode=68, apkSizeBytes=50 * 1024 * 1024 + 1,
            apkUrl="https://example.com/releases/download/v68/App-v68.apk",
            apkVariants=[{"id": "slim", "minClientVersionCode": 68,
                          "apkUrl": "https://example.com/releases/download/v68/App-slim-v68.apk",
                          "apkSizeBytes": 32_102_812}]),
        expect_fail=True),
    run("overlapping variant ranges fail",
        lambda v, f, c, r: v.update(
            versionCode=68, apkSizeBytes=50 * 1024 * 1024 + 1,
            apkUrl="https://example.com/releases/download/v68/App-v68.apk",
            apkVariants=[
                {"id": "a", "minClientVersionCode": 68,
                 "apkUrl": "https://example.com/releases/download/v68/App-a-v68.apk",
                 "apkSha256": "b" * 64, "apkSizeBytes": 32_102_812},
                {"id": "b", "minClientVersionCode": 70,
                 "apkUrl": "https://example.com/releases/download/v68/App-b-v68.apk",
                 "apkSha256": "c" * 64, "apkSizeBytes": 32_102_812}]),
        expect_fail=True),
    run("live older version passes (upgrade publish)",
        live=lambda v: {**v, "versionCode": 65,
                        "apkUrl": "https://example.com/releases/download/v65/App-v65.apk"}),
]
print("ALL PASS" if all(results) else "SOME FAILED", f"({sum(results)}/{len(results)})")
sys.exit(0 if all(results) else 1)
