#!/usr/bin/env python3
"""驗證 v57 低多邊形人形球（鏡像 LowPolyPrimitives 幾何）。

以相同段數/索引順序在 Python 重建單位球，驗證三角形數、
頂點數、signed volume 為正（法線朝外，與 MeshBuilder
AddQuad 的 algebraic cross 慣例一致）與包圍盒為單位球；
並斷言原始碼常數與呼叫點，防止漂移後沿用舊規劃值。
Unity Sphere primitive 約 768 面為既有估計（未實測），
僅作節省量對照，不宣稱為實測值。
"""
import math
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LON, LAT = 12, 7
PRIMITIVE_SPHERE_ESTIMATE = 768


def read(path):
    return (ROOT / path).read_text(encoding="utf-8")


def expect(name, actual, wanted):
    if actual != wanted:
        print(f"DRIFT {name}: source={actual} audited={wanted} "
              "重新清點後更新本工具與 BuildingTemplateLibrary")
        sys.exit(1)


def build():
    verts = [(0.0, 0.5, 0.0)]
    for i in range(1, LAT):
        phi = math.pi * i / LAT
        ring_r = 0.5 * math.sin(phi)
        y = 0.5 * math.cos(phi)
        for j in range(LON):
            theta = 2 * math.pi * j / LON
            verts.append((ring_r * math.cos(theta), y,
                          ring_r * math.sin(theta)))
    verts.append((0.0, -0.5, 0.0))
    bottom = len(verts) - 1
    tris = []
    for j in range(LON):
        tris.append((0, 1 + (j + 1) % LON, 1 + j))
    for i in range(LAT - 2):
        r0 = 1 + i * LON
        r1 = r0 + LON
        for j in range(LON):
            j1 = (j + 1) % LON
            tris.append((r0 + j, r1 + j1, r1 + j))
            tris.append((r0 + j, r0 + j1, r1 + j1))
    last = 1 + (LAT - 2) * LON
    for j in range(LON):
        tris.append((bottom, last + j, last + (j + 1) % LON))
    return verts, tris


def signed_volume(verts, tris):
    total = 0.0
    for a, b, c in tris:
        ax, ay, az = verts[a]
        bx, by, bz = verts[b]
        cx, cy, cz = verts[c]
        total += (ax * (by * cz - bz * cy)
                  - ay * (bx * cz - bz * cx)
                  + az * (bx * cy - by * cx)) / 6.0
    return total


def main():
    verts, tris = build()
    expect("triangles", len(tris), LON * 2 * (LAT - 1))
    expect("vertices", len(verts), 2 + LON * (LAT - 1))
    vol = signed_volume(verts, tris)
    if vol <= 0:
        print(f"FAIL winding: signed volume {vol} <= 0 (法線朝內)")
        sys.exit(1)
    # 頂點皆在半徑 0.5 球面上；y 兩極精確 ±0.5，
    # x/z 因緯度帶不含赤道環，最大值略小於 0.5（正常）。
    for v in verts:
        r = math.sqrt(sum(c * c for c in v))
        if abs(r - 0.5) > 1e-9:
            print(f"FAIL vertex off sphere: {v} r={r}")
            sys.exit(1)
    ys = [v[1] for v in verts]
    if abs(min(ys) + 0.5) > 1e-9 or abs(max(ys) - 0.5) > 1e-9:
        print(f"FAIL y bounds: [{min(ys)}, {max(ys)}]")
        sys.exit(1)

    core = read("Assets/Scripts/Core/LowPolyPrimitives.cs")
    expect("core lon", int(re.search(
        r"SphereLongitudeSegments = (\d+)", core).group(1)), LON)
    expect("core lat", int(re.search(
        r"SphereLatitudeBands = (\d+)", core).group(1)), LAT)
    lib = read("Assets/Scripts/Content/BuildingTemplateLibrary.cs")
    expect("library head sphere formula",
           "HeadSphereTriangles = 12 * 2 * (7 - 1)" in lib, True)

    sites = {
        "Assets/Scripts/NPC/NpcAgent.cs": 3,
        "Assets/Scripts/NPC/PedestrianManager.cs": 1,
        "Assets/Scripts/NPC/TrafficManager.cs": 1,
    }
    for path, wanted in sites.items():
        text = read(path)
        expect(path + " CreateSphere sites",
               text.count("LowPolyPrimitives.CreateSphere"), wanted)
        expect(path + " Sphere primitive sites",
               text.count("PrimitiveType.Sphere"), 0)

    saved = PRIMITIVE_SPHERE_ESTIMATE - len(tris)
    print(f"lowpoly sphere: {len(tris)} tris, {len(verts)} verts, "
          f"signed volume {vol:.5f} (outward)")
    print(f"per-head saving vs primitive estimate: {saved} tris; "
          f"planning total saving: {saved * (30 * 2 + 10 + 6)} tris "
          "(passenger x60 spheres, pedestrian x10, scooter x6)")


if __name__ == "__main__":
    main()
