#!/usr/bin/env python3
"""資料包增量更新 Linux 自測（v41）。

本地 HTTP 伺服器提供 version.json + ContentPacks/*.zip，跑 Linux player
（KSIM_VERSION_URL / KSIM_PERSISTENT_DIR 覆寫），驗證三情境：
  A 首次：無本機包 -> map+audio 都下載安裝
  B 已有：同版本 -> 全部 SKIP，不下載
  C 升級：只 map 升 v2 -> 只下載 map，audio SKIP
  D 損壞：map v3 sha256 故意錯誤 -> 下載被拒、舊包保留
證據：player.log 的 [DataPack] 行 + installed.json + 解壓檔與來源比對。
用法：python3 tools/datapack_selftest.py（需先完成 Linux 建置）
"""
import functools
import hashlib
import http.server
import json
import os
import pathlib
import shutil
import subprocess
import sys
import threading
import time
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
WORK = ROOT / "Builds/datapack-selftest"
SERVE = WORK / "serve"
PERSIST = WORK / "persistent"
PLAYER = pathlib.Path.home() / "unity-build/Builds/Linux/KaohsiungSim.x86_64"
PORT = 18741


def sha256(p: pathlib.Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def make_map_v2() -> pathlib.Path:
    """map v2：v1 內容 + 一個標記檔，manifest 版本改 2。"""
    src = ROOT / "ContentPacks/map-v1.zip"
    dst = SERVE / "map-v2.zip"
    with zipfile.ZipFile(src) as zin:
        manifest = json.loads(zin.read("manifest.json"))
        names = [n for n in zin.namelist() if n != "manifest.json"]
        payload = {n: zin.read(n) for n in names}
    marker = b'{"datapackSelftest":"map-v2"}'
    payload["Data/selftest-marker.json"] = marker
    # v2 移除一個 v1 檔，驗證 stale 清除（原子安裝備份路徑）
    stale = "Data/MapTiles/tile_-10_-1.json"
    payload.pop(stale, None)
    manifest["files"] = [f for f in manifest["files"] if f["path"] != stale]
    manifest["version"] = 2
    manifest["files"].append({
        "path": "Data/selftest-marker.json", "sizeBytes": len(marker),
        "sha256": hashlib.sha256(marker).hexdigest()})
    manifest["fileCount"] = len(manifest["files"])
    with zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for name in sorted(payload):
            z.writestr(name, payload[name])
        z.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False))
    return dst


def make_map_v4_bad_inner_sha() -> pathlib.Path:
    """map v4：整包 sha 正確，但 manifest 內 marker 的 sha256 故意錯誤，
    驗證逐檔核對拒裝且舊包（v2）完整保留。"""
    src = SERVE / "map-v2.zip"
    dst = SERVE / "map-v4.zip"
    with zipfile.ZipFile(src) as zin:
        manifest = json.loads(zin.read("manifest.json"))
        payload = {n: zin.read(n) for n in zin.namelist() if n != "manifest.json"}
    manifest["version"] = 4
    for f in manifest["files"]:
        if f["path"] == "Data/selftest-marker.json":
            f["sha256"] = "0" * 64
    with zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for name in sorted(payload):
            z.writestr(name, payload[name])
        z.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False))
    return dst


def write_version(map_entry: dict, audio_entry: dict) -> None:
    version = {"versionCode": 41, "versionName": "5.0", "apkUrl": "",
               "notes": "datapack selftest",
               "dataPacks": [map_entry, audio_entry]}
    (SERVE / "version.json").write_text(json.dumps(version, ensure_ascii=False))


def entry(pack_id: str, version: int, zip_path: pathlib.Path,
          sha_override: str = "") -> dict:
    return {"id": pack_id, "version": version,
            "url": f"http://127.0.0.1:{PORT}/{zip_path.name}",
            "sha256": sha_override or sha256(zip_path),
            "sizeBytes": zip_path.stat().st_size}


