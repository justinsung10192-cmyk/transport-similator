#!/usr/bin/env python3
"""RoadSectionLogic 純邏輯獨立測試（免 Unity Editor 授權）。

用 Unity 內附 Mono mcs 編譯 RoadSectionLogic + harness，
驗證 v69 台灣道路斷面推導：主幹道分隔島+雙車道、次幹道
慢車道、窄路中心虛線、分隔島退縮。
用法：python3 tools/road_section_test.py
"""
import pathlib
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"


def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="road-section-test-"))
    try:
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Core/RoadSectionLogic.cs",
                ROOT / "tools/RoadSectionTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        r = subprocess.run([str(MONO_BIN / "mono"), str(exe)])
        return r.returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
