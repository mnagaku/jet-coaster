using UnityEngine;

namespace JetCoaster
{
    /// <summary>コースの周りの平地、遠くの丘、針葉樹の林を作る。</summary>
    [ExecuteAlways]
    public class Scenery : MonoBehaviour
    {
        [SerializeField] TrackPath path;
        [SerializeField] Material ground;
        [SerializeField] Material leaves;
        [SerializeField] Material trunk;
        [SerializeField, Min(50f)] float size = 1400f;
        [Tooltip("この半径の内側は平らにする")]
        [SerializeField, Min(10f)] float flatRadius = 120f;
        [SerializeField] float hillHeight = 60f;
        [SerializeField, Range(0, 3000)] int treeCount = 1400;
        [SerializeField, Min(3f)] float treeClearance = 9f;
        [SerializeField] int seed = 3;

        readonly GeneratedMeshes generated = new();

        void OnEnable()
        {
            path.Rebuilt += Build;
            Build();
        }

        void OnDisable()
        {
            path.Rebuilt -= Build;
            generated.Clear();
        }

        float Height(float x, float z)
        {
            float distance = Mathf.Sqrt(x * x + z * z);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatRadius, size * 0.32f, distance));
            float hills = Mathf.PerlinNoise(x * 0.006f + 31.7f, z * 0.006f + 12.3f) * 0.75f + Mathf.PerlinNoise(x * 0.02f + 5f, z * 0.02f + 9f) * 0.25f;
            return rise * hills * hillHeight;
        }

        void Build()
        {
            generated.Clear();
            path.EnsureBuilt();
            if (path.ControlPoints.Count < 4) return;
            BuildGround();
            PlantTrees();
        }

        void BuildGround()
        {
            const int cells = 180;
            var vertices = new Vector3[(cells + 1) * (cells + 1)];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[cells * cells * 6];
            for (int z = 0, i = 0; z <= cells; z++)
                for (int x = 0; x <= cells; x++, i++)
                {
                    float px = (x / (float)cells - 0.5f) * size, pz = (z / (float)cells - 0.5f) * size;
                    vertices[i] = new Vector3(px, Height(px, pz), pz);
                    uvs[i] = new Vector2(px, pz) / 24f;
                }
            for (int z = 0, t = 0; z < cells; z++)
                for (int x = 0; x < cells; x++)
                {
                    int a = z * (cells + 1) + x, b = a + cells + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = b + 1;
                    triangles[t++] = a; triangles[t++] = b + 1; triangles[t++] = a + 1;
                }
            generated.Add(transform, "Ground", vertices, uvs, triangles, ground);
        }

        void PlantTrees()
        {
            var random = new System.Random(seed);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

            const int cells = 4;
            var foliage = new MeshWriter[cells * cells];
            var wood = new MeshWriter[cells * cells];
            for (int i = 0; i < foliage.Length; i++)
            {
                foliage[i] = new MeshWriter();
                wood[i] = new MeshWriter();
            }

            float reach = size * 0.27f;
            for (int i = 0; i < treeCount; i++)
            {
                float angle = Range(0f, Mathf.PI * 2f), radius = Mathf.Sqrt(Range(0.004f, 1f)) * reach;
                float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
                bool inside = radius < flatRadius;
                if (inside && Range(0f, 1f) < 0.45f) continue;
                if (inside && !IsAwayFromTrack(x, z)) continue;

                int cell = Mathf.Clamp((int)((x / size + 0.5f) * cells), 0, cells - 1) + cells * Mathf.Clamp((int)((z / size + 0.5f) * cells), 0, cells - 1);
                float height = Range(5f, 11f), width = height * Range(0.2f, 0.27f), shade = Range(0.02f, 0.98f);
                var foot = new Vector3(x, Height(x, z) - 0.2f, z);
                wood[cell].Cone(foot, height * 0.3f, width * 0.16f, width * 0.12f, 6, 0.5f);
                for (int layer = 0; layer < 3; layer++)
                    foliage[cell].Cone(foot + Vector3.up * (height * (0.18f + 0.24f * layer)), height * 0.36f, width * (1f - 0.27f * layer), 0f, 8, shade);
            }
            for (int i = 0; i < foliage.Length; i++)
            {
                generated.Add(transform, $"Trees {i}", foliage[i], leaves);
                generated.Add(transform, $"Trunks {i}", wood[i], trunk);
            }
        }

        bool IsAwayFromTrack(float x, float z)
        {
            for (float s = 0f; s < path.Length; s += 3f)
            {
                Vector3 p = path.Evaluate(s).Position;
                if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < treeClearance * treeClearance) return false;
            }
            return true;
        }
    }
}
