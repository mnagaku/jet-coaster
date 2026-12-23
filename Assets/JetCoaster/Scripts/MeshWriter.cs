using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace JetCoaster
{
    /// <summary>角材や管を1つのメッシュに書きためる。</summary>
    public class MeshWriter
    {
        const float GrainLength = 4f;   // 木目テクスチャ1枚が覆う長さ (m)
        const int PlankStrips = 8;      // 木目テクスチャに並ぶ板の数

        readonly List<Vector3> vertices = new();
        readonly List<Vector3> normals = new();
        readonly List<Vector2> uvs = new();
        readonly List<int> triangles = new();
        readonly System.Random random = new(12345);

        public bool IsEmpty => triangles.Count == 0;

        /// <summary>a から b へ渡す角材。side は断面の幅方向。</summary>
        public void Beam(Vector3 a, Vector3 b, Vector3 side, float width, float height)
        {
            Vector3 along = b - a;
            float length = along.magnitude;
            if (length < 0.01f) return;
            along /= length;
            side = Vector3.ProjectOnPlane(side, along).normalized;
            Vector3 up = Vector3.Cross(along, side);
            Vector3 w = side * (width * 0.5f), h = up * (height * 0.5f);

            float u0 = (float)random.NextDouble(), u1 = u0 + length / GrainLength;
            float v0 = random.Next(PlankStrips) / (float)PlankStrips, v1 = v0 + 1f / PlankStrips;
            Quad(a - w + h, b - w + h, b + w + h, a + w + h, up, u0, u1, v0, v1);
            Quad(a + w - h, b + w - h, b - w - h, a - w - h, -up, u0, u1, v0, v1);
            Quad(a + w + h, b + w + h, b + w - h, a + w - h, side, u0, u1, v0, v1);
            Quad(a - w - h, b - w - h, b - w + h, a - w + h, -side, u0, u1, v0, v1);
            float end = u0 + width / GrainLength;
            Quad(a - w - h, a - w + h, a + w + h, a + w - h, -along, u0, end, v0, v1);
            Quad(b + w - h, b + w + h, b - w + h, b - w - h, along, u0, end, v0, v1);
        }

        /// <summary>コースに沿って断面を押し出す。断面は (右, 上) の座標。</summary>
        public void Sweep(TrackPath path, float from, float to, float step, Vector2[] profile, bool smooth, Vector2 uvScale)
        {
            int rings = Mathf.Max(1, Mathf.CeilToInt((to - from) / step));
            Vector2 center = Vector2.zero;
            foreach (Vector2 p in profile) center += p / profile.Length;

            float v = 0f;
            for (int k = 0; k < profile.Length; k++)
            {
                Vector2 p = profile[k], q = profile[(k + 1) % profile.Length];
                Vector2 edge = q - p;
                var flat = new Vector2(edge.y, -edge.x).normalized;
                if (Vector2.Dot(flat, (p + q) * 0.5f - center) < 0f) flat = -flat;
                Vector2 np = smooth ? (p - center).normalized : flat;
                Vector2 nq = smooth ? (q - center).normalized : flat;
                float vEnd = v + edge.magnitude * uvScale.y;

                int first = vertices.Count;
                for (int i = 0; i <= rings; i++)
                {
                    float s = Mathf.Lerp(from, to, i / (float)rings);
                    TrackFrame f = path.Evaluate(s);
                    Vector3 right = f.Right;
                    Add(f.Offset(p.x, p.y), right * np.x + f.Up * np.y, new Vector2(s * uvScale.x, v));
                    Add(f.Offset(q.x, q.y), right * nq.x + f.Up * nq.y, new Vector2(s * uvScale.x, vEnd));
                }

                // 断面の回り方が逆でも、面が外を向くようにする
                bool flip = edge.x * flat.y - edge.y * flat.x > 0f;
                for (int i = 0; i < rings; i++)
                {
                    int a = first + i * 2;
                    if (flip) Triangles(a, a + 2, a + 3, a + 1);
                    else Triangles(a, a + 1, a + 3, a + 2);
                }
                v = vEnd;
            }
        }

        /// <summary>上向きの帯（リフトのチェーン用）。</summary>
        public void Ribbon(TrackPath path, float from, float to, float step, float width, float up, float tile)
        {
            int rings = Mathf.Max(1, Mathf.CeilToInt((to - from) / step));
            int first = vertices.Count;
            for (int i = 0; i <= rings; i++)
            {
                float s = Mathf.Lerp(from, to, i / (float)rings);
                TrackFrame f = path.Evaluate(s);
                Add(f.Offset(-width * 0.5f, up), f.Up, new Vector2(0f, s / tile));
                Add(f.Offset(width * 0.5f, up), f.Up, new Vector2(1f, s / tile));
                if (i > 0)
                {
                    int a = first + (i - 1) * 2;
                    Triangles(a, a + 2, a + 3, a + 1);
                }
            }
        }

        /// <summary>上に向かって細くなる錐台。木に使う。</summary>
        public void Cone(Vector3 bottom, float height, float bottomRadius, float topRadius, int sides, float shade)
        {
            float slope = (bottomRadius - topRadius) / height;
            int first = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 normal = (dir + Vector3.up * slope).normalized;
                var uv = new Vector2(shade, i / (float)sides);
                Add(bottom + dir * bottomRadius, normal, uv);
                Add(bottom + dir * topRadius + Vector3.up * height, normal, uv);
                if (i > 0)
                {
                    int a = first + (i - 1) * 2;
                    Triangles(a, a + 1, a + 3, a + 2);
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float u0, float u1, float v0, float v1)
        {
            int i = vertices.Count;
            Add(a, normal, new Vector2(u0, v0));
            Add(b, normal, new Vector2(u1, v0));
            Add(c, normal, new Vector2(u1, v1));
            Add(d, normal, new Vector2(u0, v1));
            Triangles(i, i + 1, i + 2, i + 3);
        }

        void Add(Vector3 position, Vector3 normal, Vector2 uv)
        {
            vertices.Add(position);
            normals.Add(normal);
            uvs.Add(uv);
        }

        void Triangles(int a, int b, int c, int d)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }
    }

    /// <summary>実行時に作ったメッシュを、保存されない子オブジェクトとして持つ。</summary>
    public class GeneratedMeshes
    {
        readonly List<GameObject> objects = new();
        readonly List<Mesh> meshes = new();

        public GameObject Add(Transform parent, string name, MeshWriter writer, Material material)
        {
            return writer.IsEmpty ? null : Add(parent, writer.ToMesh(name), material);
        }

        public GameObject Add(Transform parent, string name, Vector3[] vertices, Vector2[] uvs, int[] triangles, Material material)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateNormals();
            return Add(parent, mesh, material);
        }

        GameObject Add(Transform parent, Mesh mesh, Material material)
        {
            var child = new GameObject(mesh.name) { hideFlags = HideFlags.DontSave };
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            meshes.Add(mesh);
            objects.Add(child);
            return child;
        }

        public void Clear()
        {
            foreach (GameObject o in objects) Destroy(o);
            foreach (Mesh m in meshes) Destroy(m);
            objects.Clear();
            meshes.Clear();
        }

        static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
