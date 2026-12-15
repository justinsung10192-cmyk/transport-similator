#!/usr/bin/env python3
"""make_version_manifest 純邏輯測試（暫存假 APK，不碰真實 manifest）。"""
import hashlib, pathlib, sys, tempfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import make_version_manifest as m

PASS = FAIL = 0


def check(label, cond):
    global PASS, FAIL
    if cond:
        PASS += 1
        print("PASS", label)
    else:
        FAIL += 1
        print("FAIL", label)


def expect_error(label, fn):
    try:
        fn()
    except ValueError:
        check(label, True)
    else:
        check(label, False)


BASE = "https://github.com/x/y/releases/download/v68/"


def fake_apk(d, name, size):
    # sparse 檔：/tmp tmpfs 只有 512M，實寫 50MiB+ 假包會塞爆
    p = pathlib.Path(d) / name
    with open(p, "wb") as f:
        f.truncate(size)
    return p


with tempfile.TemporaryDirectory() as td:
    uni = fake_apk(td, "KaohsiungSim-universal-v68.apk", m.LEGACY_MIN + 1)
    slim = fake_apk(td, "KaohsiungSim-slim-v68.apk", 32_000_000)
    existing = {"versionCode": 67, "dataPacks": [{"id": "map", "version": 3}]}
    man = m.build_manifest(
        68, "7.7", "v68 notes",
        (uni, BASE + uni.name), (slim, BASE + slim.name), existing,
        published_at="2026-12-15T00:00:00+00:00")
    check("top-level size/sha from file",
          man["apkSizeBytes"] == m.LEGACY_MIN + 1 and
          man["apkSha256"] == hashlib.sha256(
              b"\0" * (m.LEGACY_MIN + 1)).hexdigest())
    check("slim variant min defaults to 77 (first ABI-aware) + abis",
          man["apkVariants"][0]["minClientVersionCode"] == 77 and
          man["apkVariants"][0]["abis"] == ["arm64-v8a"] and
          man["apkVariants"][0]["apkSizeBytes"] == 32_000_000)
    check("dataPacks preserved", man["dataPacks"] == existing["dataPacks"])

    small_uni = fake_apk(td, "KaohsiungSim-universal-v69.apk", 32_000_000)
    expect_error("slim top-level for v>=67 rejected",
                 lambda: m.build_manifest(
                     69, "7.8", "n",
                     (small_uni, BASE.replace("v68", "v69") + small_uni.name),
                     None, existing))
    expect_error("url filename mismatch rejected",
                 lambda: m.build_manifest(
                     68, "7.7", "n", (uni, BASE + "other-v68.apk"),
                     None, existing))
    expect_error("url without /v68/ rejected",
                 lambda: m.build_manifest(
                     68, "7.7", "n",
                     (uni, "https://github.com/x/y/releases/download/"
                           "latest/" + uni.name), None, existing))
    expect_error("slim not smaller than universal rejected",
                 lambda: m.build_manifest(
                     68, "7.7", "n", (uni, BASE + uni.name),
                     (uni, BASE + uni.name), existing))
    expect_error("slim min client <77 rejected (pre-ABI clients)",
                 lambda: m.build_manifest(
                     68, "7.7", "n", (uni, BASE + uni.name),
                     (slim, BASE + slim.name), existing,
                     slim_min_client=76))
    expect_error("missing apk rejected",
                 lambda: m.build_manifest(
                     68, "7.7", "n",
                     (pathlib.Path(td) / "nope-v68.apk", BASE + "nope-v68.apk"),
                     None, existing))
    # 無 slim 時不產生 apkVariants（舊發布形狀相容）
    man2 = m.build_manifest(68, "7.7", "n", (uni, BASE + uni.name),
                            None, None)
    check("no slim -> no apkVariants, no dataPacks",
          "apkVariants" not in man2 and "dataPacks" not in man2)

print(f"\n{PASS} PASS / {FAIL} FAIL")
sys.exit(1 if FAIL else 0)
