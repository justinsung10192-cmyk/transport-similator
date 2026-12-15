#!/bin/bash
# v69 起雙包發布管線（分段升級，見 Docs/V68_NOTES.md）：
#   universal（>50MiB 雙架構，給 <=v67 舊客戶端走頂層 apkUrl）
#   + slim（arm64 ~32MB，apkVariants[minClientVersionCode=68]，給 v68+）
# 一條指令串起：universal 閘門 -> 產 slim -> 新鮮度檢查 -> slim 閘門
# -> 雙包 manifest 產生（含 verify 全檢）。任一步失敗即停（fail-closed），
# 不會產生指向過期/缺失 slim 的 manifest。
# 前置：pack_apk_v<code>.sh 已產出 universal 定版包（定版後勿再重打包，
#       否則 slim 會過期——本腳本每次都重產 slim，可安全重跑）。
# 用法: release_dual_package.sh <versionCode> <versionName> <notes> [--dry-run]
#   --dry-run：slim 產到暫存、manifest 只印不寫（驗證管線用，不動發布狀態）
# 之後手動步驟（順序不可換）：兩包同上 GitHub Release v<code>，
# 確認兩資產皆可下載後，才發布 update/version.json（Cloudflare+GitHub）。
set -euo pipefail
CODE=${1:?usage: release_dual_package.sh <versionCode> <versionName> <notes> [--dry-run]}
NAME=${2:?usage: release_dual_package.sh <versionCode> <versionName> <notes> [--dry-run]}
NOTES=${3:?usage: release_dual_package.sh <versionCode> <versionName> <notes> [--dry-run]}
DRY=""
if [ "${4:-}" = "--dry-run" ]; then DRY="--dry-run"; elif [ -n "${4:-}" ]; then
  echo "FAIL: unknown arg $4" >&2; exit 1; fi
if [ "$CODE" -lt 69 ] && [ -z "$DRY" ]; then
  echo "FAIL: 雙包分段發布自 v69 起（v68 客戶端才認識 apkVariants）；code=$CODE" >&2
  exit 1
fi
ROOT=~/workspace/unity-kaohsiung-sim
UNIVERSAL=$ROOT/Builds/Android/KaohsiungSim-universal-v$CODE.apk
test -f "$UNIVERSAL" || { echo "FAIL: universal 不存在，先跑 pack_apk_v$CODE.sh: $UNIVERSAL" >&2; exit 1; }

echo "== 1/5 universal 閘門（雙架構 + >50MiB）"
python3 "$ROOT/tools/verify_apk_package.py" "$UNIVERSAL" \
  --allow-x86-64 --min-size-bytes 52428800

if [ -n "$DRY" ]; then
  W=$(mktemp -d /tmp/ksim-dual.XXXXXX); trap 'rm -rf "$W"' EXIT
  SLIM=$W/KaohsiungSim-slim-v$CODE.apk
else
  SLIM=$ROOT/Builds/Android/KaohsiungSim-slim-v$CODE.apk
fi
echo "== 2/5 由 universal 定版產 slim: $SLIM"
bash "$ROOT/tools/make_slim_apk.sh" "$UNIVERSAL" "$SLIM"

echo "== 3/5 slim 新鮮度（與 universal 逐位元一致，防舊程式碼）"
python3 "$ROOT/tools/check_slim_freshness.py" "$UNIVERSAL" "$SLIM"

echo "== 4/5 slim 閘門（arm64-only）"
python3 "$ROOT/tools/verify_apk_package.py" "$SLIM"

echo "== 5/5 雙包 manifest（頂層 universal + apkVariants[slim min=68]）"
BASE=https://github.com/justinsung10192-cmyk/transport-similator/releases/download/v$CODE
python3 "$ROOT/tools/make_version_manifest.py" \
  --version-code "$CODE" --version-name "$NAME" --notes "$NOTES" \
  --universal-apk "$UNIVERSAL" \
  --universal-url "$BASE/KaohsiungSim-universal-v$CODE.apk" \
  --slim-apk "$SLIM" \
  --slim-url "$BASE/KaohsiungSim-slim-v$CODE.apk" \
  --slim-min-client 68 $DRY

echo "OK dual package v$CODE ($NAME)${DRY:+ [dry-run，未寫 manifest]}"
echo "下一步（順序不可換）：1) 兩包同上 GitHub Release v$CODE"
echo "  2) 確認兩資產 URL 皆 200/302 可下載  3) 才發布 version.json"
sha256sum "$UNIVERSAL" "$SLIM"
