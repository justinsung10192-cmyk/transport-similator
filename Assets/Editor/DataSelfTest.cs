using System.IO;
using KaohsiungSim.MapStreaming;
using KaohsiungSim.Routes;
using UnityEditor;
using UnityEngine;

namespace KaohsiungSim.Editor
{
    /// <summary>
    /// 資料契約自檢（Editor 內執行）：以執行時相同的解析器讀實際 JSON，
    /// 驗證 83 去46/返45、紅線 25/25、manifest 分塊數與範例 tile 要素。
    /// batchmode：-executeMethod KaohsiungSim.Editor.DataSelfTest.RunBatch
    /// </summary>
    public static class DataSelfTest
    {
        [MenuItem("KaohsiungSim/Run Data Self Test")]
        public static void RunMenu() { Run(); }

        public static void RunBatch()
        {
            EditorApplication.Exit(Run() ? 0 : 1);
        }

        public static bool Run()
        {
            bool ok = true;
            string basePath = Application.streamingAssetsPath + "/Data/";
            ok &= CheckRoute(basePath + "Routes/bus_83.json",
                new[] { 46, 45 });
            ok &= CheckRoute(basePath + "Routes/mrt_red.json",
                new[] { 25, 25 });

            string manifestJson = File.ReadAllText(basePath + "MapTiles/manifest.json");
            MapManifest manifest = MapDataParser.ParseManifest(manifestJson);
            Debug.Log("[SelfTest] manifest 分塊=" + manifest.Tiles.Count
                      + " 要素=" + manifest.TotalFeatures
                      + " 標註=" + manifest.Attribution);
            if (manifest.Tiles.Count == 0) ok = false;

            // 抽一塊最密分塊驗證要素解析與 mesh 建置（不進場景，建完即銷毀）
            string tilePath = basePath + "MapTiles/tile_11_-17.json";
            if (File.Exists(tilePath))
            {
                MapTileData tile = MapDataParser.ParseTile(File.ReadAllText(tilePath));
                Debug.Log("[SelfTest] tile_11_-17 要素=" + tile.Features.Count);
                var parent = new GameObject("SelfTestParent");
                TileMeshBuilder.BuiltTile built = TileMeshBuilder.Build(tile, parent.transform);
                Debug.Log("[SelfTest] tile mesh 數=" + built.Meshes.Count
                          + " 建築碰撞盒=" + built.BuildingBounds.Count
                          + " 淨空略過=" + built.SkippedBuildings);
                foreach (Mesh mesh in built.Meshes) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(parent);
                if (built.Meshes.Count == 0) ok = false;
            }
            Debug.Log("[SelfTest] " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        static bool CheckRoute(string path, int[] expectedStops)
        {
            RouteDefinition route = RouteParser.Parse(File.ReadAllText(path));
            if (route == null)
            {
                Debug.LogError("[SelfTest] 解析失敗: " + path);
                return false;
            }
            bool ok = route.Directions.Count == expectedStops.Length;
            for (int i = 0; i < route.Directions.Count && i < expectedStops.Length; i++)
            {
                RouteDirection d = route.Directions[i];
                Debug.Log("[SelfTest] " + route.Name + " " + d.Key
                          + " 站數=" + d.Stops.Count + "（預期 " + expectedStops[i] + "）"
                          + " path=" + d.Path.Count + "點/" + Mathf.RoundToInt(d.PathLength) + "m");
                if (d.Stops.Count != expectedStops[i] || d.Path.Count < 2) ok = false;
            }
            return ok;
        }
    }
}
