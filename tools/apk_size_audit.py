#!/usr/bin/env python3
"""APK 體積稽核：分類壓縮後大小，量化瘦身槓桿（Docs/APK_SLIMMING.md）。

用法：python3 tools/apk_size_audit.py [apk 路徑，預設 Builds/Android 最新]
只讀 zip 目錄，不解壓；輸出分類 MiB 與可移除項估計。
"""
import collections
import glob
import os
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def category(name: str) -> str:
    if name.startswith("lib/"):
        return "native lib " + name.split("/")[1]
    if name.startswith("assets/bin/Data"):
        return "Unity Data（場景/Resources 音檔等）"
    if name.startswith("assets/Data/MapTiles"):
        return "內建地圖磚（與 map 資料包重複）"
    if name.startswith("assets/Models"):
        return "內建模型（可移模型包）"
    if name.startswith("assets/"):
        return "其他 StreamingAssets"
    return "dex/manifest/簽名等"


def main() -> int:
    if len(sys.argv) > 1:
        apk = sys.argv[1]
    else:
        cands = glob.glob(os.path.join(ROOT, "Builds/Android/*.apk"))
        if not cands:
            print("找不到 APK")
            return 1
        apk = max(cands, key=os.path.getmtime)
    total = os.path.getsize(apk)
    agg = collections.Counter()
    cnt = collections.Counter()
    with zipfile.ZipFile(apk) as z:
        for info in z.infolist():
            cat = category(info.filename)
            agg[cat] += info.compress_size
            cnt[cat] += 1
    print(f"{os.path.basename(apk)}  {total/1048576:.2f} MiB")
    for cat, size in agg.most_common():
        print(f"  {size/1048576:7.2f} MiB  {size/total*100:5.1f}%  "
              f"{cnt[cat]:5d} 檔  {cat}")
    # 瘦身槓桿估計（壓縮後大小直接相減，為上界估計）
    levers = {
        "移除 x86_64（手機 arm64 單架構）": agg.get("native lib x86_64", 0),
        "地圖磚改資料包下載": agg.get(
            "內建地圖磚（與 map 資料包重複）", 0),
        "模型改資料包下載": agg.get("內建模型（可移模型包）", 0),
    }
    print("瘦身槓桿（上界估計，實際以重打包為準）：")
    saved = 0
    for name, size in levers.items():
        saved += size
        print(f"  -{size/1048576:6.2f} MiB  {name}")
    print(f"  三項全做約 {(total-saved)/1048576:.2f} MiB"
          "（未含 Resources 廣播音檔移出，見計畫文件）")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
