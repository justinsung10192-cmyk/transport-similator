using System.Collections.Generic;
using UnityEngine;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// v57 低多邊形共用原語：取代人形頭部/頭髮/安全帽的 Unity
    /// Sphere primitive（規劃估計約 768 面/個，未實測）。
    /// 單位球（直徑 1，與 PrimitiveType.Sphere 相同 scale 語意）
    /// 12 經度 × 7 緯度帶 = 144 面，全域共用單一 Mesh，
    /// 不新增 collider。面數公式與 winding 由
    /// tools/measure_lowpoly_sphere.py 鏡像驗證（signed volume
    /// 為正 = 法線朝外，與 MeshBuilder.AddQuad 慣例一致）。
    /// 規劃常數同步於 BuildingTemplateLibrary.HeadSphereTriangles。
    /// </summary>
    public static class LowPolyPrimitives
    {
        public const int SphereLongitudeSegments = 12;
        public const int SphereLatitudeBands = 7;

        /// <summary>球面三角形數：兩極扇形 + 中間緯度帶。</summary>
        public const int SphereTriangles =
            SphereLongitudeSegments * 2 * (SphereLatitudeBands - 1);

        static Mesh sharedSphere;

        public static Mesh SharedSphere
        {
            get
            {
                if (sharedSphere == null)
                    sharedSphere = BuildSphere();
                return sharedSphere;
            }
        }

        /// <summary>建立低多邊形球物件（無 collider，材質由呼叫端給）。</summary>
        public static GameObject CreateSphere(string name, Transform parent,
            Vector3 localPosition, Vector3 localScale, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = SharedSphere;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static Mesh BuildSphere()
        {
            int lon = SphereLongitudeSegments;
            int lat = SphereLatitudeBands;
            var verts = new List<Vector3> { new Vector3(0f, 0.5f, 0f) };
            var uvs = new List<Vector2> { new Vector2(0.5f, 1f) };
            for (int i = 1; i < lat; i++)
            {
                float phi = Mathf.PI * i / lat;
                float ringR = 0.5f * Mathf.Sin(phi);
                float y = 0.5f * Mathf.Cos(phi);
                for (int j = 0; j < lon; j++)
                {
                    float theta = 2f * Mathf.PI * j / lon;
                    verts.Add(new Vector3(ringR * Mathf.Cos(theta), y,
                        ringR * Mathf.Sin(theta)));
                    uvs.Add(new Vector2((float)j / lon, 1f - (float)i / lat));
                }
            }
            verts.Add(new Vector3(0f, -0.5f, 0f));
            uvs.Add(new Vector2(0.5f, 0f));
            int bottom = verts.Count - 1;

            var tris = new List<int>(SphereTriangles * 3);
            for (int j = 0; j < lon; j++)
            {
                int cur = 1 + j;
                int next = 1 + (j + 1) % lon;
                tris.Add(0); tris.Add(next); tris.Add(cur);
            }
            for (int i = 0; i < lat - 2; i++)
            {
                int r0 = 1 + i * lon;
                int r1 = r0 + lon;
                for (int j = 0; j < lon; j++)
                {
                    int j1 = (j + 1) % lon;
                    tris.Add(r0 + j); tris.Add(r1 + j1); tris.Add(r1 + j);
                    tris.Add(r0 + j); tris.Add(r0 + j1); tris.Add(r1 + j1);
                }
            }
            int last = 1 + (lat - 2) * lon;
            for (int j = 0; j < lon; j++)
            {
                int cur = last + j;
                int next = last + (j + 1) % lon;
                tris.Add(bottom); tris.Add(cur); tris.Add(next);
            }

            var normals = new List<Vector3>(verts.Count);
            for (int i = 0; i < verts.Count; i++)
                normals.Add(verts[i].normalized);

            var mesh = new Mesh { name = "LowPolySphere12x7" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
