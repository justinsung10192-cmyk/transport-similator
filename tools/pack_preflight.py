#!/usr/bin/env python3
"""APK 打包前置一致性閘門（fail-closed，免 Unity）。

防三類已知的發布事故：
1. 忘 bump UpdateChecker.CurrentVersionCode/Name 就打包 -> 使用者
   更新後仍被提示同一版（更新迴圈）。
2. staging 排除資產與 DataPackPaths 內建常數不一致 -> 舊站重疊
   或永遠無聲（見 Docs/APK_SLIMMING.md 階段 3/4）。
3. 排除內建地圖磚但 RequiredPackGate 不在 -> 首開無地圖駕駛。
4. UpdateIntegrity.MinApkBytes 下限高於瘦身後 APK（v66 32MB）->
   遊戲內更新把正常包誤判不完整、永遠裝不了（v67 修復）。

用法（pack 腳本呼叫）：
  python3 tools/pack_preflight.py --version-code 66 --version-name 7.5 \
      --exclude-maptiles [--exclude-models] [--audio-removed]
全部通過印 PASS 並 exit 0；任一不一致列出原因 exit 1。
"""
import argparse
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent


def read(rel):
    p = ROOT / rel
    return p.read_text(encoding="utf-8") if p.exists() else ""


def const_bool(src, name):
    m = re.search(r"const\s+bool\s+" + re.escape(name) + r"\s*=\s*(true|false)\s*;", src)
    return None if m is None else m.group(1) == "true"


def check(version_code, version_name, exclude_maptiles, exclude_models,
          audio_removed, sources=None):
    """回傳錯誤清單（空 = 通過）。sources 供測試注入合成內容。"""
    if sources is None:
        sources = {
            "update_checker": read("Assets/Scripts/UI/UpdateChecker.cs"),
            "datapack_paths": read("Assets/Scripts/Core/DataPackPaths.cs"),
            "gate": read("Assets/Scripts/Content/RequiredPackGate.cs"),
            "update_integrity": read("Assets/Scripts/Core/UpdateIntegrity.cs"),
        }
    errors = []

    uc = sources["update_checker"]
    m = re.search(r"CurrentVersionCode\s*=\s*(\d+)\s*;", uc)
    if m is None:
        errors.append("UpdateChecker.CurrentVersionCode 找不到")
    elif int(m.group(1)) != version_code:
        errors.append(
            f"CurrentVersionCode={m.group(1)} 與打包版 {version_code} 不一致"
            "（忘 bump 會造成更新迴圈）")
    m = re.search(r'CurrentVersionName\s*=\s*"([^"]+)"\s*;', uc)
    if m is None:
        errors.append("UpdateChecker.CurrentVersionName 找不到")
    elif m.group(1) != version_name:
        errors.append(
            f'CurrentVersionName="{m.group(1)}" 與打包版 "{version_name}" 不一致')

    dp = sources["datapack_paths"]
    model_included = const_bool(dp, "BuiltInOldStationModelIncluded")
    if model_included is None:
        errors.append("BuiltInOldStationModelIncluded 常數找不到")
    elif exclude_models and model_included:
        errors.append("staging 排除 Models/ 但 BuiltInOldStationModelIncluded=true"
                      "（舊站程序版與 GLB 決策會錯，須改 false 並重新匯出）")
    elif not exclude_models and not model_included:
        errors.append("未排除 Models/ 但 BuiltInOldStationModelIncluded=false"
                      "（內建 GLB 會被忽略、退回程序版）")

    audio_included = const_bool(dp, "BuiltInAudioIncluded")
    if audio_included is None:
        errors.append("BuiltInAudioIncluded 常數找不到")
    elif audio_removed and audio_included:
        errors.append("已移除 Resources/Audio 但 BuiltInAudioIncluded=true"
                      "（須改 false 並重新匯出）")
    elif not audio_removed and not audio_included:
        errors.append("未移除 Resources/Audio 但 BuiltInAudioIncluded=false"
                      "（內建廣播會被忽略）")

    if exclude_maptiles and "RequiredPackGate" not in sources["gate"]:
        errors.append("排除內建 MapTiles 但 RequiredPackGate.cs 不存在"
                      "（首開可能無地圖駕駛）")

    ui_src = sources.get("update_integrity", "")
    m = re.search(r"MinApkBytes\s*=\s*(\d+)L\s*\*\s*1024\s*\*\s*1024\s*;", ui_src)
    if m is None:
        errors.append("UpdateIntegrity.MinApkBytes 找不到（fail-closed）")
    elif int(m.group(1)) > 16:
        errors.append(
            f"MinApkBytes={m.group(1)}MiB 過高：瘦身後 APK 約 31MiB，"
            "下限須 <=16MiB，否則遊戲內更新誤判不完整")
    return errors


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--version-code", type=int, required=True)
    ap.add_argument("--version-name", required=True)
    ap.add_argument("--exclude-maptiles", action="store_true")
    ap.add_argument("--exclude-models", action="store_true")
    ap.add_argument("--audio-removed", action="store_true")
    args = ap.parse_args(argv)
    errors = check(args.version_code, args.version_name,
                   args.exclude_maptiles, args.exclude_models,
                   args.audio_removed)
    if errors:
        print("pack_preflight FAIL:")
        for e in errors:
            print(" -", e)
        return 1
    print(f"pack_preflight PASS: v{args.version_code} ({args.version_name}) "
          f"exclude_maptiles={args.exclude_maptiles} "
          f"exclude_models={args.exclude_models} "
          f"audio_removed={args.audio_removed}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
