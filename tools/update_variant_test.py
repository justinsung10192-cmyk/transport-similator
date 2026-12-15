#!/usr/bin/env python3
"""UpdateVariantLogic 純邏輯獨立測試（免 Unity Editor 授權）。

用 Unity 內附 Mono mcs 編譯 JsonMini + UpdateIntegrity +
UpdateVariantLogic + harness，驗證 v68 分段升級挑包規則：
新客戶端挑瘦身 variant、舊客戶端退回頂層過渡包、壞 variant 跳過。
用法：python3 tools/update_variant_test.py
"""
import pathlib
import shutil
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
MONO_BIN = pathlib.Path.home() / "Unity/Hub/Editor/6000.3.30f1/Editor/Data/MonoBleedingEdge/bin-linux64"


def main():
    work = pathlib.Path(tempfile.mkdtemp(prefix="update-variant-test-"))
    try:
        exe = work / "test.exe"
        srcs = [ROOT / "Assets/Scripts/Core/JsonMini.cs",
                ROOT / "Assets/Scripts/Core/UpdateIntegrity.cs",
                ROOT / "Assets/Scripts/Core/UpdateVariantLogic.cs",
                ROOT / "tools/UpdateVariantTest.cs"]
        subprocess.run([str(MONO_BIN / "mcs"), "-out:" + str(exe)]
                       + [str(s) for s in srcs], check=True)
        r = subprocess.run([str(MONO_BIN / "mono"), str(exe)])
        return r.returncode
    finally:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
