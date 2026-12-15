#!/usr/bin/env python3
"""產生 update/version.json（v68 起支援雙包分段升級）。

背景：每版 manifest 先前靠手寫 apkSha256/apkSizeBytes，抄錯一個字
客戶端完整性驗證就永遠失敗（自動更新卡住同類風險）。本工具從本機
APK 實檔計算大小與 SHA-256 寫入，dataPacks 沿用現行 version.json
（資料包版本由 build_data_packs.py / publish 流程管理，不在此改）。

發布形狀（Docs/V68_NOTES.md）：
- 頂層 apkUrl：雙架構過渡包 >50MiB，給不認識 apkVariants 的
  <=v67 客戶端（v65/v66 內含 50MiB 更新下限，跳版直達最新版）。
- apkVariants[slim]：arm64 瘦身包，minClientVersionCode 預設為
  本版版號，給認識分段邏輯的新客戶端之後更新用。

fail-closed 閘門（任一不過即不寫檔）：
- APK 實檔存在、檔名含 v<versionCode>、URL 為 https 且路徑含
  /v<versionCode>/、URL 檔名與本機檔名一致（防 manifest 指到
  另一顆包）。
- versionCode>=67 時頂層包必須 >50MiB（舊版更新下限）。
- slim 包必須小於頂層包（否則分段無意義，多半是拿錯檔）；
  slim 大小 <=50MiB 時 minClientVersionCode 必須 >=77 且宣告
  abis=[arm64-v8a]（v77 前客戶端不查 ABI）。
- 產生後以 verify_publish_manifest.verify() 對暫存 root 全檢，
  PASS 才寫入目標（--dry-run 只印不寫）。

用法：
  python3 tools/make_version_manifest.py --version-code 68 \
    --version-name 7.7 --notes "v68 ..." \
    --universal-apk Builds/Android/KaohsiungSim-universal-v68.apk \
    --universal-url https://github.com/.../releases/download/v68/KaohsiungSim-universal-v68.apk \
    --slim-apk Builds/Android/KaohsiungSim-slim-v68.apk \
    --slim-url https://github.com/.../releases/download/v68/KaohsiungSim-slim-v68.apk
"""
import argparse, datetime, hashlib, json, pathlib, shutil, sys, tempfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
LEGACY_MIN = 50 * 1024 * 1024
SLIM_MIN_CLIENT = 77  # 首個有 ABI 挑包檢查的客戶端版號（v77）；
# v68-v76 認識 variant 但不查 ABI，x86_64 會抓到 arm64 slim
# 安裝後打不開（2026-12-15 使用者雷電實測），slim 必須擋在外


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def check_apk(label, apk_path, url, code):
    """回傳 (size, sha) 或 raise ValueError。"""
    apk_path = pathlib.Path(apk_path)
    if not apk_path.is_file():
        raise ValueError(f"{label}: APK 不存在 {apk_path}")
    if f"v{code}" not in apk_path.name:
        raise ValueError(f"{label}: 檔名不含 v{code}: {apk_path.name}")
    if not url.startswith("https://"):
        raise ValueError(f"{label}: URL 非 https: {url}")
    if f"/v{code}/" not in url:
        raise ValueError(f"{label}: URL 路徑不含 /v{code}/: {url}")
    if url.rsplit("/", 1)[-1] != apk_path.name:
        raise ValueError(
            f"{label}: URL 檔名與本機檔名不一致: {url} vs {apk_path.name}")
    return apk_path.stat().st_size, sha256_of(apk_path)


def build_manifest(code, name, notes, universal, slim, existing,
                   slim_min_client=None, published_at=None):
    """universal/slim: (apk_path, url)；slim 可為 None。
    existing: 現行 version.json dict（沿用 dataPacks）。"""
    if not isinstance(code, int) or code <= 0:
        raise ValueError(f"versionCode 非正整數: {code!r}")
    usize, usha = check_apk("universal", universal[0], universal[1], code)
    if code >= 67 and usize <= LEGACY_MIN:
        raise ValueError(
            f"universal: v{code} 頂層包 {usize} 未超過舊版更新下限 "
            f"{LEGACY_MIN}，v65/v66 用戶跳版會永遠更新失敗")
    manifest = {
        "versionCode": code,
        "versionName": name,
        "apkUrl": universal[1],
        "notes": notes,
        "publishedAt": published_at or datetime.datetime.now(
            datetime.timezone.utc).isoformat(),
        "apkSha256": usha,
        "apkSizeBytes": usize,
    }
    if slim is not None:
        ssize, ssha = check_apk("slim", slim[0], slim[1], code)
        if ssize >= usize:
            raise ValueError(
                f"slim: 瘦身包 {ssize} 不小於頂層包 {usize}，疑似拿錯檔")
        smin = slim_min_client if slim_min_client is not None else max(code, SLIM_MIN_CLIENT)
        if ssize <= LEGACY_MIN and smin < SLIM_MIN_CLIENT:
            raise ValueError(
                f"slim: <=50MiB 的 variant minClientVersionCode={smin} "
                f"< {SLIM_MIN_CLIENT}，會涵蓋不查 ABI 的舊客戶端"
                "（x86_64 抓到 arm64 slim 會打不開）")
        manifest["apkVariants"] = [{
            "id": "slim",
            "minClientVersionCode": smin,
            "abis": ["arm64-v8a"],
            "apkUrl": slim[1],
            "apkSha256": ssha,
            "apkSizeBytes": ssize,
        }]
    if existing and existing.get("dataPacks"):
        manifest["dataPacks"] = existing["dataPacks"]
    return manifest


