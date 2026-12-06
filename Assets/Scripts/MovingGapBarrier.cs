using UnityEngine;

/// <summary>
/// Lethal barrier with a side gap or a low slot. Root sits at floor level, lane center,
/// blue axis pointing the same way the player runs. Root scale must be (1,1,1).
/// Hits are detected with a swept test in barrier space, so nothing tunnels
/// even when marble and barrier close at very high speed.
/// </summary>
[DefaultExecutionOrder(-40)]
[RequireComponent(typeof(Rigidbody))]
public class MovingGapBarrier : MonoBehaviour
{
    public enum GapType { SideGap, LowSlot }

    [Header("References")]
    [SerializeField] private KineticMarbleController marble;
    [SerializeField] private Transform leftBlock;   // Also the beam in LowSlot mode.
    [SerializeField] private Transform rightBlock;
    [SerializeField] private Material alignedMaterial;
    [SerializeField] private Material closingMaterial;

    [Header("Geometry (metres)")]
    [SerializeField] private GapType gapType = GapType.SideGap;
    [SerializeField, Min(0.1f)] private float gapWidth = 1.8f;
    [SerializeField, Min(0.1f)] private float slotHeight = 0.7f;
    [SerializeField, Min(0.1f)] private float blockWidth = 7f;
    [SerializeField, Min(0.1f)] private float blockHeight = 3f;
    [SerializeField, Min(0.05f)] private float thickness = 0.6f;

    [Header("Approach")]
    [SerializeField] private bool approachPlayer = false;
    [SerializeField] private float approachSpeed = 8f;
    [SerializeField] private float activationDistance = 40f;
    [SerializeField] private float maxTravel = 30f;

    [Header("Lateral Oscillation")]
    [SerializeField] private bool oscillate = true;
    [SerializeField] private float amplitude = 2.5f;
    [SerializeField, Min(0.1f)] private float period = 3f;
    [SerializeField, Range(0f, 1f)] private float phase = 0f;

    [Header("Fairness")]
    [Tooltip("Shrinks the marble's hit radius so near misses feel good.")]
    [SerializeField] private float hitForgiveness = 0.05f;
    [Tooltip("Cyan only if the marble fits now AND this many seconds ahead.")]
    [SerializeField] private float warningLookAhead = 0.25f;

    private Rigidbody body;
    private Renderer leftRenderer;
    private Renderer rightRenderer;
    private Vector3 origin;
    private float elapsed;
    private float travelled;
    private bool activated;
    private Vector3 previousLocal;
    private bool hasPrevious;
    private bool? showingAligned;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        origin = transform.position;

        BuildGeometry();
        DisableColliders(leftBlock);
        DisableColliders(rightBlock);
        if (leftBlock != null) leftRenderer = leftBlock.GetComponent<Renderer>();
        if (rightBlock != null) rightRenderer = rightBlock.GetComponent<Renderer>();

