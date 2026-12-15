#!/usr/bin/env python3
"""RequiredPackGate 純邏輯獨立測試（免 Unity Editor 授權）。
用法：python3 tools/required_pack_gate_test.py"""
import pathlib, shutil, subprocess, sys, tempfile
ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"
def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="gate-test-"))
    try:
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Content/RequiredPackGate.cs",
                ROOT / "tools/RequiredPackGateTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        return subprocess.run([str(MONO_BIN / "mono"), str(exe)]).returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)
if __name__ == "__main__":
    sys.exit(main())