def verify_manifest(root, manifest):
    """把 manifest 放進暫存 root（沿用真實 catalog/data-packs/包檔
    參照）跑 verify_publish_manifest 全檢，回傳 (errors, warnings)。"""
    sys.path.insert(0, str(ROOT / "tools"))
    import verify_publish_manifest
    with tempfile.TemporaryDirectory() as td:
        troot = pathlib.Path(td)
        (troot / "update").mkdir()
        (troot / "update/version.json").write_text(
            json.dumps(manifest, ensure_ascii=False), encoding="utf-8")
        for name in ("catalog.json", "data-packs.json"):
            src = root / "update" / name
            if src.is_file():
                shutil.copy(src, troot / "update" / name)
        packs = root / "ContentPacks"
        if packs.is_dir():
            (troot / "ContentPacks").symlink_to(packs, target_is_directory=True)
        return verify_publish_manifest.verify(troot)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--version-code", type=int, required=True)
    ap.add_argument("--version-name", required=True)
    ap.add_argument("--notes", required=True)
    ap.add_argument("--universal-apk", required=True)
    ap.add_argument("--universal-url", required=True)
    ap.add_argument("--slim-apk")
    ap.add_argument("--slim-url")
    ap.add_argument("--slim-min-client", type=int)
    ap.add_argument("--root", default=str(ROOT))
    ap.add_argument("--dry-run", action="store_true")
    args = ap.parse_args(argv)
    root = pathlib.Path(args.root)
    if bool(args.slim_apk) != bool(args.slim_url):
        ap.error("--slim-apk 與 --slim-url 必須成對")
    existing = None
    cur = root / "update/version.json"
    if cur.is_file():
        existing = json.loads(cur.read_text(encoding="utf-8"))
        if existing.get("versionCode", 0) > args.version_code:
            raise SystemExit(
                f"現行 version.json 已是 v{existing['versionCode']}，"
                f"拒絕降級產生 v{args.version_code}")
    if args.slim_apk:
        # slim 必須由最終 universal 衍生，否則 variant 客戶端拿到舊程式碼
        sys.path.insert(0, str(pathlib.Path(__file__).parent))
        from check_slim_freshness import compare, entry_hashes
        problems = compare(entry_hashes(args.universal_apk),
                           entry_hashes(args.slim_apk))
        if problems:
            raise SystemExit(
                "FAIL: slim 不是由這顆 universal 衍生（"
                + "; ".join(problems[:5])
                + "），請以 tools/make_slim_apk.sh 從最終 universal 重產 slim")
    try:
        manifest = build_manifest(
            args.version_code, args.version_name, args.notes,
            (args.universal_apk, args.universal_url),
            (args.slim_apk, args.slim_url) if args.slim_apk else None,
            existing, slim_min_client=args.slim_min_client)
    except ValueError as e:
        raise SystemExit(f"FAIL: {e}")
    errors, warnings = verify_manifest(root, manifest)
    for w in warnings:
        print("WARN:", w)
    if errors:
        for e in errors:
            print("FAIL:", e)
        raise SystemExit("verify_publish_manifest 未通過，未寫入")
    text = json.dumps(manifest, ensure_ascii=False, indent=2) + "\n"
    if args.dry_run:
        print(text)
        print("dry-run: verify PASS，未寫入")
        return 0
    cur.write_text(text, encoding="utf-8")
    print(f"wrote {cur}: v{args.version_code} "
          f"universal={manifest['apkSizeBytes']}B"
          + (f" slim={manifest['apkVariants'][0]['apkSizeBytes']}B"
             if "apkVariants" in manifest else "")
          + " verify PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
