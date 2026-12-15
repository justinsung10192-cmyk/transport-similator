using System;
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
        public int TriangleCount { get { return tris.Count / 3; } }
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
        /// 低多邊形樹冠/圓頂：三環橢球（取代上下雙錐的菱形讀感，
        /// v36 截圖親檢）。環高 -0.55/+0.05/+0.60（相對 halfHeight），
        /// 半徑依橢球收分並加確定性微擾（依中心座標雜湊，同位置
        /// 每幀/每建置一致），使樹冠輪廓圓潤不規則。每棵
        /// 6*segments 個三角形，合併進分塊 mesh 守 draw call。
        /// </summary>
        public void AddCanopy(Vector3 center, float radius, float halfHeight, int segments = 7)
        {
            if (radius <= 0f || halfHeight <= 0f || segments < 3) return;
            // v65 車站特區重做：刻面噪聲葉團。舊版共享頂點平滑法線
            // 使樹冠呈亮面氣球/棒棒糖（v39 截圖親檢）；改逐面法線 +
            // 強噪聲位移 + 非對稱縮放，輪廓破碎如真實葉團。
            // 面數不變（6*segments），僅頂點數增加。
            float[] levels = { -0.78f, -0.42f, -0.05f, 0.34f, 0.70f };
            float seed = Mathf.Sin(center.x * 12.9898f + center.z * 78.233f
                                   + center.y * 3.7f) * 43758.5453f;
            seed -= Mathf.Floor(seed);
            float squashX = 0.82f + 0.36f * seed;
            float squashZ = 1.18f - 0.36f * seed;
            var pts = new Vector3[levels.Length][];
            for (int r = 0; r < levels.Length; r++)
            {
                float f = levels[r];
                float ringR = radius * Mathf.Sqrt(Mathf.Max(0.03f, 1f - f * f));
                pts[r] = new Vector3[segments];
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2f / segments + seed * 1.7f
                              + r * 0.35f;
                    float n1 = Mathf.Sin(seed * 91f + i * 2.399f + r * 3.1f);
                    float n2 = Mathf.Sin(seed * 47f + i * 5.13f - r * 1.9f);
                    float jitter = 1f + 0.20f * n1 + 0.11f * n2;
                    float yJit = (0.10f * n2) * halfHeight;
                    pts[r][i] = center + new Vector3(
                        Mathf.Cos(a) * ringR * jitter * squashX,
                        f * halfHeight + yJit,
                        Mathf.Sin(a) * ringR * jitter * squashZ);
                }
            }
            Vector3 top = center + new Vector3(
                (seed - 0.5f) * radius * 0.5f, halfHeight * 1.02f,
                (0.5f - seed) * radius * 0.4f);
            Vector3 bottom = center - Vector3.up * (halfHeight * 0.95f);
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-8f) n = Vector3.up;
                n.Normalize();
                // v65 UV 以葉團局部尺度（約 1.2m 一格葉紋），
                // 世界座標 UV 會使葉紋放大到看不見
                Vector2 Uv(Vector3 v) => new Vector2(
                    (v.x - center.x + v.z - center.z) * 0.8f,
                    (v.y - center.y) * 0.8f + (v.x - center.x) * 0.3f);
                int ia = AddVert(a, n, Uv(a)), ib = AddVert(b, n, Uv(b)),
                    ic = AddVert(c, n, Uv(c));
                AddTri(ia, ib, ic);
            }
            for (int r = 0; r < levels.Length - 1; r++)
                for (int i = 0; i < segments; i++)
                {
                    int j = (i + 1) % segments;
                    Face(pts[r][j], pts[r][i], pts[r + 1][i]);
                    Face(pts[r][j], pts[r + 1][i], pts[r + 1][j]);
                }
            int last = levels.Length - 1;
            for (int i = 0; i < segments; i++)
            {
                int j = (i + 1) % segments;
                Face(pts[last][j], pts[last][i], top);
                Face(pts[0][i], pts[0][j], bottom);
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


        // ================= v36 重做：去方塊原語 =================

        /// <summary>平滑法線三角形（高度場/掃掠共用）。</summary>
        public void AddTriSmooth(Vector3 a, Vector3 b, Vector3 c,
            Vector3 na, Vector3 nb, Vector3 nc)
        {
            AddTri(AddVert(a, na), AddVert(b, nb), AddVert(c, nc));
        }

        /// <summary>
        /// 高度場格網（天棚拱頂/綠丘）：height(x,z) 給高度、inside(x,z)
        /// 決定格是否繪製（格中心判定，邊緣呈波浪鋸齒由細格距控制）。
        /// 共享頂點+有限差分平滑法線；flip 繪底面。uvScale 為每公尺
        /// UV 單位（紋理平鋪密度可控）。
        /// </summary>
        public void AddHeightFieldGrid(float originX, float originZ,
            float stepX, float stepZ, int nx, int nz,
            Func<float, float, float> height,
            Func<float, float, bool> inside,
            bool flip = false, float uvScale = 0.1f)
        {
            if (height == null || inside == null || nx < 1 || nz < 1) return;
            var idx = new int[(nx + 1) * (nz + 1)];
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                {
                    float x = originX + ix * stepX;
                    float z = originZ + iz * stepZ;
                    float h = height(x, z);
                    float e = Mathf.Max(stepX, stepZ) * 0.5f;
                    float dhx = (height(x + e, z) - height(x - e, z)) / (2f * e);
                    float dhz = (height(x, z + e) - height(x, z - e)) / (2f * e);
                    Vector3 n = new Vector3(-dhx, 1f, -dhz).normalized;
                    if (flip) n = -n;
                    idx[iz * (nx + 1) + ix] = AddVert(new Vector3(x, h, z), n,
                        new Vector2(x * uvScale, z * uvScale));
                }
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float cx = originX + (ix + 0.5f) * stepX;
                    float cz = originZ + (iz + 0.5f) * stepZ;
                    if (!inside(cx, cz)) continue;
                    int a = idx[iz * (nx + 1) + ix];
                    int b = idx[iz * (nx + 1) + ix + 1];
                    int c = idx[(iz + 1) * (nx + 1) + ix + 1];
                    int d = idx[(iz + 1) * (nx + 1) + ix];
                    // 左手座標：a-d-c / a-c-b 法線朝上
                    if (!flip) { AddTri(a, d, c); AddTri(a, c, b); }
                    else { AddTri(a, c, d); AddTri(a, b, c); }
                }
        }

        /// <summary>圓角矩形佔地點（xz，中心原點，逆時針）。</summary>
        public static List<Vector2> RoundedRectPoints(float width, float depth,
            float radius, int cornerSegments = 4)
        {
            float r = Mathf.Clamp(radius, 0f,
                Mathf.Min(width, depth) * 0.5f - 0.01f);
            var pts = new List<Vector2>();
            float[] cx = { width * 0.5f - r, -width * 0.5f + r,
                           -width * 0.5f + r, width * 0.5f - r };
            float[] cz = { depth * 0.5f - r, depth * 0.5f - r,
                           -depth * 0.5f + r, -depth * 0.5f + r };
            float[] a0 = { 0f, 90f, 180f, 270f };
            for (int k = 0; k < 4; k++)
                for (int i = 0; i <= cornerSegments; i++)
                {
                    float a = (a0[k] + i * 90f / cornerSegments) * Mathf.Deg2Rad;
                    pts.Add(new Vector2(cx[k] + Mathf.Cos(a) * r,
                                        cz[k] + Mathf.Sin(a) * r));
                }
            return pts;
        }

        /// <summary>
        /// 圓角盒：圓角矩形佔地擠出+上下倒角環（去方塊量體/大樓裙樓/
        /// 候車亭頂）。yaw 旋轉，center 為幾何中心。
        /// </summary>
        public void AddRoundedBox(Vector3 center, Vector3 size, float radius,
            float yawDeg = 0f, int cornerSegments = 4)
        {
            float r = Mathf.Clamp(radius, 0.01f,
                Mathf.Min(Mathf.Min(size.x, size.z) * 0.5f - 0.01f,
                          size.y * 0.5f - 0.01f));
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            // 四層環：底倒角/底直/頂直/頂倒角（inset, yOffset）
            float[] insets = { r, 0f, 0f, r };
            float[] ys = { -size.y * 0.5f, -size.y * 0.5f + r,
                           size.y * 0.5f - r, size.y * 0.5f };
            var rings = new List<Vector3>[4];
            for (int k = 0; k < 4; k++)
            {
                List<Vector2> pts = RoundedRectPoints(
                    size.x - insets[k] * 2f, size.z - insets[k] * 2f,
                    Mathf.Max(0.05f, r - insets[k] * 0.6f), cornerSegments);
                rings[k] = new List<Vector3>();
                for (int i = 0; i < pts.Count; i++)
                    rings[k].Add(center + rot * new Vector3(pts[i].x, ys[k], pts[i].y));
            }
            int n = rings[0].Count;
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    AddQuad(rings[k][j], rings[k][i], rings[k + 1][i], rings[k + 1][j]);
                }
            // 頂/底扇形
            Vector3 topC = center + Vector3.up * (size.y * 0.5f);
            Vector3 botC = center - Vector3.up * (size.y * 0.5f);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                AddTriSmooth(rings[3][j], rings[3][i], topC,
                    Vector3.up, Vector3.up, Vector3.up);
                AddTriSmooth(rings[0][i], rings[0][j], botC,
                    Vector3.down, Vector3.down, Vector3.down);
            }
        }

        /// <summary>
        /// 沿折線掃掠圓管（桁架拱肋/扶手/棕櫚葉柄/唐破風飾條）：
        /// 半徑可收分，平滑法線，端蓋扇形。
        /// </summary>
        public void AddSweepTube(IList<Vector3> points, float radiusStart,
            float radiusEnd, int segments = 7)
        {
            if (points == null || points.Count < 2 || segments < 3) return;
            var rings = new int[points.Count][];
            Vector3 prevNormal = Vector3.zero;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 tangent;
                if (i == 0) tangent = points[1] - points[0];
                else if (i == points.Count - 1)
                    tangent = points[i] - points[i - 1];
                else tangent = points[i + 1] - points[i - 1];
                if (tangent.sqrMagnitude < 1e-8f) tangent = Vector3.forward;
                tangent.Normalize();
                Vector3 normal = Vector3.Cross(Vector3.up, tangent);
                if (normal.sqrMagnitude < 0.01f)
                    normal = Vector3.Cross(Vector3.right, tangent);
                normal.Normalize();
                if (prevNormal != Vector3.zero
                    && Vector3.Dot(normal, prevNormal) < 0f) normal = -normal;
                prevNormal = normal;
                Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
                float t = points.Count == 1 ? 0f
                    : (float)i / (points.Count - 1);
                float r = Mathf.Lerp(radiusStart, radiusEnd, t);
                rings[i] = new int[segments];
                for (int k = 0; k < segments; k++)
                {
                    float a = k * Mathf.PI * 2f / segments;
                    Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    rings[i][k] = AddVert(points[i] + dir * r, dir);
                }
            }
            for (int i = 0; i < points.Count - 1; i++)
                for (int k = 0; k < segments; k++)
                {
                    int j = (k + 1) % segments;
                    AddTri(rings[i][j], rings[i][k], rings[i + 1][k]);
                    AddTri(rings[i][j], rings[i + 1][k], rings[i + 1][j]);
                }
            // 端蓋
            Vector3 t0 = (points[1] - points[0]).normalized;
            Vector3 t1 = (points[points.Count - 1]
                          - points[points.Count - 2]).normalized;
            int c0 = AddVert(points[0], -t0);
            int c1 = AddVert(points[points.Count - 1], t1);
            for (int k = 0; k < segments; k++)
            {
                int j = (k + 1) % segments;
                AddTri(c0, rings[0][k], rings[0][j]);
                AddTri(c1, rings[points.Count - 1][j],
                       rings[points.Count - 1][k]);
            }
        }

        /// <summary>
        /// 旋轉體（花托柱 capital/燈籠/柱身分節/噴泉盆）：profile 為
        /// (半徑, 高度) 由下而上，繞 Y 軸，平滑法線。
        /// </summary>
        public void AddLathe(Vector3 baseCenter, IList<Vector2> profile,
            int segments = 12)
        {
            if (profile == null || profile.Count < 2 || segments < 3) return;
            var rings = new int[profile.Count][];
            for (int i = 0; i < profile.Count; i++)
            {
                // profile 切線 -> 法線（徑向/垂直分量）
                Vector2 tang;
                if (i == 0) tang = profile[1] - profile[0];
                else if (i == profile.Count - 1)
                    tang = profile[i] - profile[i - 1];
                else tang = profile[i + 1] - profile[i - 1];
                if (tang.sqrMagnitude < 1e-8f) tang = Vector2.up;
                tang.Normalize();
                rings[i] = new int[segments];
                for (int k = 0; k < segments; k++)
                {
                    float a = k * Mathf.PI * 2f / segments;
                    Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 pos = baseCenter + radial * profile[i].x
                                  + Vector3.up * profile[i].y;
                    Vector3 n = (radial * tang.y
                                 - Vector3.up * tang.x).normalized;
                    if (n.sqrMagnitude < 0.5f) n = radial;
                    rings[i][k] = AddVert(pos, n);
                }
            }
            for (int i = 0; i < profile.Count - 1; i++)
                for (int k = 0; k < segments; k++)
                {
                    int j = (k + 1) % segments;
                    AddTri(rings[i][j], rings[i][k], rings[i + 1][k]);
                    AddTri(rings[i][j], rings[i + 1][k], rings[i + 1][j]);
                }
        }

        /// <summary>
        /// 拱形面板（真拱窗/拱廊開口/唐破風山牆）：矩形+半圓拱頂輪廓
        /// 擠出 depth。center 為面板中心，yaw 使 +z 面朝外（同 AddBox）。
        /// height 含拱頂；拱半徑 = width/2（width&gt;height 時自動夾）。
        /// </summary>
        public void AddArchPanel(Vector3 center, float width, float height,
            float depth, float yawDeg = 0f, int archSegments = 9)
        {
            float r = Mathf.Min(width * 0.5f, height * 0.62f);
            float springY = height * 0.5f - r; // 拱起點（相對中心）
            var outline = new List<Vector2>();
            outline.Add(new Vector2(-width * 0.5f, -height * 0.5f));
            outline.Add(new Vector2(width * 0.5f, -height * 0.5f));
            outline.Add(new Vector2(width * 0.5f, springY));
            for (int i = 1; i < archSegments; i++)
            {
                float a = i * Mathf.PI / archSegments;
                outline.Add(new Vector2(Mathf.Cos(a) * r,
                                        springY + Mathf.Sin(a) * r));
            }
            outline.Add(new Vector2(-width * 0.5f, springY));
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            int n = outline.Count;
            var front = new Vector3[n];
            var back = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                front[i] = center + rot * new Vector3(outline[i].x,
                    outline[i].y, depth * 0.5f);
                back[i] = center + rot * new Vector3(outline[i].x,
                    outline[i].y, -depth * 0.5f);
            }
            Vector3 fwd = rot * Vector3.forward;
            // 前/後面扇形（輪廓近凸，中心扇形安全）
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                AddTriSmooth(center + fwd * (depth * 0.5f), front[i], front[j],
                    fwd, fwd, fwd);
                AddTriSmooth(center - fwd * (depth * 0.5f), back[j], back[i],
                    -fwd, -fwd, -fwd);
                AddQuad(back[i], back[j], front[j], front[i]);
            }
        }

        /// <summary>
        /// 真四坡頂（紅樓/舊站）：矩形簷口收至水平屋脊（沿本地 x），
        /// 兩端三角坡面+前後梯形坡面，UV 依公尺供瓦紋理平鋪，
        /// 簷口底面封口。center 為 xz 中心（y 忽略）。
        /// </summary>
        public void AddHipRoof(Vector3 center, Vector2 baseSize,
            float ridgeLength, float baseY, float topY, float yawDeg = 0f,
            float uvScale = 0.25f)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            float hx = baseSize.x * 0.5f, hz = baseSize.y * 0.5f;
            float hr = Mathf.Clamp(ridgeLength * 0.5f, 0.01f, hx - 0.01f);
            Vector3 P(float x, float y, float z)
            {
                return center + rot * new Vector3(x, y, z);
            }
            Vector3 b0 = P(-hx, baseY, -hz), b1 = P(hx, baseY, -hz);
            Vector3 b2 = P(hx, baseY, hz), b3 = P(-hx, baseY, hz);
            Vector3 r0 = P(-hr, topY, 0f), r1 = P(hr, topY, 0f);
            float slope = Mathf.Sqrt(hz * hz + (topY - baseY) * (topY - baseY));
            // 前坡 (+z) / 後坡 (-z)：梯形
            AddQuadUv(b3, b2, r1, r0,
                new Vector2(-hx * uvScale, 0f), new Vector2(hx * uvScale, 0f),
                new Vector2(hr * uvScale, slope * uvScale),
                new Vector2(-hr * uvScale, slope * uvScale));
            AddQuadUv(b1, b0, r0, r1,
                new Vector2(-hx * uvScale, 0f), new Vector2(hx * uvScale, 0f),
                new Vector2(-hr * uvScale, slope * uvScale),
                new Vector2(hr * uvScale, slope * uvScale));
            // 兩端三角坡面
            AddTriSmooth(b2, b1, r1,
                Vector3.Cross(b1 - b2, r1 - b2).normalized,
                Vector3.Cross(b1 - b2, r1 - b2).normalized,
                Vector3.Cross(b1 - b2, r1 - b2).normalized);
            AddTriSmooth(b0, b3, r0,
                Vector3.Cross(b3 - b0, r0 - b0).normalized,
                Vector3.Cross(b3 - b0, r0 - b0).normalized,
                Vector3.Cross(b3 - b0, r0 - b0).normalized);
            // 簷口底封口（仰望不透空）
            AddQuad(b0, b1, b2, b3);
            // 屋脊壓條
            AddSweepTube(new List<Vector3> { r0, r1 }, 0.16f, 0.16f, 6);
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
                    // v38：耳的對角線不得穿越多邊形其他邊。大型凹多邊形
                    // （愛河/前鎮河等水體）只查「頂點在耳內」會漏掉邊穿越，
                    // 產生溢出到陸地的大三角面（西側亮藍水面根因）。
                    bool crosses = false;
                    for (int j = 0; j < idx.Count; j++)
                    {
                        int e0 = idx[j], e1 = idx[(j + 1) % idx.Count];
                        if (e0 == iPrev || e0 == iNext || e1 == iPrev || e1 == iNext)
                            continue;
                        if (SegmentsCross(a, c, polygon[e0], polygon[e1]))
                        { crosses = true; break; }
                    }
                    if (crosses) continue;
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

        /// <summary>兩線段是否真交（共端點/共線重疊不算）。</summary>
        static bool SegmentsCross(Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4)
        {
            float d1 = Cross(p3, p4, p1), d2 = Cross(p3, p4, p2);
            float d3 = Cross(p1, p2, p3), d4 = Cross(p1, p2, p4);
            return ((d1 > 1e-9f && d2 < -1e-9f) || (d1 < -1e-9f && d2 > 1e-9f))
                && ((d3 > 1e-9f && d4 < -1e-9f) || (d3 < -1e-9f && d4 > 1e-9f));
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
