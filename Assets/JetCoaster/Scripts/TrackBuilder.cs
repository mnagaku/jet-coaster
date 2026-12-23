using System.Collections.Generic;
using UnityEngine;

namespace JetCoaster
{
    /// <summary>コースの形から、レール、枕木、木の骨組みを組み立てる。</summary>
    [ExecuteAlways, RequireComponent(typeof(TrackPath))]
    public class TrackBuilder : MonoBehaviour
    {
        [SerializeField] Material wood;
        [SerializeField] Material rail;
        [SerializeField] Material footing;
        [SerializeField] Material chain;

        [Header("骨組み")]
        [SerializeField, Min(1f)] float bentSpacing = 4.2f;
        [SerializeField, Min(1f)] float levelHeight = 4.5f;
        [Tooltip("柱の上端が、コースの中心から左右に離れる距離")]
        [SerializeField, Min(1f)] float legOffset = 2f;
        [Tooltip("高さ1mごとに、柱の足元が外へ広がる量")]
        [SerializeField, Range(0f, 0.3f)] float legSpread = 0.06f;
        [Tooltip("球の通り道から、骨組みを離しておく距離")]
        [SerializeField, Min(0.5f)] float clearance = 1.75f;

        const float ChunkLength = 40f;
        const float CameraLane = 2f;
        const float TieSpacing = 0.9f;
        const float ChainTile = 0.8f;
        static readonly int BaseMapOffset = Shader.PropertyToID("_BaseMap_ST");

        readonly GeneratedMeshes generated = new();
        readonly List<Vector3> obstacles = new();
        TrackPath path;
        Renderer chainRenderer;
        MaterialPropertyBlock chainBlock;

        struct Bent
        {
            public bool HasLeft, HasRight;
            public Vector3 LeftTop, LeftFoot, RightTop, RightFoot;
            public float Distance;
        }

        void OnEnable()
        {
            path = GetComponent<TrackPath>();
            path.Rebuilt += Build;
            path.EnsureBuilt();
            Build();
        }

        void OnDisable()
        {
            path.Rebuilt -= Build;
            generated.Clear();
        }

        void Update()
        {
            if (!Application.isPlaying || chainRenderer == null) return;
            chainBlock ??= new MaterialPropertyBlock();
            float offset = Mathf.Repeat(-Time.time * path.LiftSpeed / ChainTile, 1f);
            chainBlock.SetVector(BaseMapOffset, new Vector4(1f, 1f, 0f, offset));
            chainRenderer.SetPropertyBlock(chainBlock);
        }

        void Build()
        {
            generated.Clear();
            if (path.ControlPoints.Count < 4) return;

            obstacles.Clear();
            for (float s = 0f; s < path.Length; s += 0.8f)
            {
                // 球の通り道と、その上を通る追跡カメラの通り道
                TrackFrame f = path.Evaluate(s);
                obstacles.Add(f.Position);
                obstacles.Add(f.Offset(0f, CameraLane));
            }

            List<Bent> bents = PlaceBents();
            int chunks = Mathf.CeilToInt(path.Length / ChunkLength);
            for (int i = 0; i < chunks; i++)
            {
                float from = i * ChunkLength, to = Mathf.Min(path.Length, from + ChunkLength);
                BuildTrack(from, to, i);
                BuildFrame(bents, from, to, i);
            }

            var links = new MeshWriter();
            links.Ribbon(path, 0f, path.LiftEnd, 0.5f, 0.34f, -path.RailDrop - 0.12f, ChainTile);
            GameObject chainObject = generated.Add(transform, "Lift Chain", links, chain);
            chainRenderer = chainObject != null ? chainObject.GetComponent<Renderer>() : null;
        }

