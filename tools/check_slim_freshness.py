#!/usr/bin/env python3
"""Fail-closed gate: slim APK must carry the same code as its universal APK.

make_slim_apk.sh strips lib/x86_64 and re-signs, so every remaining entry
except signature files must be byte-identical to the universal it came from.
If universal is repacked after slim was derived (e.g. a hotfix rebuild),
slim silently ships old code to apkVariants clients; this gate catches that
before publishing. Usage: check_slim_freshness.py <universal.apk> <slim.apk>
Exit 0 = fresh, 1 = stale/mismatch, 2 = usage/IO error.
"""
import hashlib
import sys
import zipfile

SIGNATURE_PREFIXES = ("META-INF/",)
STRIPPED_PREFIX = "lib/x86_64/"


def entry_hashes(path):
    out = {}
    with zipfile.ZipFile(path) as z:
        for name in z.namelist():
            if name.endswith("/"):
                continue
            out[name] = hashlib.sha256(z.read(name)).hexdigest()
    return out


def compare(universal, slim):
    """Return list of mismatch descriptions; empty means slim is fresh."""
    problems = []
    for name in slim:
        if name.startswith(STRIPPED_PREFIX):
            problems.append(f"slim still contains {name}")
    for name, digest in universal.items():
        if name.startswith(STRIPPED_PREFIX) or name.startswith(SIGNATURE_PREFIXES):
            continue
        if name not in slim:
            problems.append(f"missing in slim: {name}")
        elif slim[name] != digest:
            problems.append(f"differs (slim stale?): {name}")
    for name in slim:
        if name.startswith(SIGNATURE_PREFIXES):
            continue
        if name not in universal:
            problems.append(f"extra in slim: {name}")
    return problems


def main(argv):
    if len(argv) != 3:
        print(__doc__)
        return 2
    try:
        universal = entry_hashes(argv[1])
        slim = entry_hashes(argv[2])
    except (OSError, zipfile.BadZipFile) as e:
        print(f"FAIL: cannot read APK: {e}")
        return 2
    problems = compare(universal, slim)
    if problems:
        print(f"FAIL: slim is NOT derived from this universal ({len(problems)} mismatch):")
        for p in problems[:20]:
            print(" -", p)
        print("Regenerate slim with tools/make_slim_apk.sh from the final universal.")
        return 1
    print("PASS: slim entries identical to universal (minus x86_64/signature).")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
