#!/usr/bin/env python3
"""DataPackLogic 純邏輯獨立測試（免 Unity Editor 授權）。

用 Unity 內附 Mono mcs 編譯 JsonMini + DataPackLogic + harness，
以產生的測試 zip 驗證 v42 原子安裝（升級/stale/壞 sha 拒裝/zip-slip）。
用法：python3 tools/datapack_logic_test.py
"""
import hashlib
import json
import pathlib
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"


def make_zip(path, version, files, bad_sha=False, slip=False, pack_id="map"):
    entries = []
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for arc, data in files.items():
            z.writestr(arc, data)
            entries.append({"path": arc, "sizeBytes": len(data),
                            "sha256": "0" * 64 if bad_sha else hashlib.sha256(data).hexdigest()})
        if slip:
            z.writestr("../evil.txt", b"evil")
        manifest = {"id": pack_id, "version": version, "files": entries}
        z.writestr("manifest.json", json.dumps(manifest))


def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="datapack-test-"))
    try:
        make_zip(work / "v1.zip", 1, {"Data/a.txt": b"a1", "Data/old.txt": b"old"})
        make_zip(work / "v2.zip", 2, {"Data/a.txt": b"a2", "Data/b.txt": b"b2"})
        make_zip(work / "v3-badsha.zip", 3, {"Data/a.txt": b"a3"}, bad_sha=True)
        make_zip(work / "v4-slip.zip", 4, {"Data/a.txt": b"a4"}, slip=True)
        # v45 DLC 前綴契約：檔案在 <packId>/ 下才准裝
        make_zip(work / "dlc-ok.zip", 1,
                 {"kaohsiung.bus168/route.json": b"{}"},
                 pack_id="kaohsiung.bus168")
        make_zip(work / "dlc-badprefix.zip", 2,
                 {"route.json": b"{}"}, pack_id="kaohsiung.bus168")
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Core/JsonMini.cs",
                ROOT / "Assets/Scripts/Content/DataPackLogic.cs",
                ROOT / "tools/DataPackLogicTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        r = subprocess.run([str(MONO_BIN / "mono"), str(exe), str(work)])
        return r.returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
