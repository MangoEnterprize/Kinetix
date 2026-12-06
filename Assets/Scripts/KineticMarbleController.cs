using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Velocity-driven marble. The root never rotates; a child transform fakes the roll.
/// Hierarchy: Marble (this, Rigidbody, SphereCollider) > VisualSquash > VisualSpin (mesh)
/// </summary>
[DefaultExecutionOrder(0)]
[RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
public class KineticMarbleController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform visualSquash;
    [SerializeField] private Transform visualSpin;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private bool steerRelativeToCamera = true;

    [Header("Forward")]
    [SerializeField, Min(1f)] private float maxForwardSpeed = 32f;
    [SerializeField, Min(0f)] private float peakAcceleration = 28f;
    [Tooltip("X = speed / max speed, Y = multiplier on peak acceleration.")]
    [SerializeField] private AnimationCurve accelerationCurve = new AnimationCurve(
        new Keyframe(0f, 0.8f), new Keyframe(0.25f, 1f), new Keyframe(0.7f, 0.6f), new Keyframe(1f, 0.2f));
    [SerializeField] private float brakeDeceleration = 65f;
    [SerializeField] private float coastDeceleration = 32f;
    [SerializeField] private float overspeedDeceleration = 6f;
    [SerializeField] private float maxReverseSpeed = 8f;

    [Header("Lateral Drift")]
    [SerializeField] private float maxLateralSpeed = 14f;
    [SerializeField] private float lateralAcceleration = 55f;
    [Tooltip("Exponential decay (1/s) with no steer input. Lower = more drift.")]
    [SerializeField] private float lateralGrip = 11f;
    [Tooltip("Extra exponential decay (1/s) while steering against current slip.")]
    [SerializeField] private float counterSteerDamping = 18f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.45f;

    [Header("Jump")]
    [SerializeField] private float jumpHeight = 2f;
    [SerializeField] private float gravity = 35f;
    [SerializeField] private float maxFallSpeed = 50f;
    [SerializeField] private float coyoteTime = 0.12f;
    [SerializeField] private float jumpBufferTime = 0.13f;

    [Header("Ground")]
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float groundProbeDistance = 0.18f;
    [SerializeField, Range(0f, 80f)] private float maxSlopeAngle = 50f;
    [SerializeField] private float groundStickSpeed = 1f;

    [Header("Wall Run & Wall Jump")]
    [SerializeField] private LayerMask wallMask = ~0;
    [SerializeField] private float wallProbeDistance = 0.25f;
    [SerializeField, Range(0f, 0.7f)] private float maxWallNormalY = 0.35f;
    [SerializeField, Range(0f, 1f)] private float wallGravityScale = 0.2f;
    [SerializeField] private float wallStickSpeed = 2f;
    [SerializeField] private float wallJumpUpSpeed = 10f;
    [SerializeField] private float wallJumpPushSpeed = 14f;
    [SerializeField] private float wallJumpLockTime = 0.14f;
    [SerializeField] private float wallCoyoteTime = 0.12f;

    [Header("Wall Climb")]
    [SerializeField] private float wallClimbSpeed = 9f;
    [SerializeField] private float wallClimbTime = 0.9f;

    [Header("Slide / Compress")]
    [SerializeField] private float compressedRadius = 0.25f;
    [SerializeField] private Vector3 compressedVisualScale = new Vector3(0.55f, 0.5f, 0.55f);
    [SerializeField, Range(0f, 1f)] private float compressedSteering = 0.6f;
    [SerializeField] private float slideDeceleration = 0f;
    [Tooltip("Below this speed, throttle still works while compressed.")]
    [SerializeField] private float compressedCrawlSpeed = 8f;
    [SerializeField] private float visualSquashSharpness = 25f;

    [Header("Platforms")]
    [Tooltip("When landing on a new surface: 1 = match its velocity instantly, 0 = keep world momentum and slip.")]
    [SerializeField, Range(0f, 1f)] private float landingGrip = 1f;

    [Header("Respawn")]
    [SerializeField] private float killHeight = -15f;

    public event Action Respawned;

    public bool IsGrounded { get; private set; }
    public bool IsWallRunning { get; private set; }
    public bool IsCompressed { get; private set; }
    public Vector3 Heading { get; private set; } = Vector3.forward;
    /// <summary>Velocity relative to whatever surface is carrying the marble.</summary>
    public Vector3 RelativeVelocity => body.linearVelocity - carrierVelocity;
    public float PlanarSpeed => Vector3.ProjectOnPlane(RelativeVelocity, Vector3.up).magnitude;
    public float MaxForwardSpeed => maxForwardSpeed;
    public float CurrentRadius => sphere.radius;
    public Vector3 ColliderCenterWorld => body.position + sphere.center;

    private Rigidbody body;
    private SphereCollider sphere;
    private PhysicsMaterial frictionless;

    private float standingRadius;
    private Vector3 standingVisualScale;
    private Vector3 standingVisualPosition;

    private Vector2 moveInput;
    private bool compressHeld;
    private float coyoteTimer;
    private float wallCoyoteTimer;
    private float jumpBufferTimer;
    private float jumpLockTimer;
    private float wallJumpLockTimer;
    private float wallClimbTimer;

    private Vector3 carrierVelocity;
    private MovingPlatform surface;
    private Vector3 groundNormal = Vector3.up;
    private Vector3 wallNormal = Vector3.up;
    private Vector3 lastWallNormal = Vector3.up;

    private Vector3 checkpointPosition;
    private Vector3 checkpointHeading;

    private readonly RaycastHit[] groundHits = new RaycastHit[8];
    private readonly Collider[] overlapHits = new Collider[16];

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        sphere = GetComponent<SphereCollider>();

        body.useGravity = false;
        body.linearDamping = 0f;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        frictionless = new PhysicsMaterial("MarbleFrictionless")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        sphere.sharedMaterial = frictionless;
        sphere.center = Vector3.zero;
        standingRadius = sphere.radius;

        if (visualSquash != null)
        {
            standingVisualScale = visualSquash.localScale;
            standingVisualPosition = visualSquash.localPosition;
        }

        Vector3 flatForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Heading = flatForward.sqrMagnitude > 0f ? flatForward : Vector3.forward;
        transform.rotation = Quaternion.identity;
        body.rotation = Quaternion.identity;

        checkpointPosition = transform.position;
        checkpointHeading = Heading;
    }

    private void OnDestroy()
    {
        if (frictionless != null) Destroy(frictionless);
    }

    private void Update()
    {
        ReadInput();
        UpdateVisuals(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        if (body.position.y < killHeight)
        {
            Respawn();
            return;
        }

        UpdateStance();

        // Strip last step's surface velocity so all control math is surface-relative.
        Vector3 relative = body.linearVelocity - carrierVelocity;

        jumpLockTimer -= dt;
        wallJumpLockTimer -= dt;

        MovingPlatform platform = null;
        IsGrounded = jumpLockTimer <= 0f && ProbeGround(out platform);

        if (IsGrounded)
        {
            coyoteTimer = coyoteTime;
            wallClimbTimer = wallClimbTime;
            Vector3 surfaceVelocity = platform != null ? platform.Velocity : Vector3.zero;
            if (platform != surface)
                relative += (carrierVelocity - surfaceVelocity) * (1f - landingGrip);
            surface = platform;
            carrierVelocity = surfaceVelocity;
        }
        else
        {
            coyoteTimer -= dt;
            relative.y += carrierVelocity.y;
            carrierVelocity.y = 0f;
            groundNormal = Vector3.up;
        }

        Vector3 probedNormal = Vector3.up;
        bool foundWall = !IsGrounded && wallJumpLockTimer <= 0f && ProbeWall(out probedNormal);
        if (foundWall)
        {
            if (wallJumpLockTimer <= -0.04f || Vector3.Dot(probedNormal, lastWallNormal) < 0.85f)
            {
                if (Vector3.Dot(probedNormal, lastWallNormal) < 0.85f) wallClimbTimer = wallClimbTime;
                IsWallRunning = true;
                wallNormal = probedNormal;
                lastWallNormal = probedNormal;
                wallCoyoteTimer = wallCoyoteTime;
            }
            else
            {
                IsWallRunning = false;
                wallCoyoteTimer -= dt;
            }
        }
        else
        {
            IsWallRunning = false;
            wallCoyoteTimer -= dt;
        }

        Vector3 moveBasis = GetMoveReferenceForward();
        Vector3 forwardAxis;
        Vector3 rightAxis;

        if (IsWallRunning)
        {
            Vector3 wallTangent = Vector3.Cross(wallNormal, Vector3.up);
            if (wallTangent.sqrMagnitude < 0.0001f) wallTangent = Vector3.right;
            wallTangent.Normalize();

            if (Vector3.Dot(wallTangent, moveBasis) < 0f)
                wallTangent = -wallTangent;

            forwardAxis = Vector3.ProjectOnPlane(wallTangent, wallNormal).normalized;
            rightAxis = wallNormal;
        }
        else
        {
            Vector3 activeNormal = IsGrounded ? groundNormal : Vector3.up;
            Vector3 right = Vector3.Cross(Vector3.up, moveBasis).normalized;
            forwardAxis = Vector3.ProjectOnPlane(moveBasis, activeNormal).normalized;
            rightAxis = Vector3.ProjectOnPlane(right, activeNormal).normalized;
        }

        float forwardSpeed = Vector3.Dot(relative, forwardAxis);
        float lateralSpeed = Vector3.Dot(relative, rightAxis);

        forwardSpeed = SimulateForward(forwardSpeed, dt);
        lateralSpeed = IsWallRunning ? 0f : SimulateLateral(lateralSpeed, dt);

        Vector3 next = forwardAxis * forwardSpeed + rightAxis * lateralSpeed;

        if (IsGrounded)
        {
            next -= groundNormal * groundStickSpeed;
        }
        else if (IsWallRunning)
        {
            next = Vector3.ProjectOnPlane(next, Vector3.up);
            next -= wallNormal * wallStickSpeed;
            next.y = Mathf.Max(relative.y - gravity * wallGravityScale * dt, -maxFallSpeed * 0.4f);
            if (moveInput.y > 0.1f && wallClimbTimer > 0f)
            {
                wallClimbTimer -= dt;
                next.y = Mathf.Max(next.y, wallClimbSpeed * (wallClimbTimer / wallClimbTime));
            }
        }
        else
        {
            next.y = Mathf.Max(relative.y - gravity * dt, -maxFallSpeed);
        }

        jumpBufferTimer -= dt;
        if (jumpBufferTimer > 0f)
        {
            if (coyoteTimer > 0f)
            {
                next.y = Mathf.Sqrt(2f * gravity * jumpHeight) + Mathf.Max(0f, carrierVelocity.y);
                carrierVelocity.y = 0f;
                jumpBufferTimer = 0f;
                coyoteTimer = 0f;
                jumpLockTimer = 0.12f;
                IsGrounded = false;
            }
            else if (IsWallRunning || wallCoyoteTimer > 0f)
            {
                Vector3 kickNormal = IsWallRunning ? wallNormal : lastWallNormal;
                Vector3 flatVel = Vector3.ProjectOnPlane(relative, Vector3.up);

                float intoWall = Vector3.Dot(flatVel, -kickNormal);
                if (intoWall > 0f)
                    flatVel += kickNormal * intoWall;

                Vector3 outwardPush = kickNormal * wallJumpPushSpeed;
                Vector3 combinedFlat = flatVel + outwardPush;
                float maxKickSpeed = Mathf.Max(maxForwardSpeed, wallJumpPushSpeed * 1.25f);
                if (combinedFlat.magnitude > maxKickSpeed)
                    combinedFlat = combinedFlat.normalized * maxKickSpeed;

                next = combinedFlat;
                next.y = Mathf.Max(relative.y * 0.35f, wallJumpUpSpeed);

                jumpBufferTimer = 0f;
                wallCoyoteTimer = 0f;
                wallJumpLockTimer = wallJumpLockTime;
                IsWallRunning = false;
            }
        }

        body.linearVelocity = next + carrierVelocity;
    }

    private Vector3 GetMoveReferenceForward()
    {
        if (steerRelativeToCamera)
        {
            Transform camRef = cameraTransform != null
                ? cameraTransform
                : (Camera.main != null ? Camera.main.transform : null);

            if (camRef != null)
            {
                Vector3 flatCamForward = Vector3.ProjectOnPlane(camRef.forward, Vector3.up);
                if (flatCamForward.sqrMagnitude > 0.0001f)
                    return flatCamForward.normalized;
            }
        }

        return Heading;
    }

    private float SimulateForward(float speed, float dt)
    {
        float throttle = moveInput.y;

        if (throttle < -0.1f)
        {
            float rate = speed > 0f ? brakeDeceleration : peakAcceleration * 0.5f;
            float nextSpeed = Mathf.MoveTowards(speed, -maxReverseSpeed, rate * -throttle * dt);
            return Mathf.Abs(nextSpeed) < 0.1f && Mathf.Abs(throttle) < 0.15f ? 0f : nextSpeed;
        }

        if (IsCompressed && speed >= compressedCrawlSpeed)
            return Mathf.MoveTowards(speed, 0f, slideDeceleration * dt);

        if (speed > maxForwardSpeed)
            return Mathf.MoveTowards(speed, maxForwardSpeed, overspeedDeceleration * dt);

        if (throttle > 0.1f)
        {
            float normalized = Mathf.Clamp01(speed / maxForwardSpeed);
            float accel = peakAcceleration * Mathf.Max(0f, accelerationCurve.Evaluate(normalized));
            float control = (IsGrounded || IsWallRunning) ? 1f : airControl;
            return Mathf.Min(speed + accel * throttle * control * dt, maxForwardSpeed);
        }

        if (IsGrounded || IsWallRunning)
        {
            float nextSpeed = Mathf.MoveTowards(speed, 0f, coastDeceleration * dt);
            return Mathf.Abs(nextSpeed) < 0.15f ? 0f : nextSpeed;
        }

        return speed;
    }

    private float SimulateLateral(float speed, float dt)
    {
        float steer = moveInput.x;
        float control = (IsGrounded || IsWallRunning) ? 1f : airControl;
        if (IsCompressed) control *= compressedSteering;

        if (Mathf.Abs(steer) < 0.1f)
        {
            float damped = speed * Mathf.Exp(-lateralGrip * control * dt);
            return Mathf.Abs(damped) < 0.05f ? 0f : damped;
        }

        bool counterSteering = Mathf.Abs(speed) > 0.1f && Mathf.Sign(steer) != Mathf.Sign(speed);
        if (counterSteering)
            speed *= Mathf.Exp(-counterSteerDamping * control * dt);

        return Mathf.MoveTowards(speed, steer * maxLateralSpeed, lateralAcceleration * control * dt);
    }

    private bool ProbeGround(out MovingPlatform platform)
    {
        platform = null;
        float radius = sphere.radius;
        float castRadius = radius * 0.9f;
        float distance = radius - castRadius + groundProbeDistance;

        int count = Physics.SphereCastNonAlloc(ColliderCenterWorld, castRadius, Vector3.down,
            groundHits, distance, groundMask, QueryTriggerInteraction.Ignore);

        float minNormalY = Mathf.Cos(maxSlopeAngle * Mathf.Deg2Rad);
        float closest = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.collider == sphere || hit.distance <= 0f) continue;
            if (hit.normal.y < minNormalY || hit.distance >= closest) continue;

            closest = hit.distance;
            groundNormal = hit.normal;
            platform = hit.collider.GetComponentInParent<MovingPlatform>();
            found = true;
        }

        return found;
    }

    private bool ProbeWall(out Vector3 normal)
    {
        normal = Vector3.up;
        float radius = sphere.radius;
        float castRadius = radius * 0.85f;
        float distance = radius - castRadius + wallProbeDistance;

        Vector3 fwd = GetMoveReferenceForward();
        Vector3 rgt = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3[] dirs = { rgt, -rgt };

        float closest = float.MaxValue;
        bool found = false;

        for (int d = 0; d < dirs.Length; d++)
        {
            int count = Physics.SphereCastNonAlloc(ColliderCenterWorld, castRadius, dirs[d],
                groundHits, distance, wallMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.collider == sphere) continue;
                if (Mathf.Abs(hit.normal.y) > maxWallNormalY || hit.distance >= closest) continue;

                closest = Mathf.Max(0f, hit.distance);
                normal = hit.normal.normalized;
                found = true;
            }
        }

        return found;
    }

    private void UpdateStance()
    {
        if (compressHeld && !IsCompressed) SetCompressed(true);
        else if (!compressHeld && IsCompressed && CanStandUp()) SetCompressed(false);
    }

    private void SetCompressed(bool compressed)
    {
        IsCompressed = compressed;
        float radius = compressed ? compressedRadius : standingRadius;
        sphere.radius = radius;
        sphere.center = Vector3.down * (standingRadius - radius);
    }

    private bool CanStandUp()
    {
        int count = Physics.OverlapSphereNonAlloc(body.position, standingRadius - 0.03f,
            overlapHits, groundMask, QueryTriggerInteraction.Ignore);

        if (count == overlapHits.Length) return false;
        for (int i = 0; i < count; i++)
            if (overlapHits[i] != sphere) return false;
        return true;
    }

    private void ReadInput()
    {
        Vector2 move = Vector2.zero;
        bool compress = false;
        bool jump = false;
        bool reset = false;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
            compress = kb.leftShiftKey.isPressed || kb.leftCtrlKey.isPressed;
            jump = kb.spaceKey.wasPressedThisFrame;
            reset = kb.rKey.wasPressedThisFrame;
        }

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.sqrMagnitude > move.sqrMagnitude) move = stick;
            compress |= pad.buttonEast.isPressed;
            jump |= pad.buttonSouth.wasPressedThisFrame;
            reset |= pad.selectButton.wasPressedThisFrame;
        }

        moveInput = Vector2.ClampMagnitude(move, 1.414f);
        compressHeld = compress;
        if (jump) jumpBufferTimer = jumpBufferTime;
        if (reset) Respawn();
    }

    private void UpdateVisuals(float dt)
    {
        if (visualSquash != null)
        {
            float blend = 1f - Mathf.Exp(-visualSquashSharpness * dt);
            Vector3 scale = IsCompressed
                ? Vector3.Scale(standingVisualScale, compressedVisualScale)
                : standingVisualScale;
            Vector3 position = standingVisualPosition + sphere.center;

            visualSquash.localScale = Vector3.Lerp(visualSquash.localScale, scale, blend);
            visualSquash.localPosition = Vector3.Lerp(visualSquash.localPosition, position, blend);
        }

        if (visualSpin != null)
        {
            Vector3 planar = Vector3.ProjectOnPlane(RelativeVelocity, Vector3.up);
            float speed = planar.magnitude;
            if (speed > 0.05f)
            {
                Vector3 axis = Vector3.Cross(Vector3.up, planar / speed);
                float degrees = speed / sphere.radius * Mathf.Rad2Deg * dt;
                visualSpin.Rotate(axis, Mathf.Min(degrees, 40f), Space.World);
            }
        }
    }

    public void SetCheckpoint(Vector3 position, Vector3 heading)
    {
        checkpointPosition = position;
        Vector3 flat = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
        if (flat.sqrMagnitude > 0f)
        {
            checkpointHeading = flat;
            Quaternion turn = Quaternion.FromToRotation(Heading, flat);
            if (Vector3.Dot(Heading, flat) > -0.99f)
            {
                body.linearVelocity = turn * (body.linearVelocity - carrierVelocity) + carrierVelocity;
            }
            Heading = flat;
        }
    }

    public void Respawn()
    {
        SetCompressed(false);
        carrierVelocity = Vector3.zero;
        surface = null;
        groundNormal = Vector3.up;
        wallNormal = Vector3.up;
        lastWallNormal = Vector3.up;
        IsWallRunning = false;
        body.linearVelocity = Vector3.zero;
        body.position = checkpointPosition;
        transform.position = checkpointPosition;
        Heading = checkpointHeading;
        coyoteTimer = wallCoyoteTimer = jumpBufferTimer = jumpLockTimer = wallJumpLockTimer = 0f;
        IsGrounded = false;

        if (visualSquash != null)
        {
            visualSquash.localScale = standingVisualScale;
            visualSquash.localPosition = standingVisualPosition;
        }

        Respawned?.Invoke();
    }

    private void OnValidate()
    {
        compressedRadius = Mathf.Max(0.05f, compressedRadius);
        gravity = Mathf.Max(0.1f, gravity);
        jumpHeight = Mathf.Max(0f, jumpHeight);
    }
}