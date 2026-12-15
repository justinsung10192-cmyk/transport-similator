#!/usr/bin/env python3
"""pack_preflight 合成情境測試：python3 tools/pack_preflight_test.py"""
import pathlib
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import pack_preflight as pp


def sources(code=66, name="7.5", model=True, audio=True, gate=True,
            min_apk_mib=10):
    return {
        "update_integrity":
            f"public const long MinApkBytes = {min_apk_mib}L * 1024 * 1024;",
        "update_checker": (f"public const int CurrentVersionCode = {code};\n"
                           f'public const string CurrentVersionName = "{name}";'),
        "datapack_paths": (
            f"public const bool BuiltInOldStationModelIncluded = {str(model).lower()};\n"
            f"public const bool BuiltInAudioIncluded = {str(audio).lower()};"),
        "gate": "class RequiredPackGate {}" if gate else "",
    }


CASES = [
    # (說明, kwargs, sources, 應通過)
    ("v66 瘦身1+2 正確組合", dict(exclude_maptiles=True), sources(), True),
    ("忘 bump code（現況 65 打 66）", dict(exclude_maptiles=True),
     sources(code=65, name="7.3"), False),
    ("name 不一致", dict(exclude_maptiles=True), sources(name="7.4"), False),
    ("排除 Models 但常數 true", dict(exclude_maptiles=True, exclude_models=True),
     sources(), False),
    ("排除 Models 且常數 false", dict(exclude_maptiles=True, exclude_models=True),
     sources(model=False), True),
    ("未排除 Models 但常數 false", dict(exclude_maptiles=True),
     sources(model=False), False),
    ("移除音檔但常數 true", dict(exclude_maptiles=True, audio_removed=True),
     sources(), False),
    ("移除音檔且常數 false", dict(exclude_maptiles=True, audio_removed=True),
     sources(audio=False), True),
    ("未移除音檔但常數 false", dict(exclude_maptiles=True),
     sources(audio=False), False),
    ("排除地圖但無閘門", dict(exclude_maptiles=True), sources(gate=False), False),
    ("不排除地圖、無閘門仍可（舊版打包）", dict(), sources(gate=False), True),
    ("常數缺失 fail-closed", dict(exclude_maptiles=True),
     {"update_checker": sources()["update_checker"],
      "datapack_paths": "", "gate": "RequiredPackGate"}, False),
    ("MinApkBytes=50MiB 擋瘦身包（v67 回歸）", dict(exclude_maptiles=True),
     sources(min_apk_mib=50), False),
]


def main():
    failed = 0
    for label, kw, src, should_pass in CASES:
        errors = pp.check(66, "7.5", kw.get("exclude_maptiles", False),
                          kw.get("exclude_models", False),
                          kw.get("audio_removed", False), sources=src)
        ok = (not errors) == should_pass
        print(("PASS" if ok else "FAIL"), label,
              "" if ok else f"-> errors={errors}")
        failed += 0 if ok else 1
    print("ALL PASS" if failed == 0 else f"{failed} FAILED")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