        void BuildTrack(float from, float to, int index)
        {
            float half = path.Gauge * 0.5f, drop = path.RailDrop, r = path.RailRadius;
            var steel = new MeshWriter();
            var timber = new MeshWriter();

            foreach (float side in new[] { -half, half })
            {
                var tube = new Vector2[10];
                for (int k = 0; k < tube.Length; k++)
                {
                    float a = k * Mathf.PI * 2f / tube.Length;
                    tube[k] = new Vector2(side + Mathf.Cos(a) * r, -drop + Mathf.Sin(a) * r);
                }
                steel.Sweep(path, from, to, 0.5f, tube, true, new Vector2(1f, 1f));
                timber.Sweep(path, from, to, 0.5f, Rect(side, -drop - 0.17f, 0.18f, 0.26f), false, new Vector2(0.25f, 0.3f));
                timber.Sweep(path, from, to, 0.5f, Rect(side * 1.7f, -drop - 0.62f, 0.2f, 0.36f), false, new Vector2(0.25f, 0.3f));
            }

            for (int k = Mathf.CeilToInt(from / TieSpacing); k * TieSpacing < to; k++)
            {
                TrackFrame f = path.Evaluate(k * TieSpacing);
                float up = -drop - 0.37f;
                timber.Beam(f.Offset(-1.25f, up), f.Offset(1.25f, up), f.Tangent, 0.24f, 0.14f);
            }

            // リフトの横に、点検用の通路と手すりを付ける
            if (from < path.LiftEnd) BuildWalkway(timber, from, Mathf.Min(to, path.LiftEnd));

            generated.Add(transform, $"Rails {index}", steel, rail);
            generated.Add(transform, $"Ties {index}", timber, wood);
        }

        void BuildWalkway(MeshWriter timber, float from, float to)
        {
            const float step = 2.4f;
            for (float s = from; s < to; s += step)
            {
                TrackFrame a = path.Evaluate(s), b = path.Evaluate(Mathf.Min(s + step, to));
                float floor = -path.RailDrop - 0.4f;
                timber.Beam(a.Offset(1.6f, floor), b.Offset(1.6f, floor), a.Right, 0.7f, 0.06f);
                Vector3 postFoot = a.Offset(1.95f, floor - 0.1f);
                timber.Beam(postFoot, postFoot + Vector3.up * 1.2f, a.Tangent, 0.08f, 0.08f);
                foreach (float h in new[] { 0.55f, 1.1f })
                    timber.Beam(postFoot + Vector3.up * h, b.Offset(1.95f, floor - 0.1f) + Vector3.up * h, a.Right, 0.05f, 0.1f);
            }
        }

        List<Bent> PlaceBents()
        {
            var bents = new List<Bent>();
            float travelled = bentSpacing;
            Vector3 previous = path.Evaluate(0f).Position;
            for (float s = 0f; s < path.Length; s += 0.5f)
            {
                TrackFrame f = path.Evaluate(s);
                travelled += Vector3.ProjectOnPlane(f.Position - previous, Vector3.up).magnitude;
                previous = f.Position;
                if (travelled < bentSpacing) continue;

                float drop = -path.RailDrop - 0.9f;
                var bent = new Bent { Distance = s, LeftTop = f.Offset(-legOffset, drop), RightTop = f.Offset(legOffset, drop) };
                Vector3 outward = Vector3.ProjectOnPlane(f.Right, Vector3.up).normalized;
                bent.HasLeft = FindFoot(bent.LeftTop, -outward, out bent.LeftFoot);
                bent.HasRight = FindFoot(bent.RightTop, outward, out bent.RightFoot);

                // 両側とも下のコースに当たる場所は、少し先で試し直す
                if (!bent.HasLeft && !bent.HasRight) continue;
                bents.Add(bent);
                travelled = 0f;
            }
            return bents;
        }

        bool FindFoot(Vector3 top, Vector3 outward, out Vector3 foot)
        {
            foreach (float extra in new[] { 0f, 1.5f, 3f, 4.5f, 6f, -1.5f })
            {
                foot = new Vector3(top.x, 0f, top.z) + outward * (top.y * legSpread + extra);
                if (IsClear(top, foot)) return true;
            }
            foot = default;
            return false;
        }

