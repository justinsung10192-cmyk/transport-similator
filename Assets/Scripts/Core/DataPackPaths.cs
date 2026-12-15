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

        /// <summary>舊站 GLB 在 models 資料包內的相對路徑（階段 4）。</summary>
        public const string OldStationModelRelativePath =
            "Models/old_station_meshy.glb";

        /// <summary>APK 是否內建舊站 GLB（StreamingAssets/Models）。
        /// 瘦身階段 4 staging 排除 Models/ 前必須改 false 並重新匯出，
        /// pack 腳本 assert 一致；理由見 ModelPackLogic。</summary>
        public const bool BuiltInOldStationModelIncluded = false;

        /// <summary>APK 是否內建廣播音檔（Resources/Audio）。
        /// 瘦身階段 3 移除 Resources/Audio 前必須改 false 並重新匯出，
        /// 且先跑 tools/audit_audio_pack.py 確認 audio 包完整覆蓋；
        /// 理由見 AudioPackLogic。</summary>
        public const bool BuiltInAudioIncluded = false;

        /// <summary>已下載 models 包中的舊站 GLB 路徑；未下載回傳 null。</summary>
        public static string ResolveDownloadedOldStationModel()
        {
            return ResolveDownloaded(OldStationModelRelativePath);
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
