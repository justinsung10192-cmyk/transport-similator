#!/usr/bin/env python3
"""最終 APK 封裝稽核閘門（fail-closed）。

打包腳本只在打包當下斷言；發布後下載回來的檔案、或隔輪接手時，
需要對「實際要發布的那個檔案」再驗一次，避免拿錯舊包/半成品發布。
檢查：zip 完整性、必要條目（dex、arm64 libil2cpp/libunity、manifest）、
禁止條目（x86_64、內建 MapTiles/Models/GLB/廣播音檔）、
可選 --expect-size / --expect-sha256 與 version.json 對照；
--min-size-bytes 供 v67 過渡包用（舊版更新驗證下限 50MiB，
瘦身包須先以 >50MiB 過渡一版，舊用戶才裝得進修復版）。

用法：
  python3 tools/verify_apk_package.py Builds/Android/KaohsiungSim-arm64-v66.apk
  python3 tools/verify_apk_package.py <apk> --expect-size N --expect-sha256 HEX
"""
import argparse
import hashlib
import os
import sys
import zipfile

REQUIRED = (
    "AndroidManifest.xml",
    "classes.dex",
    "lib/arm64-v8a/libil2cpp.so",
    "lib/arm64-v8a/libunity.so",
)
FORBIDDEN_PREFIXES = (
    "lib/x86_64/",
    "lib/x86/",
    "assets/Data/MapTiles/",
    "assets/Models/",
)
FORBIDDEN_SUFFIXES = (".glb", ".mp3", ".wav", ".ogg", ".m4a")


def audit(apk: str, expect_size=None, expect_sha256=None,
          min_size_bytes=None):
    errors = []
    if not os.path.isfile(apk):
        return [f"APK 不存在：{apk}"]
    size = os.path.getsize(apk)
    if size == 0:
        errors.append("APK 大小為 0")
    if min_size_bytes is not None and size <= min_size_bytes:
        errors.append(
            f"APK {size} bytes 未超過下限 {min_size_bytes}："
            "舊版更新驗證（50MiB 下限）會誤判不完整")
    if expect_size is not None and size != expect_size:
        errors.append(f"大小不符：實際 {size}，預期 {expect_size}")
    if expect_sha256:
        h = hashlib.sha256()
        with open(apk, "rb") as f:
            for chunk in iter(lambda: f.read(1 << 20), b""):
                h.update(chunk)
        if h.hexdigest().lower() != expect_sha256.lower():
            errors.append(f"sha256 不符：實際 {h.hexdigest()}")
    try:
        with zipfile.ZipFile(apk) as z:
            bad = z.testzip()
            if bad:
                errors.append(f"zip 條目損壞：{bad}")
            names = z.namelist()
    except zipfile.BadZipFile:
        return errors + ["不是有效的 zip/APK"]
    name_set = set(names)
    for req in REQUIRED:
        if req not in name_set:
            errors.append(f"缺少必要條目：{req}")
    for name in names:
        if name.startswith(FORBIDDEN_PREFIXES):
            errors.append(f"含禁止條目（瘦身版不應內建）：{name}")
        elif name.lower().endswith(FORBIDDEN_SUFFIXES):
            errors.append(f"含禁止條目（應改資料包）：{name}")
    if len(names) != len(name_set):
        errors.append("zip 含重複條目名稱")
    return errors


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("apk")
    ap.add_argument("--expect-size", type=int)
    ap.add_argument("--expect-sha256")
    ap.add_argument("--min-size-bytes", type=int)
    args = ap.parse_args()
    errors = audit(args.apk, args.expect_size, args.expect_sha256,
                   args.min_size_bytes)
    if errors:
        for e in errors[:30]:
            print(f"FAIL: {e}")
        if len(errors) > 30:
            print(f"…另有 {len(errors) - 30} 項")
        print(f"RESULT FAIL ({len(errors)} errors)")
        return 1
    print(f"PASS: {args.apk} ({os.path.getsize(args.apk)} bytes) "
          "必要條目齊全、無禁止內建資產")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
