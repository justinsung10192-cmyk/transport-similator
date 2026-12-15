#!/usr/bin/env python3
"""資料包發布前完整性閘門（fail-closed，免 Unity）。

驗證 update/data-packs.json 列出的每個資料包：
- 檔案存在、大小與 sha256 與片段一致；
- zip 可讀（testzip 無損壞）、無絕對路徑/.. 路徑穿越條目；
- 包內 manifest.json 的 id/version/fileCount 與片段一致；
- manifest 每檔的 sizeBytes/sha256 與 zip 實際內容一致，
  且 zip 條目集合 = manifest 檔案集合 + manifest.json（無多無少）。

用法：python3 tools/verify_data_packs.py [--root DIR] [--fragment PATH]
全部通過印 PASS exit 0；任一不一致列出原因 exit 1。
發布（publish_cloudflare.py / version.json 更新）前應先跑本閘門，
避免上傳到一半改版造成的片段與包不一致（sha 對不上時客戶端
會拒裝該包，瘦身版首開將卡在必要包閘門）。
"""
import argparse
import hashlib
import json
import pathlib
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent


def verify_pack(root: pathlib.Path, entry: dict) -> list:
    errors = []
    pack_id = entry.get("id", "?")
    fname = entry.get("file", "")
    path = root / "ContentPacks" / fname
    if not fname or not path.is_file():
        return [f"{pack_id}: ContentPacks/{fname} 不存在"]
    blob = path.read_bytes()
    if len(blob) != entry.get("sizeBytes"):
        errors.append(f"{pack_id}: 大小 {len(blob)} != 片段 {entry.get('sizeBytes')}")
    sha = hashlib.sha256(blob).hexdigest()
    if sha != entry.get("sha256"):
        errors.append(f"{pack_id}: sha256 {sha} != 片段 {entry.get('sha256')}")
    try:
        z = zipfile.ZipFile(path)
    except zipfile.BadZipFile:
        return errors + [f"{pack_id}: 不是有效 zip"]
    bad = z.testzip()
    if bad is not None:
        errors.append(f"{pack_id}: zip 條目損壞 {bad}")
    names = z.namelist()
    for n in names:
        if n.startswith("/") or ".." in pathlib.PurePosixPath(n).parts:
            errors.append(f"{pack_id}: 不安全路徑條目 {n}")
    if "manifest.json" not in names:
        return errors + [f"{pack_id}: 缺 manifest.json"]
    try:
        manifest = json.loads(z.read("manifest.json"))
    except (ValueError, KeyError) as e:
        return errors + [f"{pack_id}: manifest.json 無法解析 {e}"]
    if manifest.get("id") != pack_id:
        errors.append(f"{pack_id}: manifest id={manifest.get('id')}")
    if manifest.get("version") != entry.get("version"):
        errors.append(f"{pack_id}: manifest version={manifest.get('version')}"
                      f" != 片段 {entry.get('version')}")
    files = manifest.get("files", [])
    if manifest.get("fileCount") != len(files):
        errors.append(f"{pack_id}: manifest fileCount={manifest.get('fileCount')}"
                      f" != files 長度 {len(files)}")
    if entry.get("fileCount") is not None and entry["fileCount"] != len(files):
        errors.append(f"{pack_id}: 片段 fileCount={entry['fileCount']}"
                      f" != manifest {len(files)}")
    listed = {f["path"]: f for f in files}
    actual = set(names) - {"manifest.json"}
    if set(listed) != actual:
        errors.append(f"{pack_id}: 條目集合不一致 "
                      f"缺={sorted(set(listed) - actual)[:3]} "
                      f"多={sorted(actual - set(listed))[:3]}")
    for name in sorted(actual & set(listed)):
        data = z.read(name)
        meta = listed[name]
        if len(data) != meta.get("sizeBytes"):
            errors.append(f"{pack_id}/{name}: 大小不一致")
        elif hashlib.sha256(data).hexdigest() != meta.get("sha256"):
            errors.append(f"{pack_id}/{name}: sha256 不一致")
    return errors


def verify(root: pathlib.Path, fragment: pathlib.Path) -> list:
    if not fragment.is_file():
        return [f"片段不存在: {fragment}"]
    try:
        data = json.loads(fragment.read_text(encoding="utf-8"))
    except ValueError as e:
        return [f"片段無法解析: {e}"]
    packs = data.get("dataPacks")
    if not packs:
        return ["片段 dataPacks 為空"]
    errors = []
    seen = set()
    for entry in packs:
        if entry.get("id") in seen:
            errors.append(f"片段 id 重複: {entry.get('id')}")
        seen.add(entry.get("id"))
        errors.extend(verify_pack(root, entry))
    return errors


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--root", default=str(ROOT))
    ap.add_argument("--fragment", default=None,
                    help="預設 <root>/update/data-packs.json")
    args = ap.parse_args(argv)
    root = pathlib.Path(args.root)
    fragment = pathlib.Path(args.fragment) if args.fragment \
        else root / "update" / "data-packs.json"
    errors = verify(root, fragment)
    if errors:
        print("verify_data_packs FAIL:")
        for e in errors:
            print(" -", e)
        return 1
    packs = json.loads(fragment.read_text(encoding="utf-8"))["dataPacks"]
    summary = ", ".join(f"{p['id']} v{p['version']} ({p['sizeBytes']}B)"
                        for p in packs)
    print(f"verify_data_packs PASS: {summary}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
