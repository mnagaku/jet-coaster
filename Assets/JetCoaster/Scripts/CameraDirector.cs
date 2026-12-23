using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JetCoaster
{
    public enum CameraMode { Chase, Ride, Trackside, Orbit }

    /// <summary>追う球を写すカメラ。キー操作と画面のボタンの両方から切り替える。</summary>
    [RequireComponent(typeof(Camera))]
    public class CameraDirector : MonoBehaviour
    {
        [SerializeField] CoasterSimulation simulation;
        [SerializeField] CameraMode mode = CameraMode.Chase;

        [Header("操作")]
        [SerializeField] InputAction nextCamera = new("NextCamera", InputActionType.Button, "<Keyboard>/c");
        [SerializeField] InputAction nextBall = new("NextBall", InputActionType.Button, "<Keyboard>/tab");
        [SerializeField] InputAction addBall = new("AddBall", InputActionType.Button, "<Keyboard>/space");
        [SerializeField] InputAction drag = new("Drag", InputActionType.Button, "<Pointer>/press");
        [SerializeField] InputAction look = new("Look", InputActionType.Value, "<Pointer>/delta");
        [SerializeField] InputAction zoom = new("Zoom", InputActionType.Value, "<Mouse>/scroll/y");

        [Header("追跡")]
        [SerializeField] float chaseDistance = 9f;
        [SerializeField] float chaseHeight = 2.6f;

        [Header("全景")]
        [SerializeField] Vector3 orbitCenter = new(0f, 14f, 0f);
        [SerializeField] float orbitRadius = 120f;
        [SerializeField] float orbitSpeed = 5f;

        const float TracksideSpacing = 55f;

        Camera view;
        CoasterSimulation.Ball lastBall;
        bool snap = true;
        bool dragging;
        float yaw = 215f, pitch = 20f;
        int tracksideSpot = -1;
        Vector3 tracksidePosition;
        Vector3 smoothUp = Vector3.up;

        public CameraMode Mode => mode;
        public event Action<CameraMode> ModeChanged;

        void Awake() => view = GetComponent<Camera>();

        void OnEnable()
        {
            nextCamera.performed += OnNextCamera;
            nextBall.performed += OnNextBall;
            addBall.performed += OnAddBall;
            drag.performed += OnDragStart;
            drag.canceled += OnDragEnd;
            look.performed += OnLook;
            zoom.performed += OnZoom;
            foreach (InputAction action in new[] { nextCamera, nextBall, addBall, drag, look, zoom }) action.Enable();
        }

        void OnDisable()
        {
            foreach (InputAction action in new[] { nextCamera, nextBall, addBall, drag, look, zoom }) action.Disable();
            nextCamera.performed -= OnNextCamera;
            nextBall.performed -= OnNextBall;
            addBall.performed -= OnAddBall;
            drag.performed -= OnDragStart;
            drag.canceled -= OnDragEnd;
            look.performed -= OnLook;
            zoom.performed -= OnZoom;
            dragging = false;
        }

        public void NextMode() => SetMode((CameraMode)(((int)mode + 1) % 4));

        public void SetMode(CameraMode value)
        {
            mode = value;
            snap = true;
            ModeChanged?.Invoke(mode);
        }

        void OnNextCamera(InputAction.CallbackContext _) => NextMode();
        void OnNextBall(InputAction.CallbackContext _) => simulation.FollowNext();
        void OnAddBall(InputAction.CallbackContext _) => simulation.AddBall();
        void OnDragStart(InputAction.CallbackContext _) => dragging = true;
        void OnDragEnd(InputAction.CallbackContext _) => dragging = false;

        void OnLook(InputAction.CallbackContext context)
        {
            if (!dragging || mode != CameraMode.Orbit) return;
            Vector2 delta = context.ReadValue<Vector2>() * (180f / Mathf.Max(1, Screen.height));
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, 3f, 80f);
        }

        void OnZoom(InputAction.CallbackContext context)
        {
            if (mode != CameraMode.Orbit) return;
            orbitRadius = Mathf.Clamp(orbitRadius * (1f - Mathf.Clamp(context.ReadValue<float>(), -1f, 1f) * 0.08f), 25f, 200f);
        }

        void LateUpdate()
        {
            CoasterSimulation.Ball ball = simulation.Followed;
            if (ball == null) return;
            if (ball != lastBall) snap = true;
            lastBall = ball;

            switch (mode)
            {
                case CameraMode.Chase: Chase(ball); break;
                case CameraMode.Ride: Ride(ball); break;
                case CameraMode.Trackside: Trackside(ball); break;
                case CameraMode.Orbit: Orbit(); break;
            }
            snap = false;
        }

        // 球の少し後ろのレール上から追うので、ループの中でも骨組みにぶつからない
        void Chase(CoasterSimulation.Ball ball)
        {
            TrackFrame behind = simulation.Path.Evaluate(ball.Distance - chaseDistance);
            TrackFrame at = simulation.Path.Evaluate(ball.Distance);
            Up((behind.Up + at.Up).normalized, 6f);
            Vector3 position = behind.Position + smoothUp * chaseHeight;
            Vector3 target = at.Position + at.Tangent * 2f + smoothUp * 0.4f;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, smoothUp));
            FieldOfView(Mathf.Lerp(52f, 74f, Mathf.Abs(ball.Speed) / 22f));
        }

        void Ride(CoasterSimulation.Ball ball)
        {
            TrackFrame at = simulation.Path.Evaluate(ball.Distance + simulation.Path.BallRadius * 1.3f);
            TrackFrame ahead = simulation.Path.Evaluate(ball.Distance + 9f);
            Up(at.Up, 12f);
            Vector3 position = at.Position + at.Up * 0.7f;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(ahead.Position + ahead.Up * 0.3f - position, smoothUp));
            FieldOfView(Mathf.Lerp(65f, 85f, Mathf.Abs(ball.Speed) / 22f));
        }

        void Trackside(CoasterSimulation.Ball ball)
        {
            int spots = Mathf.Max(1, Mathf.RoundToInt(simulation.Path.Length / TracksideSpacing));
            float spacing = simulation.Path.Length / spots;
            int spot = (int)(ball.Distance / spacing) % spots;
            if (spot != tracksideSpot) snap = true;
            tracksideSpot = spot;

            if (snap) tracksidePosition = FindOpenSpot(simulation.Path.Evaluate((spot + 0.6f) * spacing));
            Vector3 position = tracksidePosition;
            Vector3 toBall = ball.Transform.position - position;
            Quaternion wanted = Quaternion.LookRotation(toBall);
            Quaternion rotation = snap ? wanted : Quaternion.Slerp(transform.rotation, wanted, Smooth(14f));
            transform.SetPositionAndRotation(position, rotation);
            smoothUp = Vector3.up;
            FieldOfView(Mathf.Clamp(Mathf.Atan2(7f, toBall.magnitude) * Mathf.Rad2Deg * 2f, 22f, 62f));
        }

        /// <summary>コースの脇で、ほかのレールや骨組みからなるべく離れた場所を選ぶ。</summary>
        Vector3 FindOpenSpot(in TrackFrame f)
        {
            Vector3 aside = Vector3.ProjectOnPlane(f.Right, Vector3.up).normalized;
            Vector3 best = f.Position;
            float bestScore = float.NegativeInfinity;
            foreach (float side in new[] { -11f, 11f, -17f, 17f })
                foreach (float height in new[] { 3.5f, 8f })
                {
                    Vector3 candidate = f.Position + aside * side + Vector3.up * height;
                    float nearest = float.PositiveInfinity;
                    for (float s = 0f; s < simulation.Path.Length; s += 2f)
                    {
                        // 骨組みはレールから地面まで続くので、レールより低い場所では水平の距離で比べる
                        Vector3 gap = simulation.Path.Evaluate(s).Position - candidate;
                        if (gap.y > 0f) gap.y = 0f;
                        nearest = Mathf.Min(nearest, gap.magnitude);
                    }
                    float score = Mathf.Min(nearest, 11f) - Mathf.Abs(side) * 0.05f - height * 0.05f;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = candidate;
                }
            return best;
        }

        void Orbit()
        {
            if (!dragging) yaw += orbitSpeed * Time.deltaTime;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(orbitCenter - rotation * Vector3.forward * orbitRadius, rotation);
            smoothUp = Vector3.up;
            FieldOfView(45f);
        }

        void Up(Vector3 target, float rate) => smoothUp = snap ? target : Vector3.Slerp(smoothUp, target, Smooth(rate)).normalized;

        void FieldOfView(float target) => view.fieldOfView = snap ? target : Mathf.Lerp(view.fieldOfView, target, Smooth(3f));

        static float Smooth(float rate) => 1f - Mathf.Exp(-rate * Time.deltaTime);
    }
}
