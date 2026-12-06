using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class VerticalLiftPlatform : MonoBehaviour
{
    private enum Phase
    {
        MovingUp,
        PausedAtTop,
        MovingDown,
        PausedAtBottom
    }

    [Header("Vertical Travel")]
    [SerializeField] private float liftHeight = 6f;
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float topPauseDuration = 1.5f;
    [SerializeField] private float bottomPauseDuration = 1.5f;
    [SerializeField] private bool startPausedAtBottom = false;

    [Header("Smoothing")]
    [SerializeField] private bool smoothEase = true;

    public Vector3 Velocity { get; private set; }

    private Rigidbody rb;
    private Vector3 bottomPos;
    private Vector3 topPos;
    private Phase phase;
    private float phaseTimer;
    private float travelProgress; // 0 = bottom, 1 = top

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        bottomPos = rb.position;
        topPos = bottomPos + Vector3.up * liftHeight;

        if (startPausedAtBottom)
        {
            phase = Phase.PausedAtBottom;
            phaseTimer = bottomPauseDuration;
            travelProgress = 0f;
        }
        else
        {
            phase = Phase.MovingUp;
            phaseTimer = 0f;
            travelProgress = 0f;
        }
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        Vector3 previousPos = rb.position;
        float distance = Mathf.Abs(liftHeight);
        float step = distance > 0.0001f ? (moveSpeed * dt) / distance : 1f;

        switch (phase)
        {
            case Phase.MovingUp:
                travelProgress = Mathf.MoveTowards(travelProgress, 1f, step);
                if (travelProgress >= 1f)
                {
                    travelProgress = 1f;
                    phase = Phase.PausedAtTop;
                    phaseTimer = topPauseDuration;
                }
                break;

            case Phase.PausedAtTop:
                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    phase = Phase.MovingDown;
                }
                break;

            case Phase.MovingDown:
                travelProgress = Mathf.MoveTowards(travelProgress, 0f, step);
                if (travelProgress <= 0f)
                {
                    travelProgress = 0f;
                    phase = Phase.PausedAtBottom;
                    phaseTimer = bottomPauseDuration;
                }
                break;

            case Phase.PausedAtBottom:
                phaseTimer -= dt;
                if (phaseTimer <= 0f)
                {
                    phase = Phase.MovingUp;
                }
                break;
        }

        float t = smoothEase ? Mathf.SmoothStep(0f, 1f, travelProgress) : travelProgress;
        Vector3 targetPos = Vector3.Lerp(bottomPos, topPos, t);

        rb.MovePosition(targetPos);
        Velocity = (targetPos - previousPos) / dt;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 start = Application.isPlaying ? bottomPos : transform.position;
        Vector3 end = start + Vector3.up * liftHeight;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(start, end);
        Gizmos.DrawWireCube(end, transform.lossyScale);
    }
}