using UnityEngine;
using UnityEngine.UIElements;

namespace JetCoaster
{
    /// <summary>速さ、高さ、荷重の表示と、操作ボタン。</summary>
    [RequireComponent(typeof(UIDocument))]
    public class Hud : MonoBehaviour
    {
        [SerializeField] CoasterSimulation simulation;
        [SerializeField] CameraDirector director;

        Label speed, height, load, status;
        Button cameraButton, followButton, addButton;
        float smoothLoad = 1f;

        void OnEnable()
        {
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            speed = root.Q<Label>("speed");
            height = root.Q<Label>("height");
            load = root.Q<Label>("load");
            status = root.Q<Label>("status");
            cameraButton = root.Q<Button>("camera");
            followButton = root.Q<Button>("follow");
            addButton = root.Q<Button>("add");

            cameraButton.clicked += director.NextMode;
            followButton.clicked += simulation.FollowNext;
            addButton.clicked += simulation.AddBall;
            director.ModeChanged += ShowMode;
            ShowMode(director.Mode);
        }

        void OnDisable()
        {
            cameraButton.clicked -= director.NextMode;
            followButton.clicked -= simulation.FollowNext;
            addButton.clicked -= simulation.AddBall;
            director.ModeChanged -= ShowMode;
        }

        void ShowMode(CameraMode mode) => cameraButton.text = $"CAMERA: {mode.ToString().ToUpperInvariant()}";

        void Update()
        {
            CoasterSimulation.Ball ball = simulation.Followed;
            if (ball == null) return;
            TrackPath path = simulation.Path;
            TrackFrame frame = path.Evaluate(ball.Distance);
            float g = path.ContactAcceleration(frame, ball.Speed).magnitude / path.Gravity;
            smoothLoad = Mathf.Lerp(smoothLoad, g, 1f - Mathf.Exp(-10f * Time.deltaTime));

            speed.text = (Mathf.Abs(ball.Speed) * 3.6f).ToString("0");
            height.text = frame.Position.y.ToString("0.0");
            load.text = smoothLoad.ToString("0.0");
            status.text = path.IsLift(ball.Distance) ? "LIFT HILL" : path.IsBrake(ball.Distance) ? "BRAKES" : "";
            followButton.text = $"BALL {simulation.FollowedNumber} / {simulation.Count}";
            addButton.SetEnabled(simulation.CanAddBall);
        }
    }
}
