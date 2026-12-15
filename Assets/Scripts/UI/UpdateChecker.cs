using System.Collections;
using System.IO;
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
        public const int CurrentVersionCode = 76;
        public const string CurrentVersionName = "8.5";
        // v63：Cloudflare 穩定端點為主、GitHub raw 備援（任一成功即用）。
        static readonly string[] VersionUrls =
        {
            "https://kaohsiung-sim-update.justinsung1019-2.workers.dev/update/version.json",
            "https://raw.githubusercontent.com/justinsung10192-cmyk/transport-similator/main/update/version.json",
        };

        GameObject panel;
        Text bodyLabel;
        Button updateButton;
        string apkUrl;
        string apkSha256;
        long apkSizeBytes;
        bool busy;
        bool manualCheck;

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

        /// <summary>v68 主頁「檢查更新」手動觸發（無新版也回報）。</summary>
        public void CheckNow()
        {
            if (busy) return;
            manualCheck = true;
            bodyLabel.text = "檢查更新中…";
            panel.SetActive(true);
            StartCoroutine(Check());
        }

        IEnumerator Check()
        {
            // 自測/離線不打擾：失敗靜默（log 留痕）
            JsonValue root = null;
            foreach (string versionUrl in VersionUrls)
            {
                using (var req = UnityWebRequest.Get(versionUrl))
                {
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Debug.Log("[Update] check failed " + versionUrl
                            + ": " + req.error);
                        continue;
                    }
                    try { root = JsonMini.Parse(req.downloadHandler.text); }
                    catch (System.Exception e)
                    { Debug.Log("[Update] parse failed: " + e.Message); }
                    if (root != null) break;
                }
            }
            {
                if (root == null)
                {
                    if (manualCheck)
                    {
                        manualCheck = false;
                        bodyLabel.text = "檢查更新失敗，請確認網路後再試。";
                        panel.SetActive(true);
                    }
                    yield break;
                }
                int latest = (int)root.GetNumber("versionCode", 0);
                // v68 分段升級：依本機版號從 apkVariants 挑包
                // （新版可走瘦身包），挑不到退回頂層過渡包；
                // 舊 manifest 無 variants 時行為與 v67 相同。
                // v55 完整性：舊 manifest 無雜湊/大小時為 null/0，
                // VerifyApkFile 相容放行（見 Core.UpdateIntegrity）。
                string[] abis = SupportedAbis();
                Debug.Log("[Update] abis=" + (abis == null
                    ? "unknown" : string.Join(",", abis)));
                var sel = UpdateVariantLogic.Select(
                    root, CurrentVersionCode, abis);
                apkUrl = sel != null ? sel.ApkUrl : null;
                apkSha256 = sel != null ? sel.ApkSha256 : null;
                apkSizeBytes = sel != null ? sel.ApkSizeBytes : 0;
                if (sel != null && sel.VariantId != null)
                    Debug.Log("[Update] variant=" + sel.VariantId
                        + " size=" + apkSizeBytes);
                string name = root.GetString("versionName", latest.ToString());
                string notes = root.GetString("notes", "");
                Debug.Log("[Update] current=" + CurrentVersionCode + " latest=" + latest);
                if (manualCheck && latest <= CurrentVersionCode)
                {
                    manualCheck = false;
                    bodyLabel.text = "已是最新版本 v" + CurrentVersionName
                        + "（" + CurrentVersionCode + "）。";
                    panel.SetActive(true);
                }
                if (latest > CurrentVersionCode && !string.IsNullOrEmpty(apkUrl))
                {
                    bodyLabel.text = "有新版本 v" + name + "（目前 v" + CurrentVersionName + "）\n\n"
                        + notes + "\n\n下載後將開啟系統安裝，資料會保留。";
                    panel.SetActive(true);
                }
            }
        }

        /// <summary>本機支援 ABI（android.os.Build.SUPPORTED_ABIS，
        /// 如 arm64-v8a / x86_64）；非 Android 或讀取失敗回 null，
        /// 挑包邏輯會因此跳過 ABI 受限的 slim 包退回雙架構包。</summary>
        static string[] SupportedAbis()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var build = new AndroidJavaClass("android.os.Build"))
                    return build.GetStatic<string[]>("SUPPORTED_ABIS");
            }
            catch (System.Exception e)
            {
                Debug.Log("[Update] SUPPORTED_ABIS failed: " + e.Message);
                return null;
            }
#else
            return null;
