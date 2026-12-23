using System.Collections.Generic;
using UnityEngine;

namespace JetCoaster
{
    /// <summary>レールの上を転がる金属球をまとめて動かす。球どうしがぶつかると速度をやり取りする。</summary>
    [DefaultExecutionOrder(-50)]
    public class CoasterSimulation : MonoBehaviour
    {
        public class Ball
        {
            public Transform Transform;
            public float Distance;
            public float Speed;
            public float StoppedFor;
        }

        [SerializeField] TrackPath path;
        [SerializeField] GameObject ballPrefab;
        [SerializeField, Range(1, 12)] int maxBalls = 8;
        [Tooltip("開始時の球の位置（リフトの長さに対する割合）。先頭の球をカメラが追う")]
        [SerializeField] float[] startOnLift = { 0.8f, 0.45f, 0.1f };
        [SerializeField, Range(0f, 1f)] float bounciness = 0.9f;

        const float MaxStep = 1f / 240f;
        const float RescueDelay = 3f;

        readonly List<Ball> balls = new();
        int waiting;
        int followed;

        public TrackPath Path => path;
        public int Count => balls.Count + waiting;
        public int MaxBalls => maxBalls;
        public Ball Followed => balls.Count > 0 ? balls[followed % balls.Count] : null;
        public int FollowedNumber => balls.Count > 0 ? followed % balls.Count + 1 : 0;
        public bool CanAddBall => Count < maxBalls;

        void Start()
        {
            path.EnsureBuilt();
            foreach (float t in startOnLift) Spawn(path.LiftEnd * t);
        }

        void Update()
        {
            // 処理落ちしても球が飛ばないように、1フレームで進める時間に上限を設ける
            float remaining = Mathf.Min(Time.deltaTime, 0.1f);
            while (remaining > 0f)
            {
                float dt = Mathf.Min(remaining, MaxStep);
                Advance(dt);
                remaining -= dt;
            }
            if (waiting > 0 && IsFree(2f))
            {
                waiting--;
                Spawn(2f);
            }
            foreach (Ball ball in balls) ball.Transform.position = path.Evaluate(ball.Distance).Position;
        }

        public void AddBall()
        {
            if (CanAddBall) waiting++;
        }

        public void FollowNext()
        {
            if (balls.Count > 0) followed = (followed + 1) % balls.Count;
        }

        void Spawn(float distance)
        {
            GameObject instance = Instantiate(ballPrefab, transform);
            instance.name = $"Ball {balls.Count + 1}";
            instance.transform.localScale = Vector3.one * (path.BallRadius * 2f);
            instance.transform.SetPositionAndRotation(path.Evaluate(distance).Position, Random.rotationUniform);
            balls.Add(new Ball { Transform = instance.transform, Distance = distance, Speed = path.LiftSpeed });
        }

        void Advance(float dt)
        {
            float degrees = Mathf.Rad2Deg * dt / path.RollingRadius;
            foreach (Ball ball in balls)
            {
                path.Step(ref ball.Distance, ref ball.Speed, dt);
                Vector3 axis = path.Evaluate(ball.Distance).Right;
                ball.Transform.rotation = Quaternion.AngleAxis(ball.Speed * degrees, axis) * ball.Transform.rotation;

                // 衝突で勢いを失い、谷で止まった球はリフトに戻す
                ball.StoppedFor = Mathf.Abs(ball.Speed) < 0.3f ? ball.StoppedFor + dt : 0f;
                if (ball.StoppedFor > RescueDelay && IsFree(2f))
                {
                    ball.Distance = 2f;
                    ball.Speed = path.LiftSpeed;
                    ball.StoppedFor = 0f;
                }
            }
            for (int i = 0; i < balls.Count; i++)
                for (int j = i + 1; j < balls.Count; j++)
                    Collide(balls[i], balls[j]);
        }

        void Collide(Ball a, Ball b)
        {
            float gap = Gap(a.Distance, b.Distance);
            float overlap = path.BallRadius * 2f - Mathf.Abs(gap);
            if (overlap <= 0f) return;

            (Ball back, Ball front) = gap > 0f ? (a, b) : (b, a);
            float closing = back.Speed - front.Speed;
            if (closing > 0f)
            {
                float mean = (back.Speed + front.Speed) * 0.5f;
                back.Speed = mean - closing * bounciness * 0.5f;
                front.Speed = mean + closing * bounciness * 0.5f;
            }
            back.Distance = path.Wrap(back.Distance - overlap * 0.5f);
            front.Distance = path.Wrap(front.Distance + overlap * 0.5f);
        }

        bool IsFree(float distance)
        {
            foreach (Ball ball in balls)
                if (Mathf.Abs(Gap(distance, ball.Distance)) < path.BallRadius * 4f) return false;
            return true;
        }

        /// <summary>from から to までの、コースに沿った符号付きの近い方の距離。</summary>
        float Gap(float from, float to) => Mathf.Repeat(to - from + path.Length * 0.5f, path.Length) - path.Length * 0.5f;
    }
}
