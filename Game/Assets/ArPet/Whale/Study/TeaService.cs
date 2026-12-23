// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace ArPet.Whale {
    // Static geometry in millimetres. Each pickup is one coloured mesh and uses
    // the little whale's cel lighting, including its outline and rim highlights.
    sealed class TeaService {
        readonly Transform parent;
        readonly Material cel;
        readonly List<Mesh> assets = new List<Mesh>();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> triangles = new List<int>();
        Mesh heartMesh, sparkleMesh;
        readonly Mesh[] crumbs = new Mesh[4];
        const int Gold = 0xE5AB5D, Cream = 0xFFF6DC;
        const float Tau = PI * 2;

        public TeaService(Transform parent) {
            this.parent = parent;
            cel = new Material(Shader.Find("ArPet/Whale/Cel")) { name = "Tea service" };
        }
        public void Dispose() {
            foreach (var mesh in assets) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(cel);
        }

        Mesh Bake(string name) {
            var m = new Mesh { name = name };
            m.SetVertices(vertices);
            m.SetColors(colors);
            m.SetTriangles(triangles, 0);
            m.RecalculateNormals();
            m.UploadMeshData(true);
            assets.Add(m);
            triangles.Clear();
            vertices.Clear();
            colors.Clear();
            return m;
        }
        Transform Piece(Mesh mesh) {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = cel;
            return go.transform;
        }

        // Each row winds around Y. Join the seam so neighbouring normals agree.
        void Surface(int rgb, int sides, int rows, Func<float,float,Vector3> point) {
            int start = vertices.Count;
            var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            for (int j = 0; j <= rows; j++) {
                for (int i = 0; i < sides; i++) {
                    vertices.Add(.001f * point(Tau * i / sides, (float)j / rows));
                    colors.Add(color);
                    if (j == 0) continue;
                    int a = start + (j - 1) * sides + i;
                    int b = start + (j - 1) * sides + (i + 1) % sides;
                    triangles.Add(a); triangles.Add(a + sides); triangles.Add(b);
                    triangles.Add(b); triangles.Add(a + sides); triangles.Add(b + sides);
                }
            }
        }

        static Vector3 Orb(float a, float t) {
            float v = PI * .9998f * (t - .5f);
            return new Vector3(Cos(v) * Cos(a), Sin(v), Cos(v) * Sin(a));
        }
        void Egg(int color, Vector3 p, Vector3 r, Quaternion turn, int sides = 12) {
            Surface(color, sides, sides * 2 / 3, (a,t) => p + turn * Vector3.Scale(r, Orb(a,t)));
        }
        void Disk(int color, float x, float y, float radius, float thickness, float flute = 0) {
            Surface(color, 44, 12, (a,t) => {
                var v = Orb(a,t);
                float scale = radius * (1 + flute * Cos(11 * a)) * Pow(Max(.00001f, 1 - v.y * v.y), -.315f);
                return new Vector3(x + scale * v.x, y + .5f * thickness * v.y, scale * v.z);
            });
        }
        void Rim(int color, float x, float y, float radius, float thickness) {
            Surface(color, 56, 9, (a,t) => {
                float h = t * Tau, r = radius + thickness * Cos(h);
                return new Vector3(x + r * Cos(a), y + thickness * Sin(h), r * Sin(a));
            });
        }

        public Transform Tray(Vector3 position) {
            // Lacquer, a fine gilt stripe, and four fluted ivory dessert plates.
            void Board(int rgb, float y, float height, float edge) {
                Surface(rgb, 96, 12, (a,t) => {
                    float v = (t - .5f) * PI;
                    float k = t <= 0 || t >= 1 ? .0001f : Pow(Cos(v), .34f);
                    float dx = Cos(a), dz = Sin(a);
                    float x = Sign(dx) * Pow(Abs(dx), .38f);
                    float z = Sign(dz) * Pow(Abs(dz), .75f);
                    return new Vector3(x * (115 + edge) * k, y + height * Sin(v), z * (34 + edge) * k);
                });
            }
            Board(0x243556, 2.1f, 2, 0);
            Board(Gold, 3.1f, .75f, .65f);
            Board(0x5377A3, 3.9f, 1.1f, -.8f);
            for (int i = 0; i < 4; i++) {
                float x = (i - 1.5f) * 54;
                Disk(Cream, x, 5.8f, 24, 2.2f, .028f);
                Rim(Gold, x, 6.6f, 22, .6f);
                Disk(0xE1DBD7, x, 6.65f, 18, .58f);
            }
            var service = Piece(Bake("Midsummer · porcelain"));
            service.position = position;
            return service;
        }

        public Transform Food(int i, out float height) {
            switch (i) {
                case 0: Orange(); height = .014f; return Piece(Bake("Mandarin wedge"));
                case 1: Corn(); height = .011f; return Piece(Bake("Sweet corn"));
                case 2: Caramel(); height = .010f; return Piece(Bake("Caramel pudding"));
                default: Berry(); height = .014f; return Piece(Bake("Strawberry"));
            }
        }

        void Orange() {
            // An upright half moon with a thick rind, a pith layer and radial segments.
            var turn = Quaternion.Euler(18, -25, 0);
            void Wedge(int rgb, float radius, float depth, float start, float end) {
                Surface(rgb, 28, 14, (a,t) => {
                    var q = Orb(a,t);
                    float theta = Lerp(start, end, (.5f + .5f * Cos(a) * Pow(Max(0, 1-q.y*q.y), .12f))) * PI;
                    float r = radius * (.5f + .5f * Sign(q.y) * Pow(Abs(q.y), .54f));
                    float z = -depth * Sign(q.z) * Pow(Abs(q.z), .36f);
                    return turn * new Vector3(-r * Cos(theta), 5 - r * Sin(theta), z);
                });
            }
            Wedge(0xF68023, 19, 6.5f, .001f, .999f);
            Wedge(0xFFF1BB, 16.9f, 6.92f, .012f, .988f);
            for (int i = 0; i < 6; i++)
                Wedge(i % 2 == 0 ? 0xFFB83E : 0xFF9A29, 15.8f, 8.35f, .025f + i * .16f, .175f + i * .16f);
            for (int i = 1; i < 5; i++) {
                float a = PI * (.1f + i * .16f);
                var p = turn * new Vector3(-9.5f * Cos(a), 5 - 9.5f * Sin(a), -8.25f);
                Egg(0xFFEDB5, p, new Vector3(1.55f, .44f, .36f), turn * Quaternion.Euler(0,0,a * Rad2Deg));
            }
        }

        void Corn() {
            var tilt = Quaternion.Euler(0, -19, 90);
            Egg(0xFFF2B2, Vector3.zero, new Vector3(8.8f, 19, 8.8f), tilt, 24);
            for (int row = -3; row <= 3; row++) {
                float r = 9 - row * row * .13f;
                for (int j = 0; j < 11; j++) {
                    float a = Tau * j / 11 + .02f * row;
                    var p = tilt * new Vector3(r * Sin(a), 5 * row, r * Cos(a));
                    var color = (row + j) % 4 == 0 ? 0xFFDE6A : 0xFFC53A;
                    Egg(color, p, new Vector3(2.86f, 2.72f, 2.35f), tilt * Quaternion.Euler(0, a * Rad2Deg, 0), 9);
                }
            }
            Egg(0x83BB55, new Vector3(6,-6,-7), new Vector3(15,3,3), Quaternion.Euler(0, -13, 14));
            Egg(0x509963, new Vector3(10,-3,-6), new Vector3(12,2,4), Quaternion.Euler(0, -18, -17));
        }

        void Caramel() {
            Surface(0xFFE087, 64, 24, (a,t) => {
                var q = Orb(a,t);
                float r = (15 - q.y * 2.8f) * Pow(Max(.00001f, 1 - q.y*q.y), -.385f) * (1 + .044f * Cos(12*a));
                return new Vector3(q.x * r, q.y * 10, q.z * r);
            });
            Disk(0xB95429, 0, 9.8f, 12.2f, 2.8f, .037f);
            for (int i = 0; i < 4; i++) {
                float a = Tau * i * .25f + .2f;
                Egg(0xB95429, new Vector3(11.7f * Cos(a), 8, 11.7f * Sin(a)),
                    new Vector3(1.6f, 3 + i * .58f, 1.6f), Quaternion.Euler(0,-a * Rad2Deg, 15));
            }
            Egg(Cream, new Vector3(1,11,0), new Vector3(7,3,7), Quaternion.identity);
            Egg(0xE33A45, new Vector3(1,16,0), Vector3.one * 5.2f, Quaternion.identity, 20);
            Egg(0xFFF8E5, new Vector3(-.7f,18.5f,-4), new Vector3(1.1f,.7f,.53f), Quaternion.Euler(25,18,15));
            Egg(0xF8AE63, new Vector3(-6.9f,10,-10), new Vector3(2.9f,.5f,.58f), Quaternion.Euler(12,35,0));
            Egg(0x64A366, new Vector3(-5,14,0), new Vector3(6,1.3f,2.7f), Quaternion.Euler(0,8,-25));
        }
        void Berry() {
            Surface(0xEF4148, 40, 24, (a,t) => {
                var v = Orb(a,t);
                float r = 13 + 4*v.y;
                return new Vector3(r * v.x, 14*v.y, r * v.z);
            });
            for (int j = 0; j < 5; j++) {
                float h = -.68f + j * .34f;
                float r = (13 + 4*h) * Sqrt(1 - h*h);
                for (int i = 0; i < 8; i++) {
                    float a = Tau * (i + .5f * j) / 8;
                    Egg(0xFFDE77, new Vector3(r * Cos(a),14*h,r * Sin(a)),
                        new Vector3(.55f,1,.6f), Quaternion.identity, 7);
                }
            }
            for (int i = 0; i < 6; i++) {
                float a = Tau * i / 6;
                Egg(i % 2 == 0 ? 0x4F9568 : 0x7ABA57, new Vector3(5 * Cos(a),13,5 * Sin(a)),
                    new Vector3(7,1.6f,3.2f), Quaternion.Euler(0,-a * Rad2Deg,-14));
            }
            Egg(0xFFF8EA, new Vector3(-3.4f,6.9f,-12.54f), new Vector3(2.4f,1.3f,.55f), Quaternion.Euler(16,10,22));
            Egg(0xFFF8EA, new Vector3(.35f,7,-12.97f), new Vector3(.96f,.64f,.35f), Quaternion.Euler(15,0,28));
            Egg(0x4F9568, Vector3.up * 16, new Vector3(1.5f,4,1.5f), Quaternion.Euler(0,0,-18));
        }

        public Transform Crumb(int i) {
            if (!crumbs[i]) {
                int tint = i switch { 0 => 0xFFAD37, 1 => 0xFFDD58, 2 => 0xF9D28A, _ => 0xF35862 };
                Egg(tint, Vector3.zero, new Vector3(1.4f,1.07f,1.05f), Quaternion.identity, 8);
                crumbs[i] = Bake("Bite");
            }
            return Piece(crumbs[i]);
        }
        public Transform Sparkle() {
            if (!sparkleMesh) {
                Surface(0xFFCD5B, 24, 8, (a,t) => {
                    float d = (t - .5f) * PI;
                    float x = Cos(a), y = -Sin(a);
                    return new Vector3(7 * x*x*x * Cos(d), 10 * y*y*y * Cos(d), 1.7f * Sin(d));
                });
                Egg(Cream, new Vector3(0,0,-1.35f), new Vector3(1.3f,2,.6f), Quaternion.identity, 9);
                sparkleMesh = Bake("Wish");
            }
            return Piece(sparkleMesh);
        }

        public Transform Heart() {
            if (!heartMesh) {
                Surface(0xFF658A, 48, 18, (a,t) => {
                    float depth = (t-.5f)*PI*.999f;
                    float s = Sin(a);
                    float x = 15*s*s*s + s;
                    float y = 13*Cos(a)-5*Cos(2*a)-2*Cos(3*a)-Cos(4*a)+2;
                    return new Vector3(.76f*x*Cos(depth), .76f*y*Cos(depth), 4*Sin(depth));
                });
                Egg(0xFFF5DD,new Vector3(-6,5,-2.8f),new Vector3(2,1.2f,.7f),Quaternion.Euler(0,0,34));
                heartMesh = Bake("Fondness");
            }
            return Piece(heartMesh);
        }
    }
}
