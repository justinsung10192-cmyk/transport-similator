#!/usr/bin/env python3
"""發布交易閘門：version.json / catalog.json / data-packs.json 與本機
資料包、APK 連結、線上現行 manifest 的一致性驗證（fail-closed）。

背景（2026-12-15 11:03 輪盤點）：
- tools/publish_cloudflare.py 目前 FILES 順序為 version.json 在前、
  資料包在後，且發布前無一致性檢查：若新版 manifest 先上線而
  map-vN.zip 尚未傳完，客戶端會拿到指向不存在/未完成包的
  manifest，下載失敗（自動更新卡住的同類風險）。
- 本工具先以獨立閘門落地（不改主對話使用中的發布腳本）：
  發布前跑本工具全 PASS 才發布；發布順序應改為
  packs -> catalog -> version.json 最後（見 Docs/APK_SLIMMING.md
  11:03 輪紀錄，待主對話淨空作業告一段落後接線）。

檢查項：
1. version.json：versionCode 正整數、apkUrl 為 https 且路徑含
   /v<versionCode>/ 與檔名含 v<versionCode>（防 manifest 指到舊版
   APK）、無佔位字串、apkSha256/apksize 格式（若有）。
2. dataPacks：id 不重複、version>=1、url https 且檔名為
   <id>-v<version>.zip、本機 ContentPacks/<檔名> 存在且
   size/sha256 與 manifest 逐位元一致。
3. update/data-packs.json 片段：凡 version.json 引用的 id，
   片段的 version/size/sha 必須一致（防產包後忘了同步 manifest）。
4. catalog.json：pack id 不重複、dependencies 皆存在、
   downloadUrl（若有）檔名須存在於 ContentPacks。
5. 舊版更新下限：v65/v66 內含 50MiB MinApkBytes，v67 修復；
   但跳過 v67 的舊用戶會直接被提示最新版，故 v67 起每一版
   apkSizeBytes 都必須 >50MiB（雙架構過渡），直到有分段
   升級機制為止，否則瘦身版會讓落後用戶永遠更新失敗。
6. 線上防降級（--live 或 --live-json）：線上 versionCode 不得
   大於本機（防舊 manifest 蓋掉新版）；同版時 apkUrl 與
   dataPacks 必須與本機一致。--live 另 HEAD 檢查 apkUrl 的
   Content-Length 與 apkSizeBytes 一致（若有）。

用法:
  python3 tools/verify_publish_manifest.py [--root DIR]
      [--live] [--live-json FILE]
離開碼 0 = PASS（可有 WARN），1 = FAIL。
"""
import argparse, hashlib, json, pathlib, re, sys, urllib.request

LIVE_VERSION_URL = ("https://kaohsiung-sim-update.justinsung1019-2"
                    ".workers.dev/update/version.json")
PLACEHOLDERS = ("待上傳", "TODO", "PLACEHOLDER", "<", ">")
# v65/v66 客戶端 UpdateIntegrity 下限；v67 修復，但落後用戶跳版
# 直達最新版，之後每一版仍須超過此下限（見模組 docstring 第 5 點）。
LEGACY_UPDATE_MIN_APK_BYTES = 50 * 1024 * 1024
LEGACY_FLOOR_FIRST_FIXED_VERSION = 67


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def load_json(path, errors, label):
    try:
        return json.loads(pathlib.Path(path).read_text(encoding="utf-8"))
    except FileNotFoundError:
        errors.append(f"{label}: 檔案不存在 {path}")
    except json.JSONDecodeError as e:
        errors.append(f"{label}: JSON 解析失敗 {e}")
    return None