#endif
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
            // v40 修復卡 0%：Muse 儲存連結經轉址且可能無 Content-Length，
            // Unity downloadProgress 會長時間停在 0。改以 downloadedBytes
            // 顯示 MB 與速度；30 秒無新資料判定停滯中止並可重試。
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                string error = null;
                using (var req = UnityWebRequest.Get(apkUrl))
                {
                    req.downloadHandler = new DownloadHandlerFile(path);
                    req.timeout = 0;
                    req.redirectLimit = 10;
                    var op = req.SendWebRequest();
                    ulong lastBytes = 0;
                    float lastChange = Time.realtimeSinceStartup;
                    float start = lastChange;
                    while (!op.isDone)
                    {
                        ulong bytes = req.downloadedBytes;
                        float now = Time.realtimeSinceStartup;
                        if (bytes != lastBytes)
                        {
                            lastBytes = bytes;
                            lastChange = now;
                        }
                        else if (now - lastChange > 30f)
                        {
                            error = "連線停滯（30 秒無資料）";
                            req.Abort();
                            break;
                        }
                        float mb = bytes / 1048576f;
                        float speed = now > start ? mb / (now - start) : 0f;
                        // v67：總大小以 manifest apkSizeBytes 為準
                        // （v66 瘦身後約 31MB，舊文案寫死約 100MB 誤導）；
                        // 無 Content-Length 時也能算出真實百分比。
                        float progress = req.downloadProgress;
                        if (progress <= 0.001f && apkSizeBytes > 0)
                            progress = Mathf.Clamp01(
                                (float)bytes / apkSizeBytes);
                        string pct = progress > 0.001f
                            ? Mathf.RoundToInt(progress * 100f) + "%"
                            : "連線中";
                        string total = apkSizeBytes > 0
                            ? " / " + (apkSizeBytes / 1048576f)
                                .ToString("0.0")
                            : "";
                        bodyLabel.text = "下載更新中… " + pct
                            + "\n已下載 " + mb.ToString("0.0") + total + " MB（"
                            + speed.ToString("0.0") + " MB/s）"
                            + (attempt > 1 ? "\n第 " + attempt + " 次嘗試" : "")
                            + "\n請勿關閉遊戲";
                        yield return null;
                    }
                    if (error == null && req.result != UnityWebRequest.Result.Success)
                        error = req.error + "（HTTP " + req.responseCode + "）";
                }
                if (error == null)
                {
                    // v55 驗證下載完整：PK 開頭，且 manifest
                    // 有帶 apkSha256/apkSizeBytes 時逐位元組比對，
                    // 避免把錯誤頁/截斷檔送安裝器才失敗。
                    bodyLabel.text = "下載完成，驗證檔案中…";
                    yield return null;
                    error = UpdateIntegrity.VerifyApkFile(
                        path, apkSha256, apkSizeBytes);
                    if (error == null) break;
                }
                Debug.Log("[Update] download attempt " + attempt + " failed: " + error);
                if (attempt == 3)
                {
                    bodyLabel.text = "下載失敗：" + error
                        + "\n請檢查網路後再按一次立即更新。";
                    busy = false;
                    updateButton.interactable = true;
                    yield break;
                }
                bodyLabel.text = "下載中斷（" + error + "），自動重試…";
                yield return new WaitForSeconds(2f);
            }
            bodyLabel.text = "下載完成，開啟系統安裝…";
            yield return null;
            LaunchInstaller();
            busy = false;
            updateButton.interactable = true;
        }

        // v68 真機修復：舊版以反射 Invoke 呼叫 params object[] 方法，
        // IL2CPP binder 將 Object[] 誤轉 AndroidJavaObject[] 拋
        // ArgumentException，安裝 intent 永遠開不起來。改強型別
        // AndroidJavaObject 直接呼叫（asmdef 引用 AndroidJNIModule），
        // 不再經反射傳陣列。
        void LaunchInstaller()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var playerClass = new AndroidJavaClass(
                    "com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity =
                    playerClass.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    bool can = true;
                    try
                    {
                        using (AndroidJavaObject pm =
                            activity.Call<AndroidJavaObject>("getPackageManager"))
                            can = pm.Call<bool>("canRequestPackageInstalls");
                    }
                    catch (System.Exception) { can = true; } // API < 26
                    if (!can)
                    {
                        bodyLabel.text = "請先允許本遊戲安裝更新，\n開啟設定後回來再按一次立即更新。";
                        using (AndroidJavaObject uri =
                            ParseUri("package:" + Application.identifier))
                        using (var intent = new AndroidJavaObject(
                            "android.content.Intent",
                            "android.settings.MANAGE_UNKNOWN_APP_SOURCES", uri))
                            activity.Call("startActivity", intent);
                        return;
                    }
                    using (AndroidJavaObject apkUri = ParseUri(
                        "content://" + Application.identifier
                        + ".updateprovider/update.apk"))
                    using (var view = new AndroidJavaObject(
                        "android.content.Intent", "android.intent.action.VIEW"))
                    {
                        view.Call<AndroidJavaObject>("setDataAndType", apkUri,
                            "application/vnd.android.package-archive");
                        view.Call<AndroidJavaObject>("addFlags",
                            0x00000001 | 0x10000000);
                        activity.Call("startActivity", view);
                    }
                }
            }
            catch (System.Exception e)
            {
                bodyLabel.text = "開啟安裝失敗：" + e.Message;
                Debug.LogError("[Update] install launch failed: " + e);
            }
#endif
        }

        static AndroidJavaObject ParseUri(string value)
        {
            using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                return uriClass.CallStatic<AndroidJavaObject>("parse", value);
        }
    }
}