def run_player(tag: str) -> str:
    log = WORK / f"player-{tag}.log"
    env = dict(os.environ)
    env["DISPLAY"] = ":99"
    env["LIBGL_ALWAYS_SOFTWARE"] = "1"
    env["KSIM_VERSION_URL"] = f"http://127.0.0.1:{PORT}/version.json"
    env["KSIM_PERSISTENT_DIR"] = str(PERSIST)
    for k in list(env):
        if "proxy" in k.lower():
            del env[k]
    proc = subprocess.Popen(
        [str(PLAYER), "-screen-width", "960", "-screen-height", "540",
         "-screen-fullscreen", "0", "-force-glcore",
         "-logFile", str(log)],
        cwd=str(PLAYER.parent), env=env,
        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    deadline = time.time() + 180
    text = ""
    while time.time() < deadline:
        time.sleep(2)
        if log.exists():
            text = log.read_text(errors="replace")
            if "[DataPack] DONE" in text:
                break
        if proc.poll() is not None:
            break
    proc.terminate()
    try:
        proc.wait(timeout=10)
    except subprocess.TimeoutExpired:
        proc.kill()
    lines = [l for l in text.splitlines() if "[DataPack]" in l]
    print(f"--- scenario {tag} ---")
    for l in lines:
        print(l)
    return text


def check(cond: bool, label: str, failures: list) -> None:
    print(("PASS " if cond else "FAIL ") + label)
    if not cond:
        failures.append(label)


def main() -> int:
    if not PLAYER.exists():
        print("Linux player 不存在，先建置", file=sys.stderr)
        return 1
    if WORK.exists():
        shutil.rmtree(WORK)
    SERVE.mkdir(parents=True)
    PERSIST.mkdir(parents=True)
    shutil.copy(ROOT / "ContentPacks/map-v1.zip", SERVE)
    shutil.copy(ROOT / "ContentPacks/audio-v1.zip", SERVE)
    map_v2 = make_map_v2()
    audio1 = entry("audio", 1, SERVE / "audio-v1.zip")

    handler = functools.partial(http.server.SimpleHTTPRequestHandler,
                                directory=str(SERVE))
    server = http.server.ThreadingHTTPServer(("127.0.0.1", PORT), handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    xvfb = subprocess.Popen(["Xvfb", ":99", "-screen", "0", "960x540x24"],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    time.sleep(2)
    failures = []
    try:
        # A 首次下載
        write_version(entry("map", 1, SERVE / "map-v1.zip"), audio1)
        log = run_player("A-first")
        check("INSTALLED map v1" in log, "A map v1 installed", failures)
        check("INSTALLED audio v1" in log, "A audio v1 installed", failures)
        installed = json.loads(
            (PERSIST / "DataPacks/installed.json").read_text())
        check(installed == {"map": 1, "audio": 1},
              f"A installed.json={installed}", failures)
        tile = PERSIST / "DataPacks/Data/MapTiles/manifest.json"
        check(tile.exists() and tile.read_bytes() == (
            ROOT / "Assets/StreamingAssets/Data/MapTiles/manifest.json"
        ).read_bytes(), "A extracted map manifest matches source", failures)
        mp3 = PERSIST / "DataPacks/Audio/r04_next.mp3"
        check(mp3.exists() and mp3.read_bytes() == (
            ROOT / "Assets/Resources/Audio/r04_next.mp3").read_bytes(),
            "A extracted audio matches source", failures)

        # B 已有跳過
        log = run_player("B-skip")
        check("PLAN map v1 SKIP up-to-date" in log, "B map skipped", failures)
        check("PLAN audio v1 SKIP up-to-date" in log, "B audio skipped", failures)
        check("INSTALLED" not in log, "B nothing downloaded", failures)

        # C 只升 map
        write_version(entry("map", 2, map_v2), audio1)
        log = run_player("C-upgrade-map-only")
        check("INSTALLED map v2" in log, "C map v2 installed", failures)
        check("PLAN audio v1 SKIP up-to-date" in log, "C audio skipped", failures)
        check((PERSIST / "DataPacks/Data/selftest-marker.json").exists(),
              "C marker file present", failures)
        check(not (PERSIST / "DataPacks/Data/MapTiles/tile_-10_-1.json").exists(),
              "C stale v1 file removed", failures)
        installed = json.loads(
            (PERSIST / "DataPacks/installed.json").read_text())
        check(installed == {"map": 2, "audio": 1},
              f"C installed.json={installed}", failures)

        # D sha256 錯誤拒裝、舊包保留
        write_version(entry("map", 3, map_v2, sha_override="0" * 64), audio1)
        log = run_player("D-bad-sha")
        check("sha256 不符" in log, "D bad sha rejected", failures)
        check("INSTALLED map v3" not in log, "D v3 not installed", failures)
        installed = json.loads(
            (PERSIST / "DataPacks/installed.json").read_text())
        check(installed.get("map") == 2,
              f"D old map v2 retained {installed}", failures)
        # E 逐檔 sha256 不符拒裝、舊包保留（v42 原子安裝）
        map_v4 = make_map_v4_bad_inner_sha()
        write_version(entry("map", 4, map_v4), audio1)
        log = run_player("E-bad-inner-sha")
        check("檔案 sha256 不符" in log, "E bad inner sha rejected", failures)
        check("INSTALLED map v4" not in log, "E v4 not installed", failures)
        installed = json.loads(
            (PERSIST / "DataPacks/installed.json").read_text())
        check(installed.get("map") == 2,
              f"E old map v2 retained {installed}", failures)
        check((PERSIST / "DataPacks/Data/selftest-marker.json").exists(),
              "E v2 marker still present", failures)
    finally:
        xvfb.terminate()
        server.shutdown()
    print("RESULT:", "ALL PASS" if not failures else f"FAILURES {failures}")
    return 0 if not failures else 1


if __name__ == "__main__":
    raise SystemExit(main())