def verify(root, live_manifest=None):
    """回傳 (errors, warnings)。root 為專案根目錄。"""
    root = pathlib.Path(root)
    errors, warnings = [], []
    version = load_json(root / "update/version.json", errors, "version.json")
    if version is None:
        return errors, warnings

    code = version.get("versionCode")
    if not isinstance(code, int) or code <= 0:
        errors.append(f"version.json: versionCode 非正整數: {code!r}")
        code = None
    apk_url = version.get("apkUrl") or ""
    if not apk_url.startswith("https://"):
        errors.append(f"version.json: apkUrl 非 https: {apk_url!r}")
    if any(p in apk_url for p in PLACEHOLDERS):
        errors.append(f"version.json: apkUrl 含佔位字串: {apk_url!r}")
    if code is not None and apk_url:
        if f"/v{code}/" not in apk_url:
            errors.append(
                f"version.json: apkUrl 路徑不含 /v{code}/（可能指到舊版）: {apk_url}")
        filename = apk_url.rsplit("/", 1)[-1]
        if f"v{code}" not in filename:
            errors.append(
                f"version.json: apkUrl 檔名不含 v{code}: {filename}")
    apk_sha = version.get("apkSha256")
    if apk_sha is not None and not re.fullmatch(r"[0-9a-f]{64}", apk_sha or ""):
        errors.append("version.json: apkSha256 格式錯誤")
    apk_size = version.get("apkSizeBytes")
    if apk_size is not None and (not isinstance(apk_size, int) or apk_size <= 0):
        errors.append(f"version.json: apkSizeBytes 非正整數: {apk_size!r}")
    if apk_sha is None or apk_size is None:
        warnings.append("version.json: 缺 apkSha256/apkSizeBytes，"
                        "客戶端無法驗證 APK 完整性")
    if code is not None and code >= LEGACY_FLOOR_FIRST_FIXED_VERSION:
        if not isinstance(apk_size, int) or \
                apk_size <= LEGACY_UPDATE_MIN_APK_BYTES:
            errors.append(
                f"version.json: v{code} apkSizeBytes={apk_size!r} 未超過"
                f"舊版更新下限 {LEGACY_UPDATE_MIN_APK_BYTES}：v65/v66 "
                "用戶跳版直達此版會誤判下載不完整、永遠更新失敗；"
                "須用 >50MiB 雙架構過渡包（或先做分段升級機制）")

    # v68 分段升級 apkVariants：頂層 apkUrl 永遠是舊客戶端（不認識
    # variants）的 >50MiB 過渡包（上方下限閘門不變）；variant 只給
    # 認識分段邏輯的新客戶端。涵蓋 <=66 的 variant 若瘦身，舊邏輯
    # 客戶端雖不會挑它，但範圍宣告本身就是發布錯誤，fail-closed。
    variants = version.get("apkVariants") or []
    if not isinstance(variants, list):
        errors.append("apkVariants: 非陣列")
        variants = []
    seen_vids, ranges = set(), []
    for var in variants:
        if not isinstance(var, dict):
            errors.append(f"apkVariants: 非物件 {var!r}")
            continue
        vid = var.get("id")
        if not vid or vid in seen_vids:
            errors.append(f"apkVariants: id 缺失或重複 {vid!r}")
        seen_vids.add(vid)
        vmin = var.get("minClientVersionCode", 0)
        vmax = var.get("maxClientVersionCode")
        if not isinstance(vmin, int) or vmin < 0:
            errors.append(f"apkVariants[{vid}]: minClientVersionCode "
                          f"非非負整數: {vmin!r}")
            continue
        if vmax is not None and (not isinstance(vmax, int) or vmax < vmin):
            errors.append(f"apkVariants[{vid}]: maxClientVersionCode "
                          f"小於 min 或非整數: {vmax!r}")
            continue
        ranges.append((vmin, vmax if vmax is not None else 1 << 30, vid))
        vurl = var.get("apkUrl") or ""
        if not vurl.startswith("https://"):
            errors.append(f"apkVariants[{vid}]: apkUrl 非 https: {vurl!r}")
        elif code is not None and (f"/v{code}/" not in vurl
                                   or f"v{code}" not in
                                   vurl.rsplit("/", 1)[-1]):
            errors.append(f"apkVariants[{vid}]: apkUrl 未指向 v{code}: {vurl}")
        if not re.fullmatch(r"[0-9a-f]{64}", var.get("apkSha256") or ""):
            errors.append(f"apkVariants[{vid}]: apkSha256 缺失或格式錯誤"
                          "（variant 必須可驗證）")
        vsize = var.get("apkSizeBytes")
        if not isinstance(vsize, int) or vsize <= 0:
            errors.append(f"apkVariants[{vid}]: apkSizeBytes 非正整數: "
                          f"{vsize!r}")
        elif vsize <= LEGACY_UPDATE_MIN_APK_BYTES and vmin < 77:
            # v68-v76 認識 variant 但不查 ABI：x86_64（雷電）會抓到
            # arm64 slim、缺 x86_64 libil2cpp 打不開（2026-12-15
            # 使用者實測）。瘦身 variant 只能給 v77+（有 ABI 檢查）。
            errors.append(
                f"apkVariants[{vid}]: 涵蓋 v{vmin} 起的舊客戶端但大小 "
                f"{vsize} 未超過舊版下限 {LEGACY_UPDATE_MIN_APK_BYTES}，"
                "瘦身 variant 的 minClientVersionCode 必須 >=77"
                "（v77 前客戶端不查 ABI，x86_64 會抓到 arm64 包）")
        if vsize is not None and isinstance(vsize, int) and \
                vsize <= LEGACY_UPDATE_MIN_APK_BYTES:
            abis = var.get("abis")
            if not isinstance(abis, list) or not abis or \
                    not all(isinstance(a, str) and a for a in abis):
                errors.append(
                    f"apkVariants[{vid}]: 瘦身 variant 必須宣告 abis"
                    "（如 [\"arm64-v8a\"]），否則 v77+ 客戶端無從"
                    "判斷架構相容性")
    ranges.sort()
    for (a_min, a_max, a_id), (b_min, b_max, b_id) in \
            zip(ranges, ranges[1:]):
        if b_min <= a_max:
            errors.append(f"apkVariants: 範圍重疊 {a_id!r} 與 {b_id!r}"
                          "（挑包將不確定）")

    packs = version.get("dataPacks") or []
    seen_ids = set()
    pack_by_id = {}
    for p in packs:
        pid, pver = p.get("id"), p.get("version")
        if pid in seen_ids:
            errors.append(f"dataPacks: id 重複 {pid!r}")
        seen_ids.add(pid)
        pack_by_id[pid] = p
        if not isinstance(pver, int) or pver < 1:
            errors.append(f"dataPacks[{pid}]: version 非正整數: {pver!r}")
            continue
        url = p.get("url") or ""
        expect_name = f"{pid}-v{pver}.zip"
        if not url.startswith("https://"):
            errors.append(f"dataPacks[{pid}]: url 非 https: {url!r}")
        elif url.rsplit("/", 1)[-1] != expect_name:
            errors.append(
                f"dataPacks[{pid}]: url 檔名應為 {expect_name}: {url}")
        local = root / "ContentPacks" / expect_name
        if not local.exists():
            errors.append(f"dataPacks[{pid}]: 本機包不存在 {local}")
            continue
        if p.get("sizeBytes") != local.stat().st_size:
            errors.append(
                f"dataPacks[{pid}]: sizeBytes {p.get('sizeBytes')} != "
                f"本機 {local.stat().st_size}")
        if p.get("sha256") != sha256_of(local):
            errors.append(f"dataPacks[{pid}]: sha256 與本機包不一致")

    frag_path = root / "update/data-packs.json"
    if frag_path.exists():
        frag = load_json(frag_path, errors, "data-packs.json") or {}
        frag_by_id = {p.get("id"): p for p in frag.get("dataPacks") or []}
        for pid, p in pack_by_id.items():
            f = frag_by_id.get(pid)
            if f is None:
                errors.append(f"data-packs.json: 缺 version.json 引用的 {pid!r}")
                continue
            for key in ("version", "sizeBytes", "sha256"):
                if f.get(key) != p.get(key):
                    errors.append(
                        f"data-packs.json[{pid}].{key}={f.get(key)!r} != "
                        f"version.json {p.get(key)!r}")
    else:
        warnings.append("update/data-packs.json 不存在，略過片段一致性檢查")

    catalog_path = root / "update/catalog.json"
    if catalog_path.exists():
        catalog = load_json(catalog_path, errors, "catalog.json") or {}
        cpacks = catalog.get("packs") or []
        cids = [p.get("id") for p in cpacks]
        if len(cids) != len(set(cids)):
            errors.append("catalog.json: pack id 重複")
        for p in cpacks:
            for dep in p.get("dependencies") or []:
                if dep not in cids:
                    errors.append(
                        f"catalog.json[{p.get('id')}]: dependency 不存在 {dep!r}")
            durl = p.get("downloadUrl")
            if durl:
                name = durl.rsplit("/", 1)[-1]
                if not (root / "ContentPacks" / name).exists():
                    errors.append(
                        f"catalog.json[{p.get('id')}]: downloadUrl 檔名 "
                        f"{name} 不在本機 ContentPacks")
    else:
        warnings.append("update/catalog.json 不存在，略過目錄檢查")

    # 發布順序警告：publish_cloudflare FILES 中 version.json 應最後
    pub = root / "tools/publish_cloudflare.py"
    if pub.exists():
        text = pub.read_text(encoding="utf-8", errors="ignore")
        files_block = re.search(r"FILES\s*=\s*\{(.*?)\n\}", text, re.S)
        if files_block:
            keys = re.findall(r'"([^"]+)"\s*:', files_block.group(1))
            if "update/version.json" in keys and keys[-1] != "update/version.json":
                warnings.append(
                    "publish_cloudflare.py FILES 順序 version.json 不在最後"
                    f"（現順序 {keys}）：manifest 可能先於資料包上線，"
                    "應改 packs -> catalog -> version.json")

    if live_manifest is not None and code is not None:
        live_code = live_manifest.get("versionCode")
        if isinstance(live_code, int) and live_code > code:
            errors.append(
                f"防降級: 線上 versionCode {live_code} > 本機 {code}，"
                "發布將把客戶端 manifest 降版")
        elif live_code == code:
            if live_manifest.get("apkUrl") != apk_url:
                errors.append("同版但線上 apkUrl 與本機不一致")
            live_packs = {p.get("id"): p
                          for p in live_manifest.get("dataPacks") or []}
            for pid, p in pack_by_id.items():
                lp = live_packs.get(pid)
                if lp is None:
                    errors.append(f"同版但線上 dataPacks 缺 {pid!r}")
                elif (lp.get("version"), lp.get("sha256")) != \
                        (p.get("version"), p.get("sha256")):
                    errors.append(
                        f"同版但線上 dataPacks[{pid}] version/sha 與本機不一致")
    return errors, warnings


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=str(
        pathlib.Path(__file__).resolve().parent.parent))
    ap.add_argument("--live", action="store_true",
                    help="抓線上 version.json 做防降級 + apkUrl HEAD 檢查")
    ap.add_argument("--live-json", help="以本機檔案代替線上 manifest（測試用）")
    args = ap.parse_args()

    live = None
    if args.live_json:
        live = json.loads(pathlib.Path(args.live_json).read_text(encoding="utf-8"))
    elif args.live:
        # Cloudflare 會擋 urllib 預設 UA（403，2026-12-15 實測）
        req = urllib.request.Request(
            LIVE_VERSION_URL, headers={"User-Agent": "KaohsiungSim-verify/1.0"})
        with urllib.request.urlopen(req, timeout=30) as r:
            live = json.loads(r.read().decode("utf-8"))
        print(f"live versionCode={live.get('versionCode')} "
              f"apkUrl={live.get('apkUrl')}")

    errors, warnings = verify(args.root, live)
    for w in warnings:
        print("WARN:", w)
    for e in errors:
        print("FAIL:", e)

    if args.live and not errors:
        version = json.loads((pathlib.Path(args.root) /
                              "update/version.json").read_text(encoding="utf-8"))
        req = urllib.request.Request(
            version["apkUrl"], method="HEAD",
            headers={"User-Agent": "KaohsiungSim-verify/1.0"})
        with urllib.request.urlopen(req, timeout=60) as r:
            length = r.headers.get("Content-Length")
            print(f"apkUrl HEAD {r.status} Content-Length={length} "
                  f"final={r.geturl()}")
            if version.get("apkSizeBytes") and \
                    int(length or -1) != version["apkSizeBytes"]:
                print("FAIL: apkUrl Content-Length != apkSizeBytes")
                return 1
    print("RESULT:", "FAIL" if errors else "PASS",
          f"({len(errors)} errors, {len(warnings)} warnings)")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
