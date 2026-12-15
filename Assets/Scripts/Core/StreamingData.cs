using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// StreamingAssets 文字檔讀取。Android 上 streamingAssetsPath 是 jar:file:// 路徑，
    /// 必須用 UnityWebRequest（不能用 File.ReadAllText）；Editor/PC 是一般路徑，
    /// UnityWebRequest 需要 file:// 前綴。此處統一處理，呼叫端只給相對路徑，
    /// 例如 "Data/Routes/bus_83.json"。
    /// v41 增量更新：已下載資料包（persistentDataPath/DataPacks）優先，
    /// 缺失才 fallback 內建 StreamingAssets（見 DataPackPaths）。
    /// </summary>
    public static class StreamingData
    {
        public static string UrlFor(string relativePath)
        {
            string downloaded = DataPackPaths.ResolveDownloaded(relativePath);
            if (downloaded != null) return "file://" + downloaded;
            string basePath = Application.streamingAssetsPath;
            string full = basePath + "/" + relativePath;
            if (full.IndexOf("://", StringComparison.Ordinal) < 0)
                full = "file://" + full;
            return full;
        }

        /// <summary>協程：成功呼叫 onOk(text)，失敗呼叫 onError(message)。
        /// logError=false 供瘦身版首開預期缺檔（地圖 manifest 待資料包下載）
        /// 使用，避免 BootDiagnostics 把可恢復狀態誤判為啟動錯誤全屏遮罩。</summary>
        public static IEnumerator LoadText(string relativePath, Action<string> onOk,
            Action<string> onError, bool logError = true)
        {
            using (UnityWebRequest req = UnityWebRequest.Get(UrlFor(relativePath)))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    if (onOk != null) onOk(req.downloadHandler.text);
                }
                else
                {
                    string msg = relativePath + ": " + req.error;
                    if (logError) Debug.LogError("[StreamingData] " + msg);
                    else Debug.Log("[StreamingData] 預期缺檔，等待資料包: " + msg);
                    if (onError != null) onError(msg);
                }
            }
        }
    }
}
