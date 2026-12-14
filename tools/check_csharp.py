#!/usr/bin/env python3
"""Unity 授權啟用前的靜態自檢（本機無 dotnet/mcs 時使用）。

檢查：
1. C# 括號平衡（字串/字元/註解感知，含 verbatim 與插值字串近似處理）
2. asmdef JSON 合法、references 指向存在的組件、依賴無環
3. 禁用 API：Newtonsoft/TMPro（未在 manifest）、舊 Input.GetKey、WASD 提示文字
4. 資料契約：83 去46/返45、紅線 25/25、manifest 與 tile 欄位存在
用法：python3 tools/check_csharp.py（在專案根目錄）
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
errors = []
warnings = []


def strip_strings_comments(src):
    out = []
    i, n = 0, len(src)
    while i < n:
        c = src[i]
        two = src[i:i + 2]
        if two == "//":
            j = src.find("\n", i)
            i = n if j < 0 else j
        elif two == "/*":
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
        elif c == '"' or (c in "$@") and i + 1 < n and src[i + 1] in '"$@':
            # 字串（含 $"..."、@"..."、$@"..."）：跳到結尾引號
            verbatim = "@" in src[i:i + 3].split('"')[0]
            j = src.find('"', i)
            j += 1
            while j < n:
                if not verbatim and src[j] == "\\":
                    j += 2
                    continue
                if src[j] == '"':
                    if verbatim and j + 1 < n and src[j + 1] == '"':
                        j += 2
                        continue
                    j += 1
                    break
                j += 1
            out.append('""')
            i = j
        elif c == "'":
            j = i + 1
            while j < n:
                if src[j] == "\\":
                    j += 2
                    continue
                if src[j] == "'":
                    j += 1
                    break
                j += 1
            out.append("' '")
            i = j
        else:
            out.append(c)
            i += 1
    return "".join(out)


def check_braces(path, src):
    code = strip_strings_comments(src)
    pairs = {"{": "}", "(": ")", "[": "]"}
    stack = []
    line = 1
    for ch in code:
        if ch == "\n":
            line += 1
        elif ch in pairs:
            stack.append((ch, line))
        elif ch in pairs.values():
            if not stack or pairs[stack[-1][0]] != ch:
                errors.append(f"{path}: 括號不配對 '{ch}' 約第 {line} 行")
                return
            stack.pop()
    if stack:
        errors.append(f"{path}: 未閉合括號 {stack[-3:]}")


def main():
    cs_files = sorted(ROOT.glob("Assets/**/*.cs"))
    print(f"C# 檔案: {len(cs_files)}")
    total_lines = 0
    for p in cs_files:
        src = p.read_text(encoding="utf-8")
        total_lines += src.count("\n") + 1
        check_braces(p.relative_to(ROOT), src)
        for banned, why in [
            ("Newtonsoft", "未在 Packages/manifest"),
            ("TMPro", "未使用 TMP（CJK 字形）"),
            ("Input.GetKey", "舊輸入 API，改 InputSystem"),
            ("WASD", "畫面不得顯示 WASD 提示（註解除外需人工確認）"),
        ]:
            for m in re.finditer(re.escape(banned), src):
                line_no = src[:m.start()].count("\n") + 1
                line = src.splitlines()[line_no - 1]
                stripped = line.strip()
                if stripped.startswith("//") or stripped.startswith("///") or stripped.startswith("*"):
                    continue  # 註解中提及不算使用
                errors.append(f"{p.relative_to(ROOT)}:{line_no} 禁用 {banned}（{why}）")
        if "TODO" in src:
            warnings.append(f"{p.relative_to(ROOT)} 含 TODO")
    print(f"C# 總行數: {total_lines}")

    # asmdef
    asmdefs = {}
    for p in sorted(ROOT.glob("Assets/**/*.asmdef")):
        try:
            data = json.loads(p.read_text(encoding="utf-8"))
        except Exception as e:
            errors.append(f"{p.relative_to(ROOT)} JSON 錯誤: {e}")
            continue
        asmdefs[data["name"]] = data.get("references", [])
    known_external = {"Unity.InputSystem", "UnityEngine.UI", "UnityEngine.AndroidJNIModule", "glTFast", "UnityEngine.UnityWebRequestModule", "UnityEngine.UnityWebRequestAudioModule"}
    for name, refs in asmdefs.items():
        for r in refs:
            if r not in asmdefs and r not in known_external:
                errors.append(f"asmdef {name} 引用不存在的組件 {r}")
    # 環檢測
    visiting, done = set(), set()

    def dfs(node, trail):
        if node in done:
            return
        if node in visiting:
            errors.append(f"asmdef 依賴環: {' -> '.join(trail + [node])}")
            return
        visiting.add(node)
        for r in asmdefs.get(node, []):
            if r in asmdefs:
                dfs(r, trail + [node])
        visiting.discard(node)
        done.add(node)

    for name in asmdefs:
        dfs(name, [])
    print(f"asmdef: {len(asmdefs)} 個 {sorted(asmdefs)}")

    # namespace 與資料夾對應（粗檢）
    for p in cs_files:
        src = p.read_text(encoding="utf-8")
        m = re.search(r"namespace\s+([\w.]+)", src)
        if not m:
            errors.append(f"{p.relative_to(ROOT)} 無 namespace")

    # 資料契約
    data_root = ROOT / "Assets/StreamingAssets/Data"
    bus = json.loads((data_root / "Routes/bus_83.json").read_text(encoding="utf-8"))
    mrt = json.loads((data_root / "Routes/mrt_red.json").read_text(encoding="utf-8"))
    checks = [
        (len(bus["directions"]["outbound"]["stops"]), 46, "83 去程站數"),
        (len(bus["directions"]["return"]["stops"]), 45, "83 返程站數"),
        (len(mrt["directions"]["south_to_north"]["stops"]), 25, "紅線南→北站數"),
        (len(mrt["directions"]["north_to_south"]["stops"]), 25, "紅線北→南站數"),
    ]
    for got, want, label in checks:
        print(f"資料契約 {label}: {got}（預期 {want}）")
        if got != want:
            errors.append(f"資料契約 {label} {got} != {want}")
    manifest = json.loads((data_root / "MapTiles/manifest.json").read_text(encoding="utf-8"))
    print(f"資料契約 manifest 分塊: {len(manifest['tiles'])}，要素 {manifest['total_feature_count']}")
    tile = json.loads((data_root / "MapTiles/tile_11_-17.json").read_text(encoding="utf-8"))
    cats = {f["category"] for f in tile["features"]}
    print(f"資料契約 範例 tile 分類: {sorted(cats)}，要素 {len(tile['features'])}")

    for w in warnings:
        print("WARN:", w)
    if errors:
        print(f"\nFAIL: {len(errors)} 個錯誤")
        for e in errors:
            print("ERROR:", e)
        return 1
    print("\nPASS: 括號平衡、asmdef 依賴、禁用 API、資料契約皆通過")
    print("注意：此為靜態自檢，不取代 Unity 編譯；授權後請跑 Editor DataSelfTest 與實際建置。")
    return 0


if __name__ == "__main__":
    sys.exit(main())
