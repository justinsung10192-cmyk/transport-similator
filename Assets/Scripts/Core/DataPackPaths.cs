using System;
using System.IO;
using UnityEngine;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 增量更新資料包本機路徑（Docs/INCREMENTAL_UPDATE_DESIGN.md）。
    /// 已下載包解壓至 persistentDataPath/DataPacks（內含 Data/、Audio/），
    /// 載入優先序：DataPacks 優先，缺失 fallback 內建 StreamingAssets/Resources。
    /// KSIM_PERSISTENT_DIR 環境變數僅供本機自測覆寫根目錄。
    /// </summary>
    public static class DataPackPaths
    {
        public static string Root
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("KSIM_PERSISTENT_DIR");
                if (!string.IsNullOrEmpty(env)) return Path.Combine(env, "DataPacks");
                return Path.Combine(Application.persistentDataPath, "DataPacks");
            }
        }

        /// <summary>相對路徑（例 Data/MapTiles/manifest.json、Audio/r04_next.mp3）
        /// 在已下載包中的實體路徑；不存在回傳 null，呼叫端 fallback 內建。</summary>
        public static string ResolveDownloaded(string relativePath)
        {
            try
            {
                string full = Path.Combine(Root,
                    relativePath.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(full) ? full : null;
            }
            catch { return null; }
        }
    }
}
