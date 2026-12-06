using UnityEngine;

/// <summary>
/// Deterministic kinematic platform. Publishes Velocity for riders.
/// Runs before the marble so both use the same step's motion.
/// Translates only; the platform keeps its starting rotation.
/// </summary>
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(Rigidbody))]
public class MovingPlatform : MonoBehaviour
{
    public enum PathType { PingPong, Orbit }

    [SerializeField] private PathType path = PathType.PingPong;
    [Tooltip("Seconds for a full cycle (there and back, or one revolution).")]
    [SerializeField, Min(0.1f)] private float period = 4f;
    [SerializeField, Range(0f, 1f)] private float phase = 0f;

    [Header("Ping-Pong")]
    [SerializeField] private Vector3 travelOffset = new Vector3(8f, 0f, 0f);
    [Tooltip("On: eases at both ends. Off: constant speed.")]
    [SerializeField] private bool easeEnds = true;

    [Header("Orbit")]
    [SerializeField] private Vector3 orbitCenterOffset = new Vector3(6f, 0f, 0f);
    [SerializeField] private Vector3 orbitAxis = Vector3.up;

    public Vector3 Velocity { get; private set; }

    private Rigidbody body;
    private Vector3 origin;
    private float elapsed;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        origin = transform.position;
        Vector3 start = Evaluate(origin, 0f);
        transform.position = start;
        body.position = start;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        elapsed = Mathf.Repeat(elapsed + dt, period);

        Vector3 next = Evaluate(origin, elapsed);
        Velocity = (next - body.position) / dt;
        body.MovePosition(next);
    }

    private Vector3 Evaluate(Vector3 from, float time)
    {
        float cycle = Mathf.Repeat(time / period + phase, 1f);

        if (path == PathType.Orbit)
        {
            Vector3 center = from + orbitCenterOffset;
            Vector3 axis = orbitAxis.sqrMagnitude > 0f ? orbitAxis.normalized : Vector3.up;
            return center + Quaternion.AngleAxis(cycle * 360f, axis) * (from - center);
        }

        float t = easeEnds
            ? 0.5f - 0.5f * Mathf.Cos(cycle * Mathf.PI * 2f)
            : Mathf.PingPong(cycle * 2f, 1f);
        return from + travelOffset * t;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 from = Application.isPlaying ? origin : transform.position;
        Gizmos.color = Color.magenta;

        Vector3 previous = Evaluate(from, 0f);
        const int segments = 48;
        for (int i = 1; i <= segments; i++)
        {
            // Stop just short of a full period so Repeat does not wrap early.
            float time = period * Mathf.Min(i / (float)segments, 0.9999f);
            Vector3 point = Evaluate(from, time);
            Gizmos.DrawLine(previous, point);
            previous = point;
        }
    }
}
