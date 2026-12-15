#!/usr/bin/env python3
"""v68 回歸閘門：安裝 intent 不得再以反射傳 params 陣列。

真機 bug（2026-12-15 平板）：反射 Invoke 呼叫 AndroidJavaObject
params object[] 方法時 IL2CPP binder 將 Object[] 誤轉
AndroidJavaObject[]，拋 ArgumentException，安裝永遠開不起來。
本檢查掃描全部 Scripts：禁止反射 JNI 呼叫模式，要求
UpdateChecker 使用強型別 AndroidJavaObject 且 asmdef 引用模組。
"""
import pathlib, re, sys
ROOT = pathlib.Path(__file__).resolve().parent.parent
fails = []
for cs in (ROOT / "Assets/Scripts").rglob("*.cs"):
    s = cs.read_text(errors="ignore")
    for pat, why in [
        (r"Activator\.CreateInstance\([^)]*JniType", "反射建構 JNI 物件"),
        (r"MakeGenericMethod\([^)]*AndroidJava", "反射泛型 JNI 呼叫"),
        (r"\.Invoke\([^)]*new object\[\] \{ method", "反射 Invoke 傳 params 陣列"),
        (r"Type\.GetType\(\"UnityEngine\.\" \+", "反射取得 JNI 型別"),
    ]:
        if re.search(pat, s):
            fails.append(f"{cs.relative_to(ROOT)}: {why}（{pat}）")
uc = (ROOT / "Assets/Scripts/UI/UpdateChecker.cs").read_text()
for need in ['new AndroidJavaClass(', 'GetStatic<AndroidJavaObject>("currentActivity")',
             'Call<AndroidJavaObject>("setDataAndType"',
             'activity.Call("startActivity", view)',
             'CallStatic<AndroidJavaObject>("parse"']:
    if need not in uc:
        fails.append(f"UpdateChecker 缺強型別呼叫: {need}")
asm = (ROOT / "Assets/Scripts/UI/KaohsiungSim.UI.asmdef").read_text()
if "UnityEngine.AndroidJNIModule" not in asm:
    fails.append("UI asmdef 未引用 UnityEngine.AndroidJNIModule")
if fails:
    print("FAIL"); [print(" -", f) for f in fails]; sys.exit(1)
print("update_installer_static_test PASS")