        ResetBarrier();
    }

    private void OnEnable()
    {
        if (marble != null) marble.Respawned += ResetBarrier;
        else Debug.LogError($"{name}: assign the Marble field.", this);
    }

    private void OnDisable()
    {
        if (marble != null) marble.Respawned -= ResetBarrier;
    }

    private void FixedUpdate()
    {
        if (marble == null) return;

        // 1. Hit test on the positions produced by the last physics step.
        Vector3 local = Quaternion.Inverse(body.rotation) * (marble.ColliderCenterWorld - body.position);
        Vector3 from = hasPrevious ? previousLocal : local;
        float radius = Mathf.Max(0.01f, marble.CurrentRadius - hitForgiveness);

        if (HitsBlock(leftBlock, from, local, radius) || HitsBlock(rightBlock, from, local, radius))
        {
            marble.Respawn(); // Raises Respawned, which resets this barrier.
            return;
        }

        previousLocal = local;
        hasPrevious = true;
        UpdateMaterial(local);

        // 2. Advance the barrier.
        float dt = Time.fixedDeltaTime;
        elapsed = Mathf.Repeat(elapsed + dt, period);

        if (approachPlayer)
        {
            // local.z < 0 means the marble has not reached the barrier yet.
            if (!activated && local.z < 0f && -local.z <= activationDistance) activated = true;
            if (activated) travelled = Mathf.Min(travelled + approachSpeed * dt, maxTravel);
        }

        body.MovePosition(PositionAt(elapsed));
    }

    private Vector3 PositionAt(float time)
    {
        return origin
               - transform.forward * travelled
               + transform.right * LateralOffset(time);
    }

    private float LateralOffset(float time)
    {
        return oscillate ? amplitude * Mathf.Sin((time / period + phase) * Mathf.PI * 2f) : 0f;
    }

    private void ResetBarrier()
    {
        elapsed = 0f;
        travelled = 0f;
        activated = false;
        hasPrevious = false;

        Vector3 start = PositionAt(0f);
        body.position = start;
        transform.position = start;
    }

    private void UpdateMaterial(Vector3 local)
    {
        float radius = marble.CurrentRadius;
        bool aligned;

        if (gapType == GapType.LowSlot)
        {
            aligned = local.y + radius <= slotHeight;
        }
        else
        {
            float clearance = gapWidth * 0.5f - radius;
            float lateralVelocity = Vector3.Dot(marble.RelativeVelocity, transform.right);
            float offsetChange = LateralOffset(elapsed + warningLookAhead) - LateralOffset(elapsed);
            float predictedX = local.x + lateralVelocity * warningLookAhead - offsetChange;
            aligned = Mathf.Abs(local.x) <= clearance && Mathf.Abs(predictedX) <= clearance;
        }

        if (showingAligned == aligned) return;
        showingAligned = aligned;

        Material material = aligned ? alignedMaterial : closingMaterial;
        if (material == null) return;
        if (leftRenderer != null) leftRenderer.sharedMaterial = material;
        if (rightRenderer != null) rightRenderer.sharedMaterial = material;
    }

    private static bool HitsBlock(Transform block, Vector3 from, Vector3 to, float radius)
    {
        if (block == null || !block.gameObject.activeSelf) return false;

        Vector3 half = block.localScale * 0.5f + Vector3.one * radius;
        Vector3 start = from - block.localPosition;
        Vector3 delta = to - from;
        float enter = 0f;
        float exit = 1f;

        // Segment vs. expanded box (slab method).
        for (int axis = 0; axis < 3; axis++)
        {
            if (Mathf.Abs(delta[axis]) < 1e-6f)
            {
                if (Mathf.Abs(start[axis]) > half[axis]) return false;
                continue;
            }

            float a = (-half[axis] - start[axis]) / delta[axis];
            float b = (half[axis] - start[axis]) / delta[axis];
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            if (enter > exit) return false;
        }

        return true;
    }

    private void BuildGeometry()
    {
        if (leftBlock == null) return;

        if (gapType == GapType.LowSlot)
        {
            leftBlock.localPosition = new Vector3(0f, slotHeight + blockHeight * 0.5f, 0f);
            leftBlock.localScale = new Vector3(blockWidth * 2f + gapWidth, blockHeight, thickness);
            if (rightBlock != null) rightBlock.gameObject.SetActive(false);
            return;
        }

        float x = (gapWidth + blockWidth) * 0.5f;
        leftBlock.localPosition = new Vector3(-x, blockHeight * 0.5f, 0f);
        leftBlock.localScale = new Vector3(blockWidth, blockHeight, thickness);

        if (rightBlock == null) return;
        rightBlock.gameObject.SetActive(true);
        rightBlock.localPosition = new Vector3(x, blockHeight * 0.5f, 0f);
        rightBlock.localScale = new Vector3(blockWidth, blockHeight, thickness);
    }

    private static void DisableColliders(Transform block)
    {
        if (block == null) return;
        foreach (Collider c in block.GetComponents<Collider>()) c.enabled = false;
    }

    [ContextMenu("Rebuild Geometry")]
    private void RebuildGeometry() => BuildGeometry();
}
