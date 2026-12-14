using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 程序幾何累積器：把一個分塊內同材質的幾何合併成單一 mesh（守 draw call 與記憶體）。
    /// 提供：平面多邊形（耳切三角化，支援凹多邊形）、折線 ribbon（道路/軌道）、
    /// 多邊形擠出（建築牆面+屋頂）、盒、圓柱。座標一律世界座標（分塊物件置於原點）。
    /// </summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();

        public int VertexCount { get { return verts.Count; } }
        public bool IsEmpty { get { return tris.Count == 0; } }

        int AddVert(Vector3 p, Vector3 n)
        {
            return AddVert(p, n, new Vector2(p.x * 0.1f, p.z * 0.1f));
        }

        int AddVert(Vector3 p, Vector3 n, Vector2 uv)
        {
            verts.Add(p);
            normals.Add(n);
            uvs.Add(uv);
            return verts.Count - 1;
        }

        /// <summary>帶 UV 的四邊形（建築立面：一格 = 一開間 x 一層樓）。</summary>
        public void AddQuadUv(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            if (n.sqrMagnitude < 0.5f) n = Vector3.up;
            int ia = AddVert(a, n, ua), ib = AddVert(b, n, ub), ic = AddVert(c, n, uc), id = AddVert(d, n, ud);
            AddTri(ia, ib, ic);
            AddTri(ia, ic, id);
        }

        void AddTri(int a, int b, int c)
        {
            tris.Add(a); tris.Add(b); tris.Add(c);
        }

        /// <summary>四邊形 a-b-c-d（依序），法線自動計算；winding 決定正反面。</summary>
        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            if (n.sqrMagnitude < 0.5f) n = Vector3.up;
            int ia = AddVert(a, n), ib = AddVert(b, n), ic = AddVert(c, n), id = AddVert(d, n);
            AddTri(ia, ib, ic);
            AddTri(ia, ic, id);
        }

        /// <summary>水平面四邊形（法線朝上），給定中心、朝向與尺寸。</summary>
        public void AddFlatQuad(Vector3 center, Vector3 forward, float width, float length, float y)
        {
            Vector3 f = forward.normalized;
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            Vector3 c = new Vector3(center.x, y, center.z);
            Vector3 a = c - r * (width * 0.5f) - f * (length * 0.5f);
            Vector3 b = c + r * (width * 0.5f) - f * (length * 0.5f);
            Vector3 cc = c + r * (width * 0.5f) + f * (length * 0.5f);
            Vector3 d = c - r * (width * 0.5f) + f * (length * 0.5f);
            // Unity 左手座標：由上往下看需順時針 winding 才朝上
            AddQuad(a, d, cc, b);
        }

        /// <summary>折線 ribbon：points 為 xz 平面座標，width 為全寬，y 為高度。</summary>
        public void AddRibbon(IList<Vector2> points, float width, float y)
        {
            if (points == null || points.Count < 2) return;
            float half = width * 0.5f;
            int n = points.Count;
            var left = new Vector3[n];
            var right = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 dir;
                if (i == 0) dir = points[1] - points[0];
                else if (i == n - 1) dir = points[n - 1] - points[n - 2];
                else dir = points[i + 1] - points[i - 1];
                if (dir.sqrMagnitude < 1e-6f) dir = Vector2.up;
                dir.Normalize();
                Vector2 perp = new Vector2(dir.y, -dir.x);
                left[i] = new Vector3(points[i].x + perp.x * half, y, points[i].y + perp.y * half);
                right[i] = new Vector3(points[i].x - perp.x * half, y, points[i].y - perp.y * half);
            }
            for (int i = 0; i < n - 1; i++)
                AddQuad(right[i], right[i + 1], left[i + 1], left[i]); // winding 使法線朝上（左手座標）
        }

        /// <summary>水平多邊形填滿（綠地/水體/土地利用/屋頂）。polygon 為 xz 座標。</summary>
        public void AddFlatPolygon(IList<Vector2> polygon, float y, bool flip = false)
        {
            List<Vector2> poly = CleanPolygon(polygon);
            if (poly.Count < 3) return;
            List<int> idx = Triangulate(poly);
            Vector3 n = flip ? Vector3.down : Vector3.up;
            int baseIdx = verts.Count;
            for (int i = 0; i < poly.Count; i++)
                AddVert(new Vector3(poly[i].x, y, poly[i].y), n);
            for (int i = 0; i < idx.Count; i += 3)
            {
                // Triangulate 回傳 xz 平面 CCW；Unity 左手座標下需反轉 winding 法線才朝上
                if (flip) AddTri(baseIdx + idx[i], baseIdx + idx[i + 1], baseIdx + idx[i + 2]);
                else AddTri(baseIdx + idx[i], baseIdx + idx[i + 2], baseIdx + idx[i + 1]);
            }
        }

        /// <summary>
        /// 多邊形擠出：牆面寫入本 builder，屋頂寫入 roofBuilder（可為同一 builder）。
        /// 地基貼地 y=baseY（預設 0），頂 y=baseY+height。
        /// </summary>
        public void AddExtrudedPolygon(IList<Vector2> polygon, float height, MeshBuilder roofBuilder, float baseY = 0f)
        {
            List<Vector2> poly = CleanPolygon(polygon);
            if (poly.Count < 3 || height <= 0f) return;
            // 統一為逆時針（xz 平面 signed area > 0），牆面法線才朝外
            if (SignedArea(poly) < 0f) poly.Reverse();
            float topY = baseY + height;
            float uAcc = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 p0 = poly[i];
                Vector2 p1 = poly[(i + 1) % poly.Count];
                float edge = (p1 - p0).magnitude;
                if (edge < 1e-3f) continue;
                Vector3 a = new Vector3(p0.x, baseY, p0.y);
                Vector3 b = new Vector3(p1.x, baseY, p1.y);
                Vector3 c = new Vector3(p1.x, topY, p1.y);
                Vector3 d = new Vector3(p0.x, topY, p0.y);
                // 立面 UV：u 每 3.2m 一開間、v 每 3m 一層樓（貼圖 repeat）
                float u0 = uAcc / 3.2f, u1 = (uAcc + edge) / 3.2f;
                float v0 = baseY / 3f, v1 = topY / 3f;
                AddQuadUv(b, a, d, c,
                    new Vector2(u1, v0), new Vector2(u0, v0),
                    new Vector2(u0, v1), new Vector2(u1, v1));
                uAcc += edge;
            }
            MeshBuilder roof = roofBuilder ?? this;
            roof.AddFlatPolygon(poly, topY);
        }

        /// <summary>軸對齊盒（中心、尺寸），可指定 yaw 旋轉。</summary>
        public void AddBox(Vector3 center, Vector3 size, float yawDeg = 0f)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 hx = rot * new Vector3(size.x * 0.5f, 0f, 0f);
            Vector3 hy = new Vector3(0f, size.y * 0.5f, 0f);
            Vector3 hz = rot * new Vector3(0f, 0f, size.z * 0.5f);
            Vector3 p000 = center - hx - hy - hz, p100 = center + hx - hy - hz;
            Vector3 p110 = center + hx + hy - hz, p010 = center - hx + hy - hz;
            Vector3 p001 = center - hx - hy + hz, p101 = center + hx - hy + hz;
            Vector3 p111 = center + hx + hy + hz, p011 = center - hx + hy + hz;
            AddQuad(p001, p101, p111, p011); // 前 (+z)
            AddQuad(p100, p000, p010, p110); // 後 (-z)
            AddQuad(p101, p100, p110, p111); // 右 (+x)
            AddQuad(p000, p001, p011, p010); // 左 (-x)
            AddQuad(p011, p111, p110, p010); // 上 (+y)
            AddQuad(p000, p100, p101, p001); // 下 (-y)
        }

        /// <summary>直立圓柱（柱子/人形身體），segments 預設 8 守效能。</summary>
        public void AddCylinder(Vector3 baseCenter, float radius, float height, int segments = 8)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 d0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 d1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                Vector3 b0 = baseCenter + d0, b1 = baseCenter + d1;
                Vector3 t0 = b0 + Vector3.up * height, t1 = b1 + Vector3.up * height;
                AddQuad(b1, b0, t0, t1); // 法線朝外
            }
            // 頂蓋：扇形
            Vector3 topC = baseCenter + Vector3.up * height;
            int ci = AddVert(topC, Vector3.up);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                int i0 = AddVert(topC + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius), Vector3.up);
                int i1 = AddVert(topC + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius), Vector3.up);
                AddTri(ci, i1, i0);
            }
        }

        /// <summary>
        /// 低多邊形樹冠/圓頂：上下雙錐（bipyramid），segments 預設 7。
        /// center 為中段環中心，halfHeight 為環到頂/底尖的距離。
        /// 每棵樹冠 2*segments 個三角形，合併進分塊 mesh 守 draw call。
        /// </summary>
        public void AddCanopy(Vector3 center, float radius, float halfHeight, int segments = 7)
        {
            if (radius <= 0f || halfHeight <= 0f || segments < 3) return;
            Vector3 top = center + Vector3.up * halfHeight;
            Vector3 bottom = center - Vector3.up * halfHeight;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                // winding 使法線朝外（Unity 左手座標，與 AddCylinder 一致）
                Vector3 nTop = Vector3.Cross(p0 - p1, top - p1).normalized;
                if (nTop.sqrMagnitude < 0.5f) nTop = Vector3.up;
                AddTri(AddVert(p1, nTop), AddVert(p0, nTop), AddVert(top, nTop));
                Vector3 nBot = Vector3.Cross(p1 - p0, bottom - p0).normalized;
                if (nBot.sqrMagnitude < 0.5f) nBot = Vector3.down;
                AddTri(AddVert(p0, nBot), AddVert(p1, nBot), AddVert(bottom, nBot));
            }
        }

        /// <summary>
        /// 四坡頂/金字塔冠：矩形底（baseSize=x,z 全寬）收分至矩形頂，
        /// center 為 xz 中心、yaw 旋轉。四側梯形+頂面，法線自動。
        /// </summary>
        public void AddPyramidFrustum(Vector3 center, Vector2 baseSize,
            Vector2 topSize, float baseY, float topY, float yawDeg = 0f)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3[] baseCorners = new Vector3[4];
            Vector3[] topCorners = new Vector3[4];
            float[] sx = { -1f, 1f, 1f, -1f };
            float[] sz = { -1f, -1f, 1f, 1f };
            for (int i = 0; i < 4; i++)
            {
                baseCorners[i] = center + rot * new Vector3(
                    sx[i] * baseSize.x * 0.5f, baseY, sz[i] * baseSize.y * 0.5f);
                topCorners[i] = center + rot * new Vector3(
                    sx[i] * topSize.x * 0.5f, topY, sz[i] * topSize.y * 0.5f);
            }
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                AddQuad(baseCorners[j], baseCorners[i],
                        topCorners[i], topCorners[j]);
            }
            AddQuad(topCorners[0], topCorners[3], topCorners[2], topCorners[1]);
        }

        /// <summary>錐台圓柱（花托支柱/樹幹收分/塔身）：底/頂半徑可不同。</summary>
        public void AddFrustumCylinder(Vector3 baseCenter, float rBottom,
            float rTop, float height, int segments = 10, bool capTop = true)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0) * rBottom, 0f, Mathf.Sin(a0) * rBottom);
                Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(a1) * rBottom, 0f, Mathf.Sin(a1) * rBottom);
                Vector3 t0 = baseCenter + new Vector3(Mathf.Cos(a0) * rTop, height, Mathf.Sin(a0) * rTop);
                Vector3 t1 = baseCenter + new Vector3(Mathf.Cos(a1) * rTop, height, Mathf.Sin(a1) * rTop);
                AddQuad(b1, b0, t0, t1);
            }
            if (!capTop) return;
            Vector3 topC = baseCenter + Vector3.up * height;
            int ci = AddVert(topC, Vector3.up);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                int i0 = AddVert(topC + new Vector3(Mathf.Cos(a0) * rTop, 0f, Mathf.Sin(a0) * rTop), Vector3.up);
                int i1 = AddVert(topC + new Vector3(Mathf.Cos(a1) * rTop, 0f, Mathf.Sin(a1) * rTop), Vector3.up);
                AddTri(ci, i1, i0);
            }
        }

        /// <summary>水平圓盤（廣場鋪面/天窗/噴水池），flip 為朝下。</summary>
        public void AddDisc(Vector3 center, float radius, float y,
            int segments = 28, bool flip = false)
        {
            Vector3 n = flip ? Vector3.down : Vector3.up;
            int ci = AddVert(new Vector3(center.x, y, center.z), n);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                int i0 = AddVert(new Vector3(center.x + Mathf.Cos(a0) * radius, y,
                    center.z + Mathf.Sin(a0) * radius), n);
                int i1 = AddVert(new Vector3(center.x + Mathf.Cos(a1) * radius, y,
                    center.z + Mathf.Sin(a1) * radius), n);
                if (flip) AddTri(ci, i0, i1); else AddTri(ci, i1, i0);
            }
        }

        /// <summary>水平圓環帶（廣場同心鋪面/天窗框/階梯踏面）。</summary>
        public void AddRing(Vector3 center, float rInner, float rOuter,
            float y, int segments = 32)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 p0 = new Vector3(center.x + Mathf.Cos(a0) * rInner, y, center.z + Mathf.Sin(a0) * rInner);
                Vector3 p1 = new Vector3(center.x + Mathf.Cos(a1) * rInner, y, center.z + Mathf.Sin(a1) * rInner);
                Vector3 p2 = new Vector3(center.x + Mathf.Cos(a1) * rOuter, y, center.z + Mathf.Sin(a1) * rOuter);
                Vector3 p3 = new Vector3(center.x + Mathf.Cos(a0) * rOuter, y, center.z + Mathf.Sin(a0) * rOuter);
                AddQuad(p0, p3, p2, p1);
            }
        }

        /// <summary>任意姿態盒（斜樑/弧形屋簷段/唐破風曲線段）。</summary>
        public void AddOrientedBox(Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3 hx = rot * new Vector3(size.x * 0.5f, 0f, 0f);
            Vector3 hy = rot * new Vector3(0f, size.y * 0.5f, 0f);
            Vector3 hz = rot * new Vector3(0f, 0f, size.z * 0.5f);
            Vector3 p000 = center - hx - hy - hz, p100 = center + hx - hy - hz;
            Vector3 p110 = center + hx + hy - hz, p010 = center - hx + hy - hz;
            Vector3 p001 = center - hx - hy + hz, p101 = center + hx - hy + hz;
            Vector3 p111 = center + hx + hy + hz, p011 = center - hx + hy + hz;
            AddQuad(p001, p101, p111, p011);
            AddQuad(p100, p000, p010, p110);
            AddQuad(p101, p100, p110, p111);
            AddQuad(p000, p001, p011, p010);
            AddQuad(p011, p111, p110, p010);
            AddQuad(p000, p100, p101, p001);
        }

        /// <summary>兩點間樑柱（桁架/斜撐/扶手），截面 thickness 方形。</summary>
        public void AddBeam(Vector3 a, Vector3 b, float thickness)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Quaternion rot = Quaternion.LookRotation(d / len, Vector3.up);
            AddOrientedBox((a + b) * 0.5f,
                new Vector3(thickness, thickness, len), rot);
        }

        public Mesh Build(string name)
        {
            if (IsEmpty) return null;
            var mesh = new Mesh { name = name };
            if (verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- 多邊形工具 ----

        /// <summary>去除重複點與閉合重複尾點；過多點時等距抽稀（守耳切 O(n^2) 成本）。</summary>
        public static List<Vector2> CleanPolygon(IList<Vector2> polygon)
        {
            var result = new List<Vector2>();
            if (polygon == null) return result;
            const int MaxPoints = 220;
            int stride = polygon.Count > MaxPoints
                ? Mathf.CeilToInt(polygon.Count / (float)MaxPoints) : 1;
            for (int i = 0; i < polygon.Count; i += stride)
            {
                Vector2 p = polygon[i];
                if (result.Count == 0 || (p - result[result.Count - 1]).sqrMagnitude > 1e-6f)
                    result.Add(p);
            }
            if (result.Count > 1 &&
                (result[0] - result[result.Count - 1]).sqrMagnitude <= 1e-6f)
                result.RemoveAt(result.Count - 1);
            return result;
        }

        public static float SignedArea(IList<Vector2> poly)
        {
            float a = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 p = poly[i];
                Vector2 q = poly[(i + 1) % poly.Count];
                a += p.x * q.y - q.x * p.y;
            }
            return a * 0.5f;
        }

        public static Vector2 Centroid(IList<Vector2> poly)
        {
            if (poly == null || poly.Count == 0) return Vector2.zero;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < poly.Count; i++) sum += poly[i];
            return sum / poly.Count;
        }

        /// <summary>耳切三角化。回傳索引三元組；失敗時回傳空清單（呼叫端略過該面）。</summary>
        public static List<int> Triangulate(IList<Vector2> polygon)
        {
            var result = new List<int>();
            int n = polygon.Count;
            if (n < 3) return result;
            var idx = new List<int>(n);
            bool ccw = SignedArea(polygon) > 0f;
            for (int i = 0; i < n; i++) idx.Add(i);
            if (!ccw) idx.Reverse();

            int guard = n * n + 10;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int iPrev = idx[(i + idx.Count - 1) % idx.Count];
                    int iCur = idx[i];
                    int iNext = idx[(i + 1) % idx.Count];
                    Vector2 a = polygon[iPrev], b = polygon[iCur], c = polygon[iNext];
                    if (Cross(a, b, c) <= 1e-9f) continue; // 凹角或共線，不是耳
                    bool contains = false;
                    for (int j = 0; j < idx.Count; j++)
                    {
                        int k = idx[j];
                        if (k == iPrev || k == iCur || k == iNext) continue;
                        if (PointInTriangle(polygon[k], a, b, c)) { contains = true; break; }
                    }
                    if (contains) continue;
                    // xz 平面 CCW 三角形，呼叫端反轉 winding 使法線朝上
                    result.Add(iPrev); result.Add(iCur); result.Add(iNext);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3)
            {
                result.Add(idx[0]); result.Add(idx[1]); result.Add(idx[2]);
            }
            return result;
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(a, b, p);
            float d2 = Cross(b, c, p);
            float d3 = Cross(c, a, p);
            bool hasNeg = d1 < -1e-9f || d2 < -1e-9f || d3 < -1e-9f;
            bool hasPos = d1 > 1e-9f || d2 > 1e-9f || d3 > 1e-9f;
            return !(hasNeg && hasPos);
        }
    }
}
