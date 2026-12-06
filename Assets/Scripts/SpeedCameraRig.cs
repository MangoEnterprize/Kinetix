using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Chase camera with right-click drag orbit, FOV kick, and speed lines.
/// Put this directly on the Camera; do not parent it to the marble.
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Camera))]
public class SpeedCameraRig : MonoBehaviour
{
    [SerializeField] private KineticMarbleController target;
    [SerializeField] private CanvasGroup speedLines;

    [Header("Framing")]
    [SerializeField] private float distance = 6.5f;
    [SerializeField] private float height = 2.6f;
    [SerializeField] private float lookAhead = 5f;
    [SerializeField] private float lookHeight = 0.5f;

    [Header("Right-Click Orbit")]
    [SerializeField] private float dragSensitivityX = 0.18f;
    [SerializeField] private float dragSensitivityY = 0.14f;
    [SerializeField] private float minPitch = -15f;
    [SerializeField] private float maxPitch = 55f;

    [Header("Smoothing (higher = tighter)")]
    [SerializeField] private float lateralSharpness = 9f;
    [SerializeField] private float verticalSharpness = 7f;
    [SerializeField] private float orbitSharpness = 16f;

    [Header("Speed Feedback")]
    [SerializeField] private float effectStartSpeed = 12f;
    [SerializeField] private float effectFullSpeed = 32f;
    [SerializeField] private float baseFov = 65f;
    [SerializeField] private float maxFov = 92f;
    [SerializeField] private float fovSharpness = 5f;
    [SerializeField] private AnimationCurve speedLineAlpha = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.4f, 0.1f), new Keyframe(1f, 0.85f));

    [Header("Obstruction (leave Nothing to disable)")]
    [SerializeField] private LayerMask obstructionMask = 0;
    [SerializeField] private float obstructionRadius = 0.25f;

    private Camera cam;
    private Vector3 pivot;
    private float targetYaw;
    private float targetPitch;
    private float currentYaw;
    private float currentPitch;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (speedLines != null)
        {
            speedLines.alpha = 0f;
            speedLines.interactable = false;
            speedLines.blocksRaycasts = false;
        }
    }

    private void OnEnable()
    {
        if (target != null) target.Respawned += Snap;
        else Debug.LogError($"{name}: assign the Target field.", this);
    }

    private void OnDisable()
    {
        if (target != null) target.Respawned -= Snap;
    }

    private void Start() => Snap();

    private void LateUpdate()
    {
        if (target == null) return;
        float dt = Time.deltaTime;

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue();
            targetYaw += delta.x * dragSensitivityX;
            targetPitch = Mathf.Clamp(targetPitch - delta.y * dragSensitivityY, minPitch, maxPitch);
        }

        currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, Blend(orbitSharpness, dt));
        currentPitch = Mathf.Lerp(currentPitch, targetPitch, Blend(orbitSharpness, dt));

        Quaternion orbitRot = Quaternion.Euler(currentPitch, currentYaw, 0f);
        Vector3 flatForward = orbitRot * Vector3.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = target.Heading;
        flatForward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, flatForward);

        Vector3 error = target.transform.position - pivot;
        pivot += flatForward * Vector3.Dot(error, flatForward);
        pivot += right * (Vector3.Dot(error, right) * Blend(lateralSharpness, dt));
        pivot += Vector3.up * (error.y * Blend(verticalSharpness, dt));

        Place(orbitRot);

        float t = Mathf.InverseLerp(effectStartSpeed, effectFullSpeed, target.PlanarSpeed);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Lerp(baseFov, maxFov, t), Blend(fovSharpness, dt));

        if (speedLines != null)
            speedLines.alpha = Mathf.Lerp(speedLines.alpha,
                Mathf.Clamp01(speedLineAlpha.Evaluate(t)), Blend(8f, dt));
    }

    private void Place(Quaternion orbitRot)
    {
        Vector3 focus = pivot + Vector3.up * lookHeight;
        Vector3 backDir = orbitRot * -Vector3.forward;
        Vector3 desired = focus + backDir * distance + Vector3.up * (height - lookHeight);

        Vector3 toCamera = desired - focus;
        float length = toCamera.magnitude;

        if (obstructionMask.value != 0 && length > 0.01f &&
            Physics.SphereCast(focus, obstructionRadius, toCamera / length, out RaycastHit hit,
                length, obstructionMask, QueryTriggerInteraction.Ignore))
        {
            desired = focus + toCamera / length * hit.distance;
        }

        Vector3 lookPoint = focus + (orbitRot * Vector3.forward) * lookAhead;
        transform.SetPositionAndRotation(desired, Quaternion.LookRotation(lookPoint - desired, Vector3.up));
    }

    private void Snap()
    {
        if (target == null) return;
        pivot = target.transform.position;

        Vector3 flat = Vector3.ProjectOnPlane(target.Heading, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;
        targetYaw = currentYaw = Quaternion.LookRotation(flat.normalized, Vector3.up).eulerAngles.y;
        targetPitch = currentPitch = 12f;

        cam.fieldOfView = baseFov;
        if (speedLines != null) speedLines.alpha = 0f;
        Place(Quaternion.Euler(currentPitch, currentYaw, 0f));
    }

    private static float Blend(float sharpness, float dt) => 1f - Mathf.Exp(-sharpness * dt);
}