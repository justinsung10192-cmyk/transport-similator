using System;
using System.Collections;
using System.Collections.Generic;
using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.MapStreaming
{
    /// <summary>
    /// 地圖串流：讀 manifest 取得可用分塊，依焦點（載具/選單相機）視野半徑
    /// 載入/釋放 500m 分塊。紀律（防閃退/成本管理）：
    /// - 同時只駐留半徑內分塊，離開半徑+1（遲滯）即銷毀 mesh 與物件、註銷碰撞；
    ///   材質為共用庫不銷毀。
    /// - 每幀最多建置 1 個分塊（解析+合併 mesh 可能數十 ms），佇列依距離排序。
    /// - Android 以 UnityWebRequest 讀 StreamingAssets（見 Core.StreamingData）。
    /// 未來 Addressables 分區預下載包接入時，只需替換 LoadTileText 的來源。
    /// </summary>
    public class MapStreamingManager : MonoBehaviour
    {
        public bool ManifestReady { get; private set; }
        /// <summary>manifest 載入/解析失敗（瘦身版無內建地圖時為真，閘門據此等待資料包）。</summary>
        public bool ManifestLoadFailed { get; private set; }
        bool manifestLoading;
        public string Attribution { get; private set; }
        public int LoadedTileCount { get { return loaded.Count; } }

        MapManifest manifest;
        Transform focus;
        Vector3 focusPosition;
        bool hasFocusPosition;
        int radiusTiles = 3;
        float checkTimer;
        TileCoord lastCenter;
        bool hasCenter;

        readonly Dictionary<TileCoord, TileMeshBuilder.BuiltTile> loaded =
            new Dictionary<TileCoord, TileMeshBuilder.BuiltTile>();
        readonly HashSet<TileCoord> loading = new HashSet<TileCoord>();
        readonly List<TileCoord> buildQueue = new List<TileCoord>();
        readonly Dictionary<TileCoord, string> pendingJson = new Dictionary<TileCoord, string>();
        GameObject groundPlane;

        public void Initialize(int radius)
        {
            radiusTiles = Mathf.Clamp(radius, 1, 4);
            CreateGround();
            StartCoroutine(LoadManifest());
        }

        public void SetFocus(Transform t) { focus = t; }
        public void SetFocusPosition(Vector3 pos) { focusPosition = pos; hasFocusPosition = true; }

        /// <summary>資料包安裝後重載 manifest（閘門放行路徑）；已就緒/載入中不重複。</summary>
        public void RetryLoadManifest()
        {
            if (ManifestReady || manifestLoading) return;
            StartCoroutine(LoadManifest());
        }

        IEnumerator LoadManifest()
        {
            manifestLoading = true;
            ManifestLoadFailed = false;
            string json = null;
            yield return StreamingData.LoadText("Data/MapTiles/manifest.json",
                text => json = text,
                err => Debug.Log("[Map] manifest 尚未就緒（等待地圖資料包）: " + err),
                false);
            if (json == null)
            {
                manifestLoading = false;
                ManifestLoadFailed = true;
                yield break;
            }
            try
            {
                manifest = MapDataParser.ParseManifest(json);
            }
            catch (Exception e)
            {
                Debug.LogError("[Map] manifest 解析失敗: " + e.Message);
                manifestLoading = false;
                ManifestLoadFailed = true;
                yield break;
            }
            Attribution = manifest.Attribution;
            manifestLoading = false;
            ManifestReady = true;
            Debug.Log("[Map] manifest 就緒: " + manifest.Tiles.Count + " 分塊, "
                      + manifest.TotalFeatures + " 要素");
            Refresh(true);
        }

        void CreateGround()
        {
            // 跟隨焦點的大地面（吸附 500m 網格），分塊外不露空
            groundPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            groundPlane.name = "GroundFollow";
            groundPlane.transform.localScale = new Vector3(400f, 1f, 400f); // Plane 預設 10m -> 4000m
            groundPlane.transform.position = new Vector3(0f, -0.05f, 0f);
            var collider = groundPlane.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            groundPlane.GetComponent<MeshRenderer>().sharedMaterial =
                SimMaterials.Get(SimPalette.Ground);
            groundPlane.transform.SetParent(transform, false);
        }

        void Update()
        {
            if (!ManifestReady) return;
            Vector3 center = CurrentFocus();
            if (groundPlane != null)
            {
                groundPlane.transform.position = new Vector3(
                    Mathf.Round(center.x / TileCoord.Size) * TileCoord.Size, -0.05f,
                    Mathf.Round(center.z / TileCoord.Size) * TileCoord.Size);
            }
            checkTimer -= Time.deltaTime;
            if (checkTimer <= 0f)
            {
                checkTimer = 0.3f;
                Refresh(false);
            }
            // 每幀最多建置一塊，避免卡頓
            if (buildQueue.Count > 0)
            {
                TileCoord coord = buildQueue[0];
                buildQueue.RemoveAt(0);
                string json;
                if (pendingJson.TryGetValue(coord, out json))
                {
                    pendingJson.Remove(coord);
                    BuildTile(coord, json);
                }
            }
        }

        Vector3 CurrentFocus()
        {
            if (focus != null) return focus.position;
            if (hasFocusPosition) return focusPosition;
            return Vector3.zero;
        }

        /// <summary>計算應駐留分塊，排入載入佇列並釋放遠分塊。</summary>
        public void Refresh(bool force)
        {
            if (!ManifestReady) return;
            TileCoord center = TileCoord.FromWorld(CurrentFocus());
            if (!force && hasCenter && center.Equals(lastCenter)) return;
            lastCenter = center;
            hasCenter = true;

            var wanted = new List<TileCoord>();
            for (int x = center.X - radiusTiles; x <= center.X + radiusTiles; x++)
            for (int z = center.Z - radiusTiles; z <= center.Z + radiusTiles; z++)
            {
                var coord = new TileCoord(x, z);
                if (!manifest.Tiles.Contains(coord)) continue;
                // 已建置/載入中/已排隊建置都不可重複排入，否則同一分塊被反覆
                // 載入建置、舊 mesh 洩漏，記憶體爆增被系統殺掉（實測 RSS 20 秒衝 3.6GB）。
                if (loaded.ContainsKey(coord) || loading.Contains(coord)
                    || pendingJson.ContainsKey(coord) || buildQueue.Contains(coord))
                    continue;
                wanted.Add(coord);
            }
            wanted.Sort((a, b) =>
                (a.Center - CurrentFocus()).sqrMagnitude
                    .CompareTo((b.Center - CurrentFocus()).sqrMagnitude));
            foreach (TileCoord coord in wanted)
            {
                loading.Add(coord);
                StartCoroutine(LoadTile(coord));
            }

            // 釋放：超出半徑+1 的已載入分塊
            var toUnload = new List<TileCoord>();
            foreach (TileCoord coord in loaded.Keys)
            {
                if (Mathf.Abs(coord.X - center.X) > radiusTiles + 1 ||
                    Mathf.Abs(coord.Z - center.Z) > radiusTiles + 1)
                    toUnload.Add(coord);
            }
            foreach (TileCoord coord in toUnload) UnloadTile(coord);
        }

        IEnumerator LoadTile(TileCoord coord)
        {
            string json = null;
            bool failed = false;
            yield return StreamingData.LoadText("Data/MapTiles/" + coord.FileName,
                text => json = text,
                err => failed = true);
            loading.Remove(coord);
            if (failed || json == null) yield break;
            // 載入期間焦點已遠離：丟棄，不建置
            TileCoord center = TileCoord.FromWorld(CurrentFocus());
            if (Mathf.Abs(coord.X - center.X) > radiusTiles + 1 ||
                Mathf.Abs(coord.Z - center.Z) > radiusTiles + 1)
                yield break;
            pendingJson[coord] = json;
            // 佇列依距離插入（近者優先）
            float dist = (coord.Center - CurrentFocus()).sqrMagnitude;
            int insertAt = buildQueue.Count;
            for (int i = 0; i < buildQueue.Count; i++)
            {
                if ((buildQueue[i].Center - CurrentFocus()).sqrMagnitude > dist)
                {
                    insertAt = i;
                    break;
                }
            }
            buildQueue.Insert(insertAt, coord);
        }

        void BuildTile(TileCoord coord, string json)
        {
            MapTileData data;
            try
            {
                data = MapDataParser.ParseTile(json);
            }
            catch (Exception e)
            {
                Debug.LogError("[Map] " + coord + " 解析失敗: " + e.Message);
                return;
            }
            if (data == null) return;
            if (loaded.ContainsKey(coord)) UnloadTile(coord); // 防重複建置洩漏
            TileMeshBuilder.BuiltTile built = TileMeshBuilder.Build(data, transform);
            loaded[coord] = built;
            CollisionWorld.RegisterTile(coord, built.BuildingBounds,
                built.MedianSegments);
            if (built.SignCount > 0 || built.TunnelRibs > 0
                || built.Trees > 0 || built.Lamps > 0 || built.RoofDetails > 0
                || built.Crosswalks > 0 || built.Arcades > 0
                || built.Infill > 0 || built.Landmarks > 0)
                Debug.Log("[Map] " + coord + " 招牌 " + built.SignCount
                          + " 面, 隧道環框 " + built.TunnelRibs
                          + ", 路樹 " + built.Trees + ", 路燈 " + built.Lamps
                          + ", 屋頂細節 " + built.RoofDetails
                          + ", 斑馬線 " + built.Crosswalks + " 臂"
                          + ", 騎樓 " + built.Arcades + " 棟"
                          + ", 補房(估計) " + built.Infill + " 棟"
                          + ", 地標 " + built.Landmarks + " 處");
            if (built.SkippedBuildings > 0)
                Debug.Log("[Map] " + coord + " 淨空略過建築 " + built.SkippedBuildings + " 棟");
        }

        void UnloadTile(TileCoord coord)
        {
            TileMeshBuilder.BuiltTile built;
            if (!loaded.TryGetValue(coord, out built)) return;
            loaded.Remove(coord);
            CollisionWorld.UnregisterTile(coord);
            foreach (Mesh mesh in built.Meshes)
                if (mesh != null) Destroy(mesh);
            if (built.Root != null) Destroy(built.Root);
            // 共用材質不銷毀（SimMaterials 快取，全域共用）
        }

        void OnDestroy()
        {
            var coords = new List<TileCoord>(loaded.Keys);
            foreach (TileCoord c in coords) UnloadTile(c);
            CollisionWorld.Clear();
        }
    }
}
