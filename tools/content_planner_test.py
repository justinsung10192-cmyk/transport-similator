#!/usr/bin/env python3
"""ContentPlanner 純邏輯獨立測試（免 Unity Editor 授權）。

用 Unity 內附 Mono mcs 編譯 JsonMini + ContentPack + ContentPlanner + harness，
驗證 v43 DLC 規劃（拓撲/循環/缺依賴/付費牆/無效包）與 AssetEntry LOD 選擇。
用法：python3 tools/content_planner_test.py
"""
import pathlib
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"


def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="content-planner-test-"))
    try:
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Core/JsonMini.cs",
                ROOT / "Assets/Scripts/Content/ContentPack.cs",
                ROOT / "Assets/Scripts/Content/ContentPlanner.cs",
                ROOT / "tools/ContentPlannerTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        r = subprocess.run([str(MONO_BIN / "mono"), str(exe)])
        return r.returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
