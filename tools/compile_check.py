#!/usr/bin/env python3
"""Roslyn csc 編譯檢查（免 Unity Editor 授權/批次模式）。

編譯 Core（除 DriveInput，需 InputSystem 套件）+ Content +
MapStreaming 子集，參考 Unity 內附 UnityEngine 模組 DLL。
涵蓋地圖/道路/內容邏輯的型別與語法檢查；UI/App/Vehicles
需 uGUI/InputSystem/glTFast 套件參考，不在此範圍，仍須
Unity 建置驗證。用法：python3 tools/compile_check.py
"""
import pathlib
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
EDITOR = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data"
MONO = EDITOR / "MonoBleedingEdge/bin-linux64/mono"
CSC = EDITOR / "MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe"
UE = EDITOR / "Managed/UnityEngine"
FAC = EDITOR / "MonoBleedingEdge/lib/mono/4.7.1-api"

REFS = [
    FAC / "mscorlib.dll", FAC / "System.dll", FAC / "System.Core.dll",
    FAC / "Facades/netstandard.dll",
    UE / "UnityEngine.CoreModule.dll", UE / "UnityEngine.IMGUIModule.dll",
    UE / "UnityEngine.PhysicsModule.dll", UE / "UnityEngine.AudioModule.dll",
    UE / "UnityEngine.TextRenderingModule.dll",
    UE / "UnityEngine.UnityWebRequestModule.dll",
]


def main():
    srcs = []
    for sub in ("Core", "Content", "MapStreaming"):
        for p in sorted((ROOT / "Assets/Scripts" / sub).glob("*.cs")):
            if p.name != "DriveInput.cs":
                srcs.append(str(p))
    cmd = [str(MONO), str(CSC), "-nologo", "-target:library",
           "-langversion:9", "-nostdlib",
           "-out:/tmp/ksim-compile-check.dll"]
    cmd += ["-r:" + str(r) for r in REFS]
    cmd += srcs
    r = subprocess.run(cmd)
    print("compile_check:", "PASS" if r.returncode == 0 else "FAIL",
          f"({len(srcs)} files)")
    return r.returncode


if __name__ == "__main__":
    sys.exit(main())
