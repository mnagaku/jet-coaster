using UnityEngine;

namespace JetCoaster
{
    /// <summary>追っている球に周りの景色を映すため、反射プローブを球と一緒に動かして描き直す。</summary>
    [RequireComponent(typeof(ReflectionProbe))]
    public class BallReflection : MonoBehaviour
    {
        [SerializeField] CoasterSimulation simulation;

        ReflectionProbe probe;
        int render = -1;

        void Awake() => probe = GetComponent<ReflectionProbe>();

        void LateUpdate()
        {
            CoasterSimulation.Ball ball = simulation.Followed;
            if (ball == null) return;
            transform.position = ball.Transform.position;
            if (render < 0 || probe.IsFinishedRendering(render)) render = probe.RenderProbe();
        }
    }
}
