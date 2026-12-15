#!/usr/bin/env python3
"""CollisionLogic 純邏輯獨立測試（免 Unity Editor 授權）。

用 Unity 內附 Mono mcs 編譯 CollisionLogic + harness，
驗證 v71 車輛/行人碰撞：OBB SAT、MTV、
撞擊分級與速度保留率。
用法：python3 tools/collision_test.py
"""
import pathlib
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"


def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="collision-test-"))
    try:
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Core/CollisionLogic.cs",
                ROOT / "tools/CollisionTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        r = subprocess.run([str(MONO_BIN / "mono"), str(exe)])
        return r.returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
