// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;

namespace ArPet
{
    /// <summary>
    /// 高精度 CAD 参数化建模工具集：
    /// - 倒角实木板（CreateBeveledBoxMesh，棱边可捕获真实暖光高光）
    /// - 高细分车削旋转体（CreateLatheMesh，台灯黄铜台阶底座、旋钮、水滴拉坠、灯座、葫芦顶珠）
    /// - 圆环（CreateTorusMesh，窗帘黄铜挂环、灯罩上下包边环、滚花铜圈）
    /// - 螺旋钨丝（CreateHelixCoilMesh，灯泡内部发光螺旋钨丝）
    /// - 贝塞尔扫掠管（CreateBezierTubeMesh，弯折黄铜灯臂、垂坠编织电源线）
    /// - 96 细分精致百褶布艺灯罩 + 高密白纱窗帘网格 + 柔和体积光锥网格
    /// </summary>
    public static class ArPetMeshKit
    {
        public static Mesh CreateLatheMesh(string name, Vector2[] profile, int radialSegs = 64, float uvRadiusTile = 1f, bool flipWinding = false)
        {
            int pCount = profile.Length;
            int vertsPerRing = radialSegs + 1;
            var verts = new Vector3[pCount * vertsPerRing];
            var uvs = new Vector2[pCount * vertsPerRing];

            float totalArc = 0f;
            var arc = new float[pCount];
            for (int p = 1; p < pCount; p++)
            {
                totalArc += Vector2.Distance(profile[p - 1], profile[p]);
                arc[p] = totalArc;
            }
            if (totalArc < 1e-5f) totalArc = 1f;

            for (int p = 0; p < pCount; p++)
            {
                float r = profile[p].x;
                float y = profile[p].y;
                float v = arc[p] / totalArc;
                for (int s = 0; s <= radialSegs; s++)
                {
                    float u = s / (float)radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    int idx = p * vertsPerRing + s;
                    verts[idx] = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                    uvs[idx] = new Vector2(u * uvRadiusTile, v);
                }
            }

            var tris = new List<int>((pCount - 1) * radialSegs * 6);
            for (int p = 0; p < pCount - 1; p++)
            {
                for (int s = 0; s < radialSegs; s++)
                {
                    int a = p * vertsPerRing + s;
                    int b = p * vertsPerRing + (s + 1);
                    int c = (p + 1) * vertsPerRing + s;
                    int d = (p + 1) * vertsPerRing + (s + 1);
                    if (!flipWinding)
                    {
                        tris.Add(a); tris.Add(c); tris.Add(b);
                        tris.Add(b); tris.Add(c); tris.Add(d);
                    }
                    else
                    {
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(b); tris.Add(d); tris.Add(c);
                    }
                }
            }

            var m = new Mesh { name = name };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 带真实 45°/圆滑倒角边的实木板（顶面、底面与四周带倒角斜边，高光沿棱线自然流淌！）。
        /// </summary>
        public static Mesh CreateBeveledBoxMesh(string name, Vector3 size, float bevel, float uvTileX = 1f, float uvTileZ = 1f)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.45f);

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void AddQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
            {
                int i = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                uvs.Add(uv0); uvs.Add(uv1); uvs.Add(uv2); uvs.Add(uv3);
                // CW from outside
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            float ix = hx - b, iy = hy - b, iz = hz - b;

            // Top face (+Y): p0=(-ix,hy,-iz), p1=(-ix,hy,+iz), p2=(+ix,hy,+iz), p3=(+ix,hy,-iz) -> CW from +Y!
            AddQuad(
                new Vector3(-ix, hy, -iz), new Vector3(-ix, hy, iz),
                new Vector3(ix, hy, iz), new Vector3(ix, hy, -iz),
                new Vector2(0, 0), new Vector2(0, uvTileZ),
                new Vector2(uvTileX, uvTileZ), new Vector2(uvTileX, 0));

            // Bottom face (-Y)
            AddQuad(
                new Vector3(-ix, -hy, iz), new Vector3(-ix, -hy, -iz),
                new Vector3(ix, -hy, -iz), new Vector3(ix, -hy, iz),
                new Vector2(0, uvTileZ), new Vector2(0, 0),
                new Vector2(uvTileX, 0), new Vector2(uvTileX, uvTileZ));

            // Front face (-Z)
            AddQuad(
                new Vector3(-ix, -iy, -hz), new Vector3(-ix, iy, -hz),
                new Vector3(ix, iy, -hz), new Vector3(ix, -iy, -hz),
                new Vector2(0, 0), new Vector2(0, 0.1f),
                new Vector2(uvTileX, 0.1f), new Vector2(uvTileX, 0));

            // Back face (+Z)
            AddQuad(
                new Vector3(ix, -iy, hz), new Vector3(ix, iy, hz),
                new Vector3(-ix, iy, hz), new Vector3(-ix, -iy, hz),
                new Vector2(0, 0), new Vector2(0, 0.1f),
                new Vector2(uvTileX, 0.1f), new Vector2(uvTileX, 0));

            // Left face (-X)
            AddQuad(
                new Vector3(-hx, -iy, iz), new Vector3(-hx, iy, iz),
                new Vector3(-hx, iy, -iz), new Vector3(-hx, -iy, -iz),
                new Vector2(0, 0), new Vector2(0, 0.1f),
                new Vector2(uvTileZ, 0.1f), new Vector2(uvTileZ, 0));

            // Right face (+X)
            AddQuad(
                new Vector3(hx, -iy, -iz), new Vector3(hx, iy, -iz),
                new Vector3(hx, iy, iz), new Vector3(hx, -iy, iz),
                new Vector2(0, 0), new Vector2(0, 0.1f),
                new Vector2(uvTileZ, 0.1f), new Vector2(uvTileZ, 0));

            // 4 Top edge bevels (the specular highlight catchers!)
            // Front-Top (-Z, +Y)
            AddQuad(
                new Vector3(-ix, iy, -hz), new Vector3(-ix, hy, -iz),
                new Vector3(ix, hy, -iz), new Vector3(ix, iy, -hz),
                new Vector2(0, 0), new Vector2(0, 0.04f),
                new Vector2(uvTileX, 0.04f), new Vector2(uvTileX, 0));
            // Back-Top (+Z, +Y)
            AddQuad(
                new Vector3(ix, iy, hz), new Vector3(ix, hy, iz),
                new Vector3(-ix, hy, iz), new Vector3(-ix, iy, hz),
                new Vector2(0, 0), new Vector2(0, 0.04f),
                new Vector2(uvTileX, 0.04f), new Vector2(uvTileX, 0));
            // Left-Top (-X, +Y)
            AddQuad(
                new Vector3(-hx, iy, iz), new Vector3(-ix, hy, iz),
                new Vector3(-ix, hy, -iz), new Vector3(-hx, iy, -iz),
                new Vector2(0, 0), new Vector2(0, 0.04f),
                new Vector2(uvTileZ, 0.04f), new Vector2(uvTileZ, 0));
            // Right-Top (+X, +Y)
            AddQuad(
                new Vector3(hx, iy, -iz), new Vector3(ix, hy, -iz),
                new Vector3(ix, hy, iz), new Vector3(hx, iy, iz),
                new Vector2(0, 0), new Vector2(0, 0.04f),
                new Vector2(uvTileZ, 0.04f), new Vector2(uvTileZ, 0));

            // 4 Bottom edge bevels
            AddQuad(
                new Vector3(-ix, -hy, -iz), new Vector3(-ix, -iy, -hz),
                new Vector3(ix, -iy, -hz), new Vector3(ix, -hy, -iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(ix, -hy, iz), new Vector3(ix, -iy, hz),
                new Vector3(-ix, -iy, hz), new Vector3(-ix, -hy, iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(-ix, -hy, iz), new Vector3(-hx, -iy, iz),
                new Vector3(-hx, -iy, -iz), new Vector3(-ix, -hy, -iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(ix, -hy, -iz), new Vector3(hx, -iy, -iz),
                new Vector3(hx, -iy, iz), new Vector3(ix, -hy, iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);

            // 4 Vertical corner bevels
            AddQuad(
                new Vector3(-hx, -iy, -iz), new Vector3(-hx, iy, -iz),
                new Vector3(-ix, iy, -hz), new Vector3(-ix, -iy, -hz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(ix, -iy, -hz), new Vector3(ix, iy, -hz),
                new Vector3(hx, iy, -iz), new Vector3(hx, -iy, -iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(hx, -iy, iz), new Vector3(hx, iy, iz),
                new Vector3(ix, iy, hz), new Vector3(ix, -iy, hz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);
            AddQuad(
                new Vector3(-ix, -iy, hz), new Vector3(-ix, iy, hz),
                new Vector3(-hx, iy, iz), new Vector3(-hx, -iy, iz),
                Vector2.zero, Vector2.up * 0.04f, Vector2.one * 0.04f, Vector2.right * 0.04f);

            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateTorusMesh(string name, float majorR, float minorR, int majorSegs = 40, int minorSegs = 16)
        {
            int stride = minorSegs + 1;
            var verts = new Vector3[(majorSegs + 1) * stride];
            var uvs = new Vector2[(majorSegs + 1) * stride];
            var tris = new List<int>(majorSegs * minorSegs * 6);

            for (int i = 0; i <= majorSegs; i++)
            {
                float u = i / (float)majorSegs;
                float phi = u * Mathf.PI * 2f;
                float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
                for (int j = 0; j <= minorSegs; j++)
                {
                    float v = j / (float)minorSegs;
                    float theta = v * Mathf.PI * 2f;
                    float ct = Mathf.Cos(theta), st = Mathf.Sin(theta);
                    float r = majorR + minorR * ct;
                    int idx = i * stride + j;
                    verts[idx] = new Vector3(cp * r, minorR * st, sp * r);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            for (int i = 0; i < majorSegs; i++)
            {
                for (int j = 0; j < minorSegs; j++)
                {
                    int a = i * stride + j;
                    int b = (i + 1) * stride + j;
                    int c = i * stride + (j + 1);
                    int d = (i + 1) * stride + (j + 1);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = name };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateHelixCoilMesh(string name, float coilR, float height, float turns, float wireR, int pathSteps = 64, int radialSegs = 8)
        {
            var pts = new Vector3[pathSteps + 1];
            for (int i = 0; i <= pathSteps; i++)
            {
                float t = i / (float)pathSteps;
                float ang = t * turns * Mathf.PI * 2f;
                float r = coilR * Mathf.Sin(t * Mathf.PI * 0.85f + 0.15f);
                pts[i] = new Vector3(Mathf.Cos(ang) * r, Mathf.Lerp(-height * 0.5f, height * 0.5f, t), Mathf.Sin(ang) * r);
            }
            return CreateSweptTubeFromPoints(name, pts, wireR, radialSegs);
        }

        public static Mesh CreateBezierTubeMesh(string name, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
                                                float radius, int pathSteps = 32, int radialSegs = 18)
        {
            var pts = new Vector3[pathSteps + 1];
            for (int i = 0; i <= pathSteps; i++)
            {
                float t = i / (float)pathSteps;
                float u = 1f - t;
                pts[i] = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
            }
            return CreateSweptTubeFromPoints(name, pts, radius, radialSegs);
        }

        private static Mesh CreateSweptTubeFromPoints(string name, Vector3[] pts, float radius, int radialSegs)
        {
            int pathSteps = pts.Length - 1;
            int ringStride = radialSegs + 1;
            var verts = new Vector3[(pathSteps + 1) * ringStride];
            var uvs = new Vector2[(pathSteps + 1) * ringStride];

            for (int i = 0; i <= pathSteps; i++)
            {
                Vector3 tang = (i == 0) ? (pts[1] - pts[0]) : (i == pathSteps ? pts[i] - pts[i - 1] : pts[i + 1] - pts[i - 1]);
                tang = tang.sqrMagnitude > 1e-8f ? tang.normalized : Vector3.up;
                Vector3 refUp = Mathf.Abs(Vector3.Dot(tang, Vector3.right)) > 0.9f ? Vector3.forward : Vector3.right;
                Vector3 side = Vector3.Cross(tang, refUp).normalized;
                Vector3 binorm = Vector3.Cross(side, tang).normalized;

                float v = i / (float)pathSteps;
                for (int s = 0; s <= radialSegs; s++)
                {
                    float u = s / (float)radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    int idx = i * ringStride + s;
                    verts[idx] = pts[i] + (side * Mathf.Cos(ang) + binorm * Mathf.Sin(ang)) * radius;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            var tris = new List<int>(pathSteps * radialSegs * 6);
            for (int i = 0; i < pathSteps; i++)
            {
                for (int s = 0; s < radialSegs; s++)
                {
                    int a = i * ringStride + s;
                    int b = i * ringStride + (s + 1);
                    int c = (i + 1) * ringStride + s;
                    int d = (i + 1) * ringStride + (s + 1);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = name };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreatePleatedShadeMesh(string name, float bottomR, float topR, float height, int radialSegs = 96, int pleats = 36)
        {
            int stacks = 12;
            int ringStride = radialSegs + 1;
            var verts = new Vector3[(stacks + 1) * ringStride];
            var uvs = new Vector2[(stacks + 1) * ringStride];

            for (int iy = 0; iy <= stacks; iy++)
            {
                float v = iy / (float)stacks;
                float y = Mathf.Lerp(-height * 0.5f, height * 0.5f, v);
                // 略带经典微鼓曲线轮廓（比生硬圆台更精致！）
                float bulge = Mathf.Sin(v * Mathf.PI) * 0.0028f;
                float baseR = Mathf.Lerp(bottomR, topR, v) + bulge;
                for (int s = 0; s <= radialSegs; s++)
                {
                    float u = s / (float)radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    float pleat = Mathf.Sin(u * pleats * Mathf.PI * 2f) * 0.0026f;
                    float r = baseR + pleat;
                    int idx = iy * ringStride + s;
                    verts[idx] = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            var tris = new List<int>(stacks * radialSegs * 6);
            for (int iy = 0; iy < stacks; iy++)
            {
                for (int s = 0; s < radialSegs; s++)
                {
                    int a = iy * ringStride + s;
                    int b = iy * ringStride + (s + 1);
                    int c = (iy + 1) * ringStride + s;
                    int d = (iy + 1) * ringStride + (s + 1);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = name };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateVolumetricConeMesh(string name, float topR, float bottomR, float height, int radialSegs = 48)
        {
            Vector2[] prof =
            {
                new Vector2(bottomR, -height),
                new Vector2(Mathf.Lerp(bottomR, topR, 0.5f), -height * 0.5f),
                new Vector2(topR, 0f)
            };
            return CreateLatheMesh(name, prof, radialSegs, 1f, false);
        }

        public static Mesh CreateCurtainGrid(string name, float width, float height, int segX = 48, int segY = 56)
        {
            var verts = new Vector3[(segX + 1) * (segY + 1)];
            var uvs = new Vector2[(segX + 1) * (segY + 1)];
            var tris = new List<int>(segX * segY * 6);

            for (int iy = 0; iy <= segY; iy++)
            {
                float v = iy / (float)segY;
                float y = (v - 1f) * height;
                for (int ix = 0; ix <= segX; ix++)
                {
                    float u = ix / (float)segX;
                    float x = (u - 0.5f) * width;
                    int idx = iy * (segX + 1) + ix;
                    verts[idx] = new Vector3(x, y, 0f);
                    uvs[idx] = new Vector2(u, v);
                }
            }

            for (int iy = 0; iy < segY; iy++)
            {
                for (int ix = 0; ix < segX; ix++)
                {
                    int a = iy * (segX + 1) + ix;
                    int b = iy * (segX + 1) + (ix + 1);
                    int c = (iy + 1) * (segX + 1) + ix;
                    int d = (iy + 1) * (segX + 1) + (ix + 1);
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = name };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 锐利平面六棱柱网格（专为经典六角木杆铅笔打造，6 个独立平面保留锋利棱线高光）。
        /// </summary>
        public static Mesh CreateHexPrismMesh(string name, float radius, float yMin, float yMax)
        {
            const int sides = 6;
            var verts = new List<Vector3>(sides * 4 + sides * 6);
            var uvs = new List<Vector2>(sides * 4 + sides * 6);
            var tris = new List<int>(sides * 6 + sides * 6);

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p00 = new Vector3(Mathf.Cos(a0) * radius, yMin, Mathf.Sin(a0) * radius);
                Vector3 p10 = new Vector3(Mathf.Cos(a1) * radius, yMin, Mathf.Sin(a1) * radius);
                Vector3 p01 = new Vector3(Mathf.Cos(a0) * radius, yMax, Mathf.Sin(a0) * radius);
                Vector3 p11 = new Vector3(Mathf.Cos(a1) * radius, yMax, Mathf.Sin(a1) * radius);

                int b = verts.Count;
                verts.Add(p00); verts.Add(p10); verts.Add(p01); verts.Add(p11);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f));
                // 外向顺时针绕序 (Unity 左手系)
                tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
            }

            // 顶底六边形封盖
            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, yMax, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int idx = verts.Count;
                verts.Add(new Vector3(Mathf.Cos(a0) * radius, yMax, Mathf.Sin(a0) * radius));
                verts.Add(new Vector3(Mathf.Cos(a1) * radius, yMax, Mathf.Sin(a1) * radius));
                uvs.Add(Vector2.zero); uvs.Add(Vector2.one);
                tris.Add(topCenter); tris.Add(idx + 1); tris.Add(idx + 0);
            }

            int botCenter = verts.Count;
            verts.Add(new Vector3(0f, yMin, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int idx = verts.Count;
                verts.Add(new Vector3(Mathf.Cos(a0) * radius, yMin, Mathf.Sin(a0) * radius));
                verts.Add(new Vector3(Mathf.Cos(a1) * radius, yMin, Mathf.Sin(a1) * radius));
                uvs.Add(Vector2.zero); uvs.Add(Vector2.one);
                tris.Add(botCenter); tris.Add(idx + 0); tris.Add(idx + 1);
            }

            var m = new Mesh { name = name };
            m.vertices = verts.ToArray();
            m.uv = uvs.ToArray();
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
