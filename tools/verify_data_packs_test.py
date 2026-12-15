#!/usr/bin/env python3
"""verify_data_packs 合成情境測試（tmp 目錄，不碰真資料包）。"""
import hashlib
import json
import pathlib
import sys
import tempfile
import zipfile

sys.path.insert(0, str(pathlib.Path(__file__).parent))
import verify_data_packs as v


def make_pack(root, files, pack_id="map", version=3, tamper=None):
    entries = [{"path": n, "sizeBytes": len(d),
                "sha256": hashlib.sha256(d).hexdigest()}
               for n, d in sorted(files.items())]
    manifest = {"id": pack_id, "version": version,
                "fileCount": len(entries), "files": entries}
    (root / "ContentPacks").mkdir(parents=True, exist_ok=True)
    out = root / "ContentPacks" / f"{pack_id}-v{version}.zip"
    with zipfile.ZipFile(out, "w") as z:
        for n, d in sorted(files.items()):
            z.writestr(n, tamper(d) if tamper else d)
        z.writestr("manifest.json", json.dumps(manifest))
    blob = out.read_bytes()
    return {"id": pack_id, "version": version, "file": out.name,
            "sizeBytes": len(blob),
            "sha256": hashlib.sha256(blob).hexdigest(),
            "fileCount": len(entries), "url": ""}


def run_case(name, setup, expect_pass):
    with tempfile.TemporaryDirectory() as td:
        root = pathlib.Path(td)
        entry = setup(root)
        frag = root / "data-packs.json"
        frag.write_text(json.dumps({"dataPacks": [entry]}))
        errors = v.verify(root, frag)
        ok = (not errors) == expect_pass
        print(("PASS" if ok else "FAIL"), name, errors if not ok else "")
        return ok


results = [
    run_case("正常包通過",
             lambda r: make_pack(r, {"Data/a.json": b"{}"}), True),
    run_case("內容被竄改（manifest sha 對不上）擋下",
             lambda r: make_pack(r, {"Data/a.json": b"{}"},
                                 tamper=lambda d: b"XX"), False),
    run_case("片段 sha 錯誤擋下",
             lambda r: {**make_pack(r, {"Data/a.json": b"{}"}),
                        "sha256": "0" * 64}, False),
    run_case("片段 version 與 manifest 不一致擋下",
             lambda r: {**make_pack(r, {"Data/a.json": b"{}"}),
                        "version": 99}, False),
    run_case("包檔不存在擋下",
             lambda r: {"id": "map", "version": 3, "file": "map-v3.zip",
                        "sizeBytes": 1, "sha256": "0" * 64}, False),
    run_case("路徑穿越條目擋下",
             lambda r: make_pack(r, {"../evil.txt": b"x"}), False),
]
print("ALL PASS" if all(results) else "SOME FAIL")
sys.exit(0 if all(results) else 1)
