#!/usr/bin/env python3
"""增量更新資料包打包（Docs/INCREMENTAL_UPDATE_DESIGN.md）。

產出 ContentPacks/map-v<N>.zip、audio-v<N>.zip：
- map 包：Assets/StreamingAssets/Data/** -> zip 內 Data/**（不含 .meta）
- audio 包：Assets/Resources/Audio/*.mp3 -> zip 內 Audio/*.mp3
每包含 manifest.json（id/version/檔案清單含每檔 sha256 與大小）。
zip 為 deterministic（排序、固定時間戳），同內容同 sha256。
同時寫 update/data-packs.json（version.json 的 dataPacks 片段，url 待託管填入）。

用法：python3 tools/build_data_packs.py [mapVersion] [audioVersion]（預設 1 1）
注意：audio 包含真人廣播錄音，不得上公開 GitHub（見 AnnouncementPlayer 註解）。
"""
import hashlib
import json
import pathlib
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
FIXED_DATE = (2026, 12, 15, 0, 0, 0)


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def build_pack(pack_id: str, version: int, files: list[tuple[str, pathlib.Path]],
               out_name: str) -> dict:
    entries = []
    payload = []
    for arc, src in sorted(files):
        data = src.read_bytes()
        entries.append({"path": arc, "sizeBytes": len(data),
                        "sha256": sha256_bytes(data)})
        payload.append((arc, data))
    manifest = {"id": pack_id, "version": version, "fileCount": len(entries),
                "files": entries}
    out = ROOT / "ContentPacks" / out_name
    out.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for arc, data in payload:
            info = zipfile.ZipInfo(arc, FIXED_DATE)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            z.writestr(info, data)
        info = zipfile.ZipInfo("manifest.json", FIXED_DATE)
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = 0o644 << 16
        z.writestr(info, json.dumps(manifest, ensure_ascii=False, indent=1))
    blob = out.read_bytes()
    result = {"id": pack_id, "version": version, "file": out_name,
              "sizeBytes": len(blob), "sha256": sha256_bytes(blob),
              "fileCount": len(entries), "url": ""}
    print(f"{out_name}: {len(entries)} files, {len(blob)} bytes, "
          f"sha256={result['sha256']}")
    return result


def main() -> int:
    map_v = int(sys.argv[1]) if len(sys.argv) > 1 else 1
    audio_v = int(sys.argv[2]) if len(sys.argv) > 2 else 1
    data_root = ROOT / "Assets/StreamingAssets/Data"
    map_files = [("Data/" + str(p.relative_to(data_root)), p)
                 for p in data_root.rglob("*")
                 if p.is_file() and not p.name.endswith(".meta")]
    audio_root = ROOT / "Assets/Resources/Audio"
    audio_files = [("Audio/" + p.name, p) for p in audio_root.glob("*.mp3")]
    if not map_files or not audio_files:
        print("ERROR: map/audio 來源為空", file=sys.stderr)
        return 1
    packs = [build_pack("map", map_v, map_files, f"map-v{map_v}.zip"),
             build_pack("audio", audio_v, audio_files, f"audio-v{audio_v}.zip")]
    fragment = {"dataPacks": packs}
    (ROOT / "update/data-packs.json").write_text(
        json.dumps(fragment, ensure_ascii=False, indent=2) + "\n")
    print("wrote update/data-packs.json（url 待託管後填入）")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
