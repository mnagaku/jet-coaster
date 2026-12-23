using System;
using System.Collections.Generic;
using UnityEngine;

namespace JetCoaster
{
    /// <summary>レール上の1点。position は球の中心が通る位置で、レールはその下（-up 側）にある。</summary>
    public struct TrackFrame
    {
        public Vector3 Position;
        public Vector3 Tangent;
        public Vector3 Up;
        /// <summary>曲率ベクトル（向き = 曲がりの中心、大きさ = 1 / 半径）。</summary>
        public Vector3 Curvature;

        public Vector3 Right => Vector3.Cross(Up, Tangent);

        public Vector3 Offset(float right, float up) => Position + Right * right + Up * up;
    }

    /// <summary>
    /// 制御点を閉じた3次Bスプラインでつないだコース。
    /// 球の速度を先に計算し、重力と遠心力の合力がレールへ垂直に向くように、各地点のバンク角を決める。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public class TrackPath : MonoBehaviour
    {
        const float SampleSpacing = 0.25f;
        const int SplineSteps = 32;

        [Header("コース")]
        [SerializeField] List<Vector3> controlPoints = new();
        [Tooltip("リフトが終わる制御点（リフトは制御点 0 から始まる）")]
        [SerializeField] int liftEndPoint;
        [Tooltip("ブレーキが始まる制御点（コースの最後まで続く）")]
        [SerializeField] int brakeStartPoint;

        [Header("球とレール")]
        [SerializeField, Min(0.1f)] float ballRadius = 0.9f;
        [SerializeField, Min(0.1f)] float gauge = 1.1f;
        [SerializeField, Min(0.01f)] float railRadius = 0.06f;

        [Header("運動")]
        [SerializeField] float gravity = 9.81f;
        [Tooltip("レールに押し付けられる力に比例する抵抗")]
        [SerializeField] float rollingResistance = 0.008f;
        [Tooltip("速度の2乗に比例する空気抵抗")]
        [SerializeField] float airDrag = 0.0008f;
        [SerializeField, Min(0.5f)] float liftSpeed = 4f;
        [SerializeField] float brakeDeceleration = 9f;

        TrackFrame[] samples;
        float spacing;

        public event Action Rebuilt;

        public List<Vector3> ControlPoints => controlPoints;
        public float Length { get; private set; }
        public float LiftEnd { get; private set; }
        public float BrakeStart { get; private set; }
        public float BallRadius => ballRadius;
        public float Gauge => gauge;
        public float RailRadius => railRadius;
        public float Gravity => gravity;
        public float LiftSpeed => liftSpeed;

        /// <summary>球の中心から、2本のレールの中心を結ぶ線までの距離。</summary>
        public float RailDrop
        {
            get
            {
                float reach = ballRadius + railRadius;
                return Mathf.Sqrt(Mathf.Max(0.01f, reach * reach - gauge * gauge * 0.25f));
            }
        }

        /// <summary>接点は球の真下ではないので、転がり半径は球の半径より小さい。</summary>
        public float RollingRadius => ballRadius * RailDrop / (ballRadius + railRadius);

        /// <summary>落下のエネルギーの一部が回転に使われるため、加速はこの割合に減る（中実球）。</summary>
        float AccelerationFactor
        {
            get
            {
                float ratio = ballRadius / RollingRadius;
                return 1f / (1f + 0.4f * ratio * ratio);
            }
        }

        void OnEnable() => Rebuild();

        void OnValidate()
        {
            if (samples != null) samples = null;
        }

        public void SetCourse(IEnumerable<Vector3> points, int liftEnd, int brakeStart)
        {
            controlPoints = new List<Vector3>(points);
            liftEndPoint = liftEnd;
            brakeStartPoint = brakeStart;
            Rebuild();
        }

        public void EnsureBuilt()
        {
            if (samples == null) Rebuild();
        }

        public void Rebuild()
        {
            if (controlPoints.Count < 4)
            {
                samples = null;
                return;
            }

            Sample();
            BankForDesignSpeed();
            Rebuilt?.Invoke();
        }

        public float Wrap(float distance) => Mathf.Repeat(distance, Length);

        public TrackFrame Evaluate(float distance)
        {
            EnsureBuilt();
            float x = Wrap(distance) / spacing;
            int i = Mathf.Min((int)x, samples.Length - 1);
            ref TrackFrame a = ref samples[i];
            ref TrackFrame b = ref samples[(i + 1) % samples.Length];
            float t = x - i;
            var frame = new TrackFrame
            {
                Position = Vector3.LerpUnclamped(a.Position, b.Position, t),
                Tangent = Vector3.LerpUnclamped(a.Tangent, b.Tangent, t).normalized,
                Curvature = Vector3.LerpUnclamped(a.Curvature, b.Curvature, t)
            };
            frame.Up = Vector3.ProjectOnPlane(Vector3.LerpUnclamped(a.Up, b.Up, t), frame.Tangent).normalized;
            return frame;
        }

        public bool IsLift(float distance) => distance < LiftEnd;
        public bool IsBrake(float distance) => distance >= BrakeStart;

        /// <summary>レールが球を押す加速度。重力のうちレールに垂直な分と、曲がるための向心加速度の和。</summary>
        public Vector3 ContactAcceleration(in TrackFrame frame, float speed) =>
            speed * speed * frame.Curvature + Vector3.ProjectOnPlane(Vector3.up * gravity, frame.Tangent);

        /// <summary>球を dt 秒だけ進める。distance は 0 〜 Length に収めて返す。</summary>
        public void Step(ref float distance, ref float speed, float dt)
        {
            TrackFrame frame = Evaluate(distance);
            float resistance = rollingResistance * ContactAcceleration(frame, speed).magnitude + airDrag * speed * speed;
            bool brake = IsBrake(distance);
            if (brake && speed > liftSpeed) resistance += brakeDeceleration;

            speed += -gravity * frame.Tangent.y * AccelerationFactor * dt;
            speed = Mathf.MoveTowards(speed, 0f, resistance * dt);

            // リフトのチェーンとブレーキ区間の送りローラーは、球を一定の速さ以上で運ぶ
            if ((brake || IsLift(distance)) && speed < liftSpeed) speed = liftSpeed;
            distance = Wrap(distance + speed * dt);
        }

        void Sample()
        {
            int n = controlPoints.Count;
            int count = n * SplineSteps;
            var fine = new TrackFrame[count + 1];
            var arc = new float[count + 1];
            for (int i = 0; i <= count; i++)
            {
                fine[i] = Spline(i / SplineSteps % n, i % SplineSteps / (float)SplineSteps);
                if (i > 0) arc[i] = arc[i - 1] + Vector3.Distance(fine[i - 1].Position, fine[i].Position);
            }

            Length = arc[count];
            LiftEnd = arc[Mathf.Clamp(liftEndPoint, 0, n) * SplineSteps];
            BrakeStart = arc[Mathf.Clamp(brakeStartPoint, 0, n) * SplineSteps];

            samples = new TrackFrame[Mathf.CeilToInt(Length / SampleSpacing)];
            spacing = Length / samples.Length;
            for (int i = 0, j = 0; i < samples.Length; i++)
            {
                float s = i * spacing;
                while (j < count - 1 && arc[j + 1] < s) j++;
                float t = Mathf.InverseLerp(arc[j], arc[j + 1], s);
                samples[i] = new TrackFrame
                {
                    Position = Vector3.Lerp(fine[j].Position, fine[j + 1].Position, t),
                    Tangent = Vector3.Lerp(fine[j].Tangent, fine[j + 1].Tangent, t).normalized,
                    Curvature = Vector3.Lerp(fine[j].Curvature, fine[j + 1].Curvature, t),
                    Up = Vector3.up
                };
            }
        }

        TrackFrame Spline(int segment, float t)
        {
            int n = controlPoints.Count;
            Vector3 a = controlPoints[(segment + n - 1) % n];
            Vector3 b = controlPoints[segment];
            Vector3 c = controlPoints[(segment + 1) % n];
            Vector3 d = controlPoints[(segment + 2) % n];
            float u = 1f - t, t2 = t * t, t3 = t2 * t;

            Vector3 position = (u * u * u * a + (3f * t3 - 6f * t2 + 4f) * b + (-3f * t3 + 3f * t2 + 3f * t + 1f) * c + t3 * d) / 6f;
            Vector3 first = (-u * u * a + (3f * t2 - 4f * t) * b + (-3f * t2 + 2f * t + 1f) * c + t2 * d) * 0.5f;
            Vector3 second = u * a + (3f * t - 2f) * b + (1f - 3f * t) * c + t * d;

            float length = first.magnitude;
            Vector3 tangent = first / length;
            return new TrackFrame
            {
                Position = position,
                Tangent = tangent,
                Curvature = Vector3.ProjectOnPlane(second, tangent) / (length * length)
            };
        }

        void BankForDesignSpeed()
        {
            float speed = liftSpeed;
            var ups = new Vector3[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                ups[i] = ContactAcceleration(samples[i], speed).normalized;

                // 途中で止まる形のコースでも、バンクの計算は続けられるようにする
                float target = (i + 1) * spacing, distance = i * spacing;
                for (int guard = 0; guard < 64 && distance < target && i < samples.Length - 1; guard++)
                {
                    float before = distance;
                    Step(ref distance, ref speed, 0.005f);
                    if (speed < 1f) speed = 1f;
                    if (distance < before) break;
                }
            }

            const int radius = 6;
            for (int i = 0; i < samples.Length; i++)
            {
                Vector3 sum = Vector3.zero;
                for (int k = -radius; k <= radius; k++)
                    sum += ups[(i + k + ups.Length) % ups.Length] * (radius + 1 - Mathf.Abs(k));
                samples[i].Up = Vector3.ProjectOnPlane(sum, samples[i].Tangent).normalized;
            }
        }
    }
}
