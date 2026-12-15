#!/usr/bin/env python3
"""verify_apk_package 合成測試。"""
import hashlib
import os
import sys
import tempfile
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from verify_apk_package import audit, REQUIRED, X86_64_REQUIRED  # noqa: E402


def make_apk(path, entries):
    with zipfile.ZipFile(path, "w") as z:
        for name in entries:
            z.writestr(name, b"x" * 16)


def main():
    cases = []
    with tempfile.TemporaryDirectory() as d:
        good = os.path.join(d, "good.apk")
        make_apk(good, list(REQUIRED) + ["assets/bin/Data/data.unity3d"])
        sha = hashlib.sha256(open(good, "rb").read()).hexdigest()
        cases.append(("good passes", audit(good) == []))
        cases.append(("good sha/size pass",
                      audit(good, os.path.getsize(good), sha) == []))
        cases.append(("wrong sha fails", audit(good, None, "0" * 64) != []))
        cases.append(("wrong size fails", audit(good, 123) != []))
        cases.append(("below min-size fails (v67 bootstrap gate)",
                      audit(good, min_size_bytes=50 * 1024 * 1024) != []))
        cases.append(("above min-size passes",
                      audit(good, min_size_bytes=16) == []))

        missing = os.path.join(d, "missing.apk")
        make_apk(missing, [n for n in REQUIRED if "libil2cpp" not in n])
        cases.append(("missing libil2cpp fails", audit(missing) != []))

        for label, extra in [
            ("x86_64 fails", "lib/x86_64/libil2cpp.so"),
            ("MapTiles fails", "assets/Data/MapTiles/tile.json"),
            ("Models fails", "assets/Models/old_station_meshy.glb"),
            ("audio fails", "assets/Audio/r04_next.mp3"),
        ]:
            p = os.path.join(d, label.split()[0] + ".apk")
            make_apk(p, list(REQUIRED) + [extra])
            cases.append((label, audit(p) != []))

        dual = os.path.join(d, "dual.apk")
        make_apk(dual, list(REQUIRED) + list(X86_64_REQUIRED))
        cases.append(("dual-arch passes with --allow-x86-64",
                      audit(dual, allow_x86_64=True) == []))
        cases.append(("dual-arch fails without flag (slim default)",
                      audit(dual) != []))
        half = os.path.join(d, "half-dual.apk")
        make_apk(half, list(REQUIRED) + ["lib/x86_64/libil2cpp.so"])
        cases.append(("half dual-arch fails with flag",
                      audit(half, allow_x86_64=True) != []))
        x86 = os.path.join(d, "x86.apk")
        make_apk(x86, list(REQUIRED) + list(X86_64_REQUIRED)
                 + ["lib/x86/libil2cpp.so"])
        cases.append(("32-bit x86 still fails with flag",
                      audit(x86, allow_x86_64=True) != []))

        bad = os.path.join(d, "bad.apk")
        open(bad, "wb").write(b"not a zip")
        cases.append(("bad zip fails", audit(bad) != []))
        cases.append(("nonexistent fails",
                      audit(os.path.join(d, "nope.apk")) != []))

    failed = [name for name, ok in cases if not ok]
    for name, ok in cases:
        print(f"{'PASS' if ok else 'FAIL'}: {name}")
    print("ALL PASS" if not failed else f"FAILED: {failed}")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
