using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using KaohsiungSim.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace KaohsiungSim.Content
{
    /// <summary>
    /// 增量資料包更新（v41）：啟動檢查 version.json 的 dataPacks，
    /// 缺失/過舊才下載對應包（map/audio 獨立），sha256 驗證後解壓至
    /// persistentDataPath/DataPacks；載入優先序見 Core.DataPackPaths。
    /// 非阻塞：下載期間遊戲用內建/舊資料包照常遊玩，新包下次啟動生效；
    /// 離線或失敗靜默保留舊包。程式 APK 更新仍走 UI.UpdateChecker。
    /// KSIM_VERSION_URL 環境變數僅供本機自測覆寫端點。
    /// </summary>
    public class DataPackManager : MonoBehaviour
    {
        // v63：Cloudflare 穩定端點為主、GitHub raw 備援。
        public const string DefaultVersionUrl =
            "https://kaohsiung-sim-update.justinsung1019-2.workers.dev/update/version.json";
        public const string FallbackVersionUrl =
            "https://raw.githubusercontent.com/justinsung10192-cmyk/transport-similator/main/update/version.json";

        /// <summary>狀態文字（下載進度/完成）；空字串表示隱藏。</summary>
        public event Action<string> StatusChanged;
        public bool Finished { get; private set; }
        public int InstalledThisRun { get; private set; }
        /// <summary>必要包閘門用：version.json 兩端點皆不可達。</summary>
        public bool CheckFailed { get; private set; }
        /// <summary>必要包閘門用：map 包下載/驗證/安裝最終失敗。</summary>
        public bool MapDownloadFailed { get; private set; }
        /// <summary>必要包閘門用：本輪已安裝 map 包（可立即重載 manifest）。</summary>
        public bool MapInstalledThisRun { get; private set; }

        int appVersionCode;
        bool catalogFetched;

        /// <summary>appVersionCode 由 App 層傳入（Content 不反向依賴 UI 的 UpdateChecker）。</summary>
        public void StartCheck(int versionCode = 0)
        {
            appVersionCode = versionCode;
            Finished = false;
            CheckFailed = false;
            MapDownloadFailed = false;
            MapInstalledThisRun = false;
            StartCoroutine(CheckAndUpdate());
        }

        /// <summary>閘門重試：上一輪結束後才可重新檢查（防重複下載）。</summary>
        public void Retry()
        {
            if (!Finished) return;
            StartCheck(appVersionCode);
        }

        void SetStatus(string text)
        {
            if (StatusChanged != null) StatusChanged(text);
        }

        IEnumerator CheckAndUpdate()
        {
            string envUrl = Environment.GetEnvironmentVariable("KSIM_VERSION_URL");
            string[] urls = string.IsNullOrEmpty(envUrl)
                ? new[] { DefaultVersionUrl, FallbackVersionUrl }
                : new[] { envUrl };
            foreach (string u in urls)
            {
                catalogFetched = false;
                yield return CheckCatalog(u);
                if (catalogFetched) break;
            }
            string json = null;
            foreach (string url in urls)
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    { json = req.downloadHandler.text; break; }
                    Debug.Log("[DataPack] CHECK failed " + url
                        + " (offline?): " + req.error);
                }
            }
            if (json == null) { CheckFailed = true; Finished = true; yield break; }

            List<RemoteDataPack> remote;
            try { remote = DataPackLogic.ParseRemotePacks(json); }
            catch (Exception e)
            {
                Debug.Log("[DataPack] CHECK parse failed: " + e.Message);
                CheckFailed = true;
                Finished = true;
                yield break;
            }
            string root = DataPackPaths.Root;
            var installed = DataPackLogic.ReadInstalled(root);
            var decisions = new List<string>();
            var plan = DataPackLogic.PlanDownloads(remote, installed, decisions);
            foreach (string d in decisions) Debug.Log("[DataPack] PLAN " + d);
            if (plan.Count == 0)
            {
                Debug.Log("[DataPack] DONE nothing-to-download");
                // catalog 階段可能已裝 DLC（InstalledThisRun>0），狀態文字保留
                if (InstalledThisRun > 0)
                    SetStatus("資料包已更新（" + InstalledThisRun + " 包），下次啟動生效");
                Finished = true;
                yield break;
            }

            foreach (var pack in plan)
            {
                bool ok = false;
                yield return DownloadVerifyInstall(pack, root, r => ok = r);
                if (ok)
                {
                    installed[pack.Id] = pack.Version;
                    DataPackLogic.WriteInstalled(root, installed);
                    InstalledThisRun++;
                    if (pack.Id == "map") MapInstalledThisRun = true;
                }
                else if (pack.Id == "map") MapDownloadFailed = true;
            }
            Debug.Log("[DataPack] DONE installed=" + InstalledThisRun
                      + "/" + plan.Count);
            if (InstalledThisRun > 0)
                SetStatus("資料包已更新（" + InstalledThisRun + " 包），下次啟動生效");
            else
                SetStatus("");
            Finished = true;
        }

        /// <summary>
        /// DLC catalog 檢查與下載執行（v44 規劃、v45 執行）：抓 catalog.json、
        /// 註冊內建包、讀本機權益，ContentPlanner 規劃後依拓撲序逐包下載
        /// 至 ContentPacks（複用 v41 下載紀律 + v42 原子安裝，zip 檔案須在
        /// "&lt;packId&gt;/" 前綴下）。依賴包失敗則被依賴者連帶跳過；
        /// 成功逐包寫 installed.json（下次啟動規劃才知道已裝）。
        /// map/audio 仍走下方 dataPacks 路徑，兩路徑包 id 不重疊、不重複下載。
        /// 離線/解析失敗靜默跳過，不影響遊玩與資料包更新。
        /// </summary>
        IEnumerator CheckCatalog(string versionUrl)
        {
            string catalogUrl = CatalogLogic.CatalogUrlFor(versionUrl);
            if (catalogUrl == null) yield break;
            string json = null;
            using (var req = UnityWebRequest.Get(catalogUrl))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    json = req.downloadHandler.text;
                else
                    Debug.Log("[Catalog] CHECK failed (offline?): " + req.error);
            }
            if (json == null) yield break;
            catalogFetched = true;
            List<ContentPack> downloads;
            int remoteCount, entitlementCount;
            try
            {
                ContentRegistry.RegisterBuiltIns();
                var remote = ContentRegistry.ParseCatalog(json);
                var entitlementProblems = new List<string>();
                var entitlements = CatalogLogic.ParseEntitlements(
                    ReadEntitlementsFile(),
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    entitlementProblems);
                foreach (string ep in entitlementProblems)
                    Debug.Log("[Catalog] ENTITLEMENT " + ep);
                var decisions = new List<string>();
                downloads = ContentRegistry.PlanUpdate(
                    remote, appVersionCode, entitlements, decisions);
                foreach (string d in decisions) Debug.Log("[Catalog] PLAN " + d);
                remoteCount = remote.Count;
                entitlementCount = entitlements.Count;
            }
            catch (Exception e)
            {
                Debug.Log("[Catalog] CHECK failed: " + e.Message);
                yield break;
            }
            string root = ContentRegistry.DownloadedRoot;
            var installed = DataPackLogic.ReadInstalled(root);
            var failed = new HashSet<string>();
            int done = 0;
            foreach (var pack in downloads)
            {
                string blockedBy = CatalogLogic.FailedDependency(pack, failed);
                if (blockedBy != null)
                {
                    Debug.Log("[Catalog] SKIP " + pack.Id
                        + " dependency-failed " + blockedBy);
                    failed.Add(pack.Id);
                    continue;
                }
                bool ok = false;
                yield return DownloadVerifyInstall(
                    CatalogLogic.ToRemoteDataPack(pack), root,
                    r => ok = r, pack.Id + "/");
                if (ok)
                {
                    installed[pack.Id] = pack.Version;
                    DataPackLogic.WriteInstalled(root, installed);
                    ContentRegistry.MarkInstalled(pack);
                    InstalledThisRun++;
                    done++;
                }
                else failed.Add(pack.Id);
            }
            Debug.Log("[Catalog] DONE packs=" + remoteCount
                + " planned-downloads=" + downloads.Count
                + " installed=" + done
                + " entitlements=" + entitlementCount);
        }

        /// <summary>本機權益檔（商店驗證接線後由 Platform 層寫入同格式）。</summary>
        static string ReadEntitlementsFile()
        {
            try
            {
                string path = Path.Combine(
                    Application.persistentDataPath, "entitlements.json");
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch { return null; }
        }

        IEnumerator DownloadVerifyInstall(RemoteDataPack pack, string root,
            Action<bool> done, string requiredPrefix = null)
        {
            Directory.CreateDirectory(root);
            string zipPath = Path.Combine(root, ".download-" + pack.Id + ".zip");
            // 與 v40 APK 下載同紀律：以 downloadedBytes 顯示、30 秒停滯中止、
            // 最多 3 次嘗試；sha256 不符視為失敗重下。
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                string error = null;
                using (var req = UnityWebRequest.Get(pack.Url))
                {
                    req.downloadHandler = new DownloadHandlerFile(zipPath);
                    req.timeout = 0;
                    req.redirectLimit = 10;
                    var op = req.SendWebRequest();
                    ulong lastBytes = 0;
                    float lastChange = Time.realtimeSinceStartup;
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
                        float totalMb = pack.SizeBytes > 0
                            ? pack.SizeBytes / 1048576f : 0f;
                        SetStatus("下載資料包 " + pack.Id + " v" + pack.Version
                            + "：" + (bytes / 1048576f).ToString("0.0")
                            + (totalMb > 0 ? " / " + totalMb.ToString("0.0") : "")
                            + " MB");
                        yield return null;
                    }
                    if (error == null && req.result != UnityWebRequest.Result.Success)
                        error = req.error + "（HTTP " + req.responseCode + "）";
                }
                if (error == null && !string.IsNullOrEmpty(pack.Sha256))
                {
                    string actual = null;
                    try { actual = DataPackLogic.Sha256OfFile(zipPath); }
                    catch (Exception e) { error = "sha256 讀取失敗: " + e.Message; }
                    if (error == null && !string.Equals(actual, pack.Sha256,
                            StringComparison.OrdinalIgnoreCase))
                        error = "sha256 不符";
                }
                if (error == null)
                {
                    try
                    {
                        int files = DataPackLogic.InstallPack(
                            zipPath, pack, root, requiredPrefix);
                        Debug.Log("[DataPack] INSTALLED " + pack.Id + " v"
                                  + pack.Version + " files=" + files);
                        try { File.Delete(zipPath); } catch { }
                        done(true);
                        yield break;
                    }
                    catch (Exception e) { error = "安裝失敗: " + e.Message; }
                }
                Debug.Log("[DataPack] FAIL " + pack.Id + " attempt=" + attempt
                          + " " + error);
                if (attempt < 3) yield return new WaitForSeconds(2f);
            }
            SetStatus("資料包 " + pack.Id + " 下載失敗，使用既有資料繼續遊玩");
            done(false);
        }
    }
}
