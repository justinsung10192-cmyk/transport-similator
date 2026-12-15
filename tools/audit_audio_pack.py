#!/usr/bin/env python3
"""瘦身階段 3 前置稽核：audio 資料包必須完整覆蓋內建 Resources/Audio。

移除 APK 內建音檔前跑此工具：包內每個 Audio/*.mp3 須與
Assets/Resources/Audio 同名檔逐位元一致，且不得缺段/多段。
任一不一致 exit 1（不得移除內建音檔）。
用法：python3 tools/audit_audio_pack.py [pack.zip]（預設 ContentPacks/audio-v1.zip）
注意：廣播音檔不上公開 GitHub，本工具只比對本機檔案，不輸出音檔內容。
"""
import hashlib, pathlib, sys, zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent

def main():
    pack_path = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 \
        else ROOT / "ContentPacks" / "audio-v1.zip"
    res_dir = ROOT / "Assets" / "Resources" / "Audio"
    res = {p.name: p for p in res_dir.glob("*.mp3")}
    with zipfile.ZipFile(pack_path) as z:
        pack = {pathlib.PurePosixPath(n).name: n for n in z.namelist()
                if n.startswith("Audio/") and n.endswith(".mp3")}
        problems = []
        for name in sorted(set(res) - set(pack)):
            problems.append(f"pack 缺段: {name}")
        for name in sorted(set(pack) - set(res)):
            problems.append(f"pack 多段（Resources 無）: {name}")
        for name in sorted(set(res) & set(pack)):
            a = hashlib.sha256(res[name].read_bytes()).hexdigest()
            b = hashlib.sha256(z.read(pack[name])).hexdigest()
            if a != b:
                problems.append(f"內容不一致: {name}")
    print(f"Resources {len(res)} 段 / pack {len(pack)} 段（{pack_path.name}）")
    if problems:
        for p in problems:
            print("FAIL", p)
        return 1
    print("ALL PASS：audio 包完整覆蓋內建音檔，可安全移除 Resources/Audio")
    return 0

if __name__ == "__main__":
    sys.exit(main())
