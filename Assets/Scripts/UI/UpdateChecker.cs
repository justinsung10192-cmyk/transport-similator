using System.Collections;
using System.IO;
using System.Linq;
using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace KaohsiungSim.UI
{
    /// <summary>
    /// v34 遊戲內自動更新：啟動後檢查公開版本端點（GitHub raw version.json），
    /// 有新版跳提示，遊戲內下載 APK 後以自製 ContentProvider 觸發系統安裝
    /// （免 AndroidX FileProvider；需 REQUEST_INSTALL_PACKAGES，manifest 由打包腳本注入）。
    /// 簽名一致才能覆蓋安裝（debug.keystore 固定保存，見 Docs/APK_AUDIT.md）。
    /// 每版發布須同步：CurrentVersionCode、pack 腳本 versionCode、update/version.json。
    /// </summary>
    public class UpdateChecker : MonoBehaviour
    {
        public const int CurrentVersionCode = 35;
        public const string CurrentVersionName = "4.4";
        const string VersionUrl =
            "https://raw.githubusercontent.com/justinsung10192-cmyk/transport-similator/main/update/version.json";

        GameObject panel;
        Text bodyLabel;
        Button updateButton;
        string apkUrl;
        bool busy;

        public void BuildAndCheck()
        {
            Canvas canvas = UiFactory.CreateCanvas("UpdateDialog", 60);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;
            RectTransform box = UiFactory.Rect(root, "UpdateBox",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1080f, 640f));
            var bg = box.gameObject.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.12f, 0.97f);
            panel = box.gameObject;
            bodyLabel = UiFactory.Label(box, "Body", "",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 110f),
                new Vector2(940f, 380f), 46, Color.white);
            updateButton = UiFactory.TextButton(box, "DoUpdate", "立即更新",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-260f, 85f),
                new Vector2(440f, 110f), new Color(0.16f, 0.50f, 0.28f, 0.97f),
                Color.white, 50, OnUpdateClicked);
            UiFactory.TextButton(box, "Later", "稍後",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(260f, 85f),
                new Vector2(440f, 110f), new Color(0.30f, 0.32f, 0.36f, 0.97f),
                Color.white, 50, () => { if (!busy) panel.SetActive(false); });
            panel.SetActive(false);
            StartCoroutine(Check());
        }

        IEnumerator Check()
        {
            // 自測/離線不打擾：失敗靜默（log 留痕）
            using (var req = UnityWebRequest.Get(VersionUrl))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.Log("[Update] check failed: " + req.error);
                    yield break;
                }
                JsonValue root = null;
                try { root = JsonMini.Parse(req.downloadHandler.text); }
                catch (System.Exception e) { Debug.Log("[Update] parse failed: " + e.Message); }
                if (root == null) yield break;
                int latest = (int)root.GetNumber("versionCode", 0);
                apkUrl = root.GetString("apkUrl", null);
                string name = root.GetString("versionName", latest.ToString());
                string notes = root.GetString("notes", "");
                Debug.Log("[Update] current=" + CurrentVersionCode + " latest=" + latest);
                if (latest > CurrentVersionCode && !string.IsNullOrEmpty(apkUrl))
                {
                    bodyLabel.text = "有新版本 v" + name + "（目前 v" + CurrentVersionName + "）\n\n"
                        + notes + "\n\n下載後將開啟系統安裝，資料會保留。";
                    panel.SetActive(true);
                }
            }
        }

        void OnUpdateClicked()
        {
            if (busy || string.IsNullOrEmpty(apkUrl)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            StartCoroutine(DownloadAndInstall());
#else
            bodyLabel.text = "此平台不支援遊戲內更新，請手動下載新版。";
#endif
        }

        IEnumerator DownloadAndInstall()
        {
            busy = true;
            updateButton.interactable = false;
            string path = Path.Combine(Application.persistentDataPath, "update.apk");
            using (var req = UnityWebRequest.Get(apkUrl))
            {
                req.downloadHandler = new DownloadHandlerFile(path);
                req.timeout = 0;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    bodyLabel.text = "下載更新中… " + Mathf.RoundToInt(req.downloadProgress * 100f)
                        + "%\n請勿關閉遊戲";
                    yield return null;
                }
                if (req.result != UnityWebRequest.Result.Success)
                {
                    bodyLabel.text = "下載失敗：" + req.error + "\n請稍後再試。";
                    busy = false;
                    updateButton.interactable = true;
                    yield break;
                }
            }
            bodyLabel.text = "下載完成，開啟系統安裝…";
            yield return null;
            LaunchInstaller();
            busy = false;
            updateButton.interactable = true;
        }

        // 反射呼叫 AndroidJavaClass/Object：asmdef 無法引用 UnityEngine.AndroidJNIModule，
        // 故不直接使用型別（編譯期 CS1069），執行期以反射取得。
        static System.Type JniType(string name)
        {
            return System.Type.GetType("UnityEngine." + name + ", UnityEngine.AndroidJNIModule");
        }
        static object NewJava(string className, params object[] args)
        {
            return System.Activator.CreateInstance(JniType("AndroidJavaObject"),
                Prepend(className, args));
        }
        static object[] Prepend(object first, object[] rest)
        {
            var a = new object[rest.Length + 1]; a[0] = first;
            System.Array.Copy(rest, 0, a, 1, rest.Length); return a;
        }
        static object Call(object target, string method, params object[] args)
        {
            // AndroidJavaObject.Call<T> 為泛型，以 Call(string, object[]) 非泛型版呼叫
            var m = target.GetType().GetMethod("Call",
                new[] { typeof(string), typeof(object[]) });
            return m.Invoke(target, new object[] { method, args });
        }
        static object CallJava(object target, string method, params object[] args)
        {
            var m = target.GetType().GetMethods().FirstOrDefault(x => x.Name == "Call"
                && x.IsGenericMethodDefinition && x.GetParameters().Length == 2);
            return m.MakeGenericMethod(JniType("AndroidJavaObject"))
                .Invoke(target, new object[] { method, args });
        }
        static T Call<T>(object target, string method, params object[] args)
        {
            var m = target.GetType().GetMethod("Call",
                new[] { typeof(string), typeof(object[]) });
            // 泛型 Call<T> 與非泛型同簽名，GetMethod 可能取到泛型定義需 MakeGeneric
            if (m.IsGenericMethodDefinition) m = m.MakeGenericMethod(typeof(T));
            object r = m.Invoke(target, new object[] { method, args });
            return r == null ? default(T) : (T)r;
        }

        void LaunchInstaller()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var playerClass = System.Activator.CreateInstance(
                    JniType("AndroidJavaClass"), "com.unity3d.player.UnityPlayer");
                var getStatic = playerClass.GetType().GetMethods()
                    .FirstOrDefault(m => m.Name == "GetStatic" && m.IsGenericMethodDefinition);
                object activity = getStatic.MakeGenericMethod(JniType("AndroidJavaObject"))
                    .Invoke(playerClass, new object[] { "currentActivity" });
                object pm = CallJava(activity, "getPackageManager");
                bool can = true;
                try { can = Call<bool>(pm, "canRequestPackageInstalls"); }
                catch (System.Exception) { can = true; } // API < 26
                if (!can)
                {
                    bodyLabel.text = "請先允許本遊戲安裝更新，\n開啟設定後回來再按一次立即更新。";
                    object uri = StaticUri("package:" + Application.identifier);
                    object intent = NewJava("android.content.Intent",
                        "android.settings.MANAGE_UNKNOWN_APP_SOURCES", uri);
                    Call(activity, "startActivity", intent);
                    return;
                }
                object apkUri = StaticUri(
                    "content://" + Application.identifier + ".updateprovider/update.apk");
                object view = NewJava("android.content.Intent", "android.intent.action.VIEW");
                CallJava(view, "setDataAndType", apkUri,
                    "application/vnd.android.package-archive");
                CallJava(view, "addFlags", 0x00000001 | 0x10000000);
                Call(activity, "startActivity", view);
            }
            catch (System.Exception e)
            {
                bodyLabel.text = "開啟安裝失敗：" + e.Message;
                Debug.LogError("[Update] install launch failed: " + e);
            }
#endif
        }

        static object StaticUri(string value)
        {
            var uriClass = System.Activator.CreateInstance(
                JniType("AndroidJavaClass"), "android.net.Uri");
            var callStatic = uriClass.GetType().GetMethods()
                .FirstOrDefault(m => m.Name == "CallStatic" && m.IsGenericMethodDefinition
                    && m.GetParameters().Length == 2);
            return callStatic.MakeGenericMethod(JniType("AndroidJavaObject"))
                .Invoke(uriClass, new object[] { "parse", new object[] { value } });
        }
    }
}
