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
                Debug.Log("[MeshyOldStation] 本 session 用程序版舊站"
                    + "（downloaded=" + hasDownloaded
                    + " builtIn=" + DataPackPaths.BuiltInOldStationModelIncluded
                    + " proceduralBuilt="
                    + ModelPackSession.ProceduralOldStationBuilt + "）");
                return;
            }
            // 已下載包載入失敗時退回內建（若有），不讓舊站消失。
            if (hasDownloaded && await TryLoad("file://" + downloaded))
                return;
            if (DataPackPaths.BuiltInOldStationModelIncluded)
            {
                string url = Application.streamingAssetsPath
                    + "/" + DataPackPaths.OldStationModelRelativePath;
                if (!url.Contains("://")) url = "file://" + url;
                await TryLoad(url);
            }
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