        void BuildFrame(List<Bent> bents, float from, float to, int index)
        {
            var timber = new MeshWriter();
            var stone = new MeshWriter();
            for (int i = 0; i < bents.Count; i++)
            {
                Bent bent = bents[i];
                if (bent.Distance < from || bent.Distance >= to) continue;
                TrackFrame f = path.Evaluate(bent.Distance);
                timber.Beam(bent.LeftTop - f.Right * 0.25f, bent.RightTop + f.Right * 0.25f, f.Tangent, 0.26f, 0.34f);
                if (bent.HasLeft) Leg(timber, stone, bent.LeftTop, bent.LeftFoot, f.Tangent);
                if (bent.HasRight) Leg(timber, stone, bent.RightTop, bent.RightFoot, f.Tangent);
                if (bent.HasLeft && bent.HasRight) Lattice(timber, bent.LeftTop, bent.LeftFoot, bent.RightTop, bent.RightFoot, true);

                Bent next = bents[(i + 1) % bents.Count];
                if (Vector3.Distance(bent.LeftTop, next.LeftTop) > bentSpacing * 3f) continue;
                bool diagonal = i % 3 == 0;
                if (bent.HasLeft && next.HasLeft) Lattice(timber, bent.LeftTop, bent.LeftFoot, next.LeftTop, next.LeftFoot, diagonal);
                if (bent.HasRight && next.HasRight) Lattice(timber, bent.RightTop, bent.RightFoot, next.RightTop, next.RightFoot, diagonal);
            }
            generated.Add(transform, $"Frame {index}", timber, wood);
            generated.Add(transform, $"Footings {index}", stone, footing);
        }

        static void Leg(MeshWriter timber, MeshWriter stone, Vector3 top, Vector3 foot, Vector3 tangent)
        {
            Vector3 side = Vector3.ProjectOnPlane(tangent, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.forward;
            timber.Beam(foot, top, side, 0.28f, 0.28f);
            stone.Beam(foot - Vector3.up * 0.3f, foot + Vector3.up * 0.25f, side, 0.7f, 0.7f);
        }

        /// <summary>2本の柱を、一定の高さごとの横木と筋交いでつなぐ。</summary>
        void Lattice(MeshWriter timber, Vector3 topA, Vector3 footA, Vector3 topB, Vector3 footB, bool diagonal)
        {
            Vector3 facing = Vector3.Cross(Vector3.up, footB - footA).normalized;
            float limit = Mathf.Min(topA.y, topB.y);
            for (int level = 0; level * levelHeight < limit; level++)
            {
                float low = level == 0 ? 0.3f : level * levelHeight;
                float high = Mathf.Min((level + 1) * levelHeight, limit);
                Vector3 a = At(topA, footA, low), b = At(topB, footB, low);
                Vector3 c = At(topA, footA, high), d = At(topB, footB, high);
                if (level > 0) Brace(timber, a, b, facing, 0f, 0.1f, 0.24f);
                if (!diagonal || high - low < 1.5f) continue;
                Brace(timber, a, d, facing, 0.12f, 0.07f, 0.18f);
                Brace(timber, b, c, facing, -0.12f, 0.07f, 0.18f);
            }
        }

        void Brace(MeshWriter timber, Vector3 a, Vector3 b, Vector3 facing, float shift, float width, float height)
        {
            if (!IsClear(a, b)) return;
            timber.Beam(a + facing * shift, b + facing * shift, facing, width, height);
        }

        static Vector3 At(Vector3 top, Vector3 foot, float height) => Vector3.Lerp(foot, top, height / top.y);

        /// <summary>線分 ab が、コースのどの部分でも球の通り道に入らないか。</summary>
        bool IsClear(Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float inverse = 1f / Mathf.Max(ab.sqrMagnitude, 1e-6f), limit = clearance * clearance;
            float low = Mathf.Min(a.y, b.y) - clearance, high = Mathf.Max(a.y, b.y) + clearance;
            foreach (Vector3 p in obstacles)
            {
                if (p.y < low || p.y > high) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) * inverse);
                if ((a + ab * t - p).sqrMagnitude < limit) return false;
            }
            return true;
        }

        static Vector2[] Rect(float x, float y, float width, float height)
        {
            float w = width * 0.5f, h = height * 0.5f;
            return new[] { new Vector2(x - w, y + h), new Vector2(x + w, y + h), new Vector2(x + w, y - h), new Vector2(x - w, y - h) };
        }
    }
}
