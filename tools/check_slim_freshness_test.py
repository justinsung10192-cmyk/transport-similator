#!/usr/bin/env python3
import os
import sys
import tempfile
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from check_slim_freshness import compare


def hashes(entries):
    import hashlib
    return {k: hashlib.sha256(v).hexdigest() for k, v in entries.items()}


U = hashes({
    "classes.dex": b"dex",
    "lib/arm64-v8a/libil2cpp.so": b"arm",
    "lib/x86_64/libil2cpp.so": b"x86",
    "META-INF/CERT.RSA": b"sigU",
    "assets/bin/Data/data.unity3d": b"data",
})
cases = []


def case(name, slim_entries, expect_problems):
    problems = compare(U, hashes(slim_entries))
    ok = bool(problems) == expect_problems
    cases.append(ok)
    print(("PASS" if ok else "FAIL"), name, problems if not ok else "")


base = {"classes.dex": b"dex", "lib/arm64-v8a/libil2cpp.so": b"arm",
        "META-INF/CERT.RSA": b"sigS", "assets/bin/Data/data.unity3d": b"data"}
case("fresh slim (resigned) passes", base, False)
case("stale libil2cpp fails", {**base, "lib/arm64-v8a/libil2cpp.so": b"old"}, True)
case("missing entry fails", {k: v for k, v in base.items() if k != "classes.dex"}, True)
case("extra entry fails", {**base, "assets/evil.txt": b"x"}, True)
case("x86_64 left in slim fails", {**base, "lib/x86_64/libil2cpp.so": b"x86"}, True)
case("stale data fails", {**base, "assets/bin/Data/data.unity3d": b"old"}, True)

print(f"{sum(cases)}/{len(cases)} PASS")
sys.exit(0 if all(cases) else 1)
