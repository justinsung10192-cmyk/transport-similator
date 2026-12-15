using System;
using GLTFast;
using KaohsiungSim.Core;
using GLTFast.Logging;
using GLTFast.Materials;
using GLTFast.Schema;
using UnityEngine;

namespace KaohsiungSim.App
{
    /// <summary>
    /// v39：Meshy 照片生成帝冠式舊高雄車站 GLB（原 519,968 面/22.8MB，
    /// glTF Transform simplify ratio 0.15 + 貼圖 1024 後約 78k 面/4.9MB），
    /// 以 glTFast runtime 載入 StreamingAssets，取代程序版舊站。
    /// 模型 bounds 約 1.90 x 1.15 x 1.90（正方形佔地含前庭），
    /// 非等比縮放至面寬約 40m、總高 17.5m、進深約 22m，
    /// 位置對齊程序版南中軸 (42, -178)，正面朝南（-Z）。
    /// Meshy 免費方案產出 CC BY 4.0，遊戲內法律/致謝須標註 Meshy。
    /// </summary>
    public class MeshyOldStation : MonoBehaviour
    {
        async void Start()
        {
            // 階段 4：來源決策 已下載 models 包 > 內建 > 程序版 fallback
            // （LandmarkBuilder 依同一決策建程序版，見 ModelPackLogic）。
            string downloaded =
                DataPackPaths.ResolveDownloadedOldStationModel();
            bool hasDownloaded = downloaded != null;
            ModelPackSession.SnapshotGlbExpected(hasDownloaded,
                DataPackPaths.BuiltInOldStationModelIncluded);
            if (!ModelPackSession.ShouldLoadGlb(hasDownloaded,
                    DataPackPaths.BuiltInOldStationModelIncluded))
            {
                Debug.Log("[MeshyOldStation] 暫用程序版舊站"
                    + "（downloaded=" + hasDownloaded
                    + " builtIn=" + DataPackPaths.BuiltInOldStationModelIncluded
                    + " proceduralBuilt="
                    + ModelPackSession.ProceduralOldStationBuilt + "）");
                // v67：首開 models 包可能在本 session 中途裝好；
                // 程序版尚未建入 tile 前偵測到就同 session 換 GLB。
                if (!hasDownloaded
                    && !DataPackPaths.BuiltInOldStationModelIncluded
                    && !ModelPackSession.ProceduralOldStationBuilt)
                    StartCoroutine(WatchForDownloadedModel());
                return;
            }
            if (!await LoadBestAvailable(downloaded))
                // GLB 全失敗：退回程序版判斷，之後建的 tile 補建。
                ModelPackSession.RevertGlbExpected();
        }

        /// <summary>已下載包優先，失敗退回內建（若有），不讓舊站消失。
        /// 成功標記 GlbLoadedThisSession。</summary>
        async System.Threading.Tasks.Task<bool> LoadBestAvailable(
            string downloaded)
        {
            if (downloaded != null
                && await TryLoad("file://" + downloaded))
            {
                ModelPackSession.MarkGlbLoaded();
                return true;
            }
            if (DataPackPaths.BuiltInOldStationModelIncluded)
            {
                string url = Application.streamingAssetsPath
                    + "/" + DataPackPaths.OldStationModelRelativePath;
                if (!url.Contains("://")) url = "file://" + url;
                if (await TryLoad(url))
                {
                    ModelPackSession.MarkGlbLoaded();
                    return true;
                }
            }
            return false;
        }

        /// <summary>v67：輪詢 models 包是否裝好（首開下載）。
        /// 每 2 秒檢查、最多 15 分鐘；程序版已建入 tile 即停
        /// （維持不重疊，GLB 下次啟動接手）。偵測到且快照升級
        /// 成功才載入；載入失敗退回程序版判斷並停止輪詢，
        /// 避免壞包反覆重試。</summary>
        System.Collections.IEnumerator WatchForDownloadedModel()
        {
            const float intervalSeconds = 2f;
            const int maxChecks = 450; // 15 分鐘
            for (int i = 0; i < maxChecks; i++)
            {
                yield return new WaitForSeconds(intervalSeconds);
                if (ModelPackSession.ProceduralOldStationBuilt
                    || ModelPackSession.GlbLoadedThisSession)
                    yield break;
                string downloaded =
                    DataPackPaths.ResolveDownloadedOldStationModel();
                if (downloaded == null) continue;
                if (!ModelPackSession.RefreshGlbExpected(true,
                        DataPackPaths.BuiltInOldStationModelIncluded))
                    yield break;
                Debug.Log("[MeshyOldStation] models 包已裝好，"
                    + "同 session 載入 GLB 舊站");
                var task = LoadBestAvailable(downloaded);
                while (!task.IsCompleted) yield return null;
                if (!task.Result)
                {
                    Debug.LogError("[MeshyOldStation] 同 session GLB"
                        + " 載入失敗，退回程序版舊站");
                    ModelPackSession.RevertGlbExpected();
                }
                yield break;
            }
            Debug.Log("[MeshyOldStation] models 包輪詢逾時，"
                + "本 session 維持程序版舊站");
        }

        async System.Threading.Tasks.Task<bool> TryLoad(string url)
        {
            try
            {
                var gltf = new GltfImport(null, null,
                    new BuiltInMaterialGenerator());
                bool ok = await gltf.Load(url);
                if (!ok)
                {
                    Debug.LogError("[MeshyOldStation] GLB 載入失敗 url=" + url);
                    return false;
                }
                var root = new GameObject("MeshyOldStation");
                // 模型底面 y=-0.548、頂 y=0.606；縮放後抬升使底面貼地
                root.transform.position = new Vector3(42f, 0.548f * 15.2f, -178f);
                root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                root.transform.localScale = new Vector3(21f, 15.2f, 11.6f);
                bool inst = await gltf.InstantiateMainSceneAsync(root.transform);
                Debug.Log("[MeshyOldStation] instantiate=" + inst
                    + " children=" + root.transform.childCount
                    + " url=" + url);
                if (!inst) Destroy(root);
                return inst;
            }
            catch (Exception e)
            {
                Debug.LogError("[MeshyOldStation] 例外: " + e);
                return false;
            }
        }
    }

    /// <summary>glTFast 預設 MaterialGenerator 不支援 Built-in RP
    /// （本專案 v8 起內建管線），自訂：Standard shader + baseColor 貼圖，
    /// 雙面渲染（Meshy 模型 doubleSided）。</summary>
    class BuiltInMaterialGenerator : IMaterialGenerator
    {
        public void SetLogger(ICodeLogger logger) { }

        public UnityEngine.Material GetDefaultMaterial(bool pointsSupport = false)
        {
            return new UnityEngine.Material(Shader.Find("Standard"))
                { color = new Color(0.75f, 0.72f, 0.66f) };
        }

        public UnityEngine.Material GenerateMaterial(MaterialBase gltfMaterial,
            IGltfReadable gltf, bool pointsSupport = false)
        {
            var mat = new UnityEngine.Material(Shader.Find("Standard"));
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Glossiness", 0.15f);
            mat.SetFloat("_Cull", 0f); // 雙面
            var pbr = gltfMaterial.PbrMetallicRoughness;
            if (pbr != null)
            {
                mat.color = pbr.BaseColor;
                if (pbr.BaseColorTexture != null
                    && pbr.BaseColorTexture.index >= 0)
                {
                    Texture2D tex = gltf.GetTexture(
                        pbr.BaseColorTexture.index);
                    if (tex != null) mat.mainTexture = tex;
                }
            }
            return mat;
        }
    }
}
