using UnityEngine;
using CMF;

// Muss NACH dem AdvancedWalkerController laufen, sonst überschreibt der unsere Velocity
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Mover), typeof(AdvancedWalkerController))]
public class WallRun : MonoBehaviour
{
    [Header("Wallrunning")]
    public LayerMask whatIsWall;
    public LayerMask whatIsGround;
    public float wallRunSpeed = 9f;
    public float wallClimbSpeed = 4f;
    public float wallGravity = 1f;          // Absinken in m/s, 0 = gar nicht
    public float stickSpeed = 2f;
    public float maxWallRunTime = 3f;

    [Header("Wall Jump")]
    public float wallJumpUpForce = 9f;
    public float wallJumpSideForce = 9f;

    [Header("Input")]
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode upwardsRunKey = KeyCode.LeftShift;
    public KeyCode downwardsRunKey = KeyCode.LeftControl;

    [Header("Detection")]
    public float checkHeight = 1f;          // Pivot liegt an den Füßen
    public float wallCheckDistance = 0.9f;
    public float minJumpHeight = 0.6f;
    public float exitWallTime = 0.25f;

    [Header("References")]
    public Transform orientation;           // CameraControls
    public Camera playerCamera;
    public Transform tiltTransform;         // Die Camera, NICHT CameraControls

    [Header("Camera Effects")]
    public float wallRunFov = 90f;
    public float cameraTilt = 5f;
    public float transitionSpeed = 8f;

    private Mover mover;
    private AdvancedWalkerController controller;

    private RaycastHit wallHit;
    private bool hasWall, wallIsRight;
    private bool isWallRunning, jumpRequested;
    private float wallRunTimer, exitWallTimer;
    private float normalFov, currentTilt;
    private Quaternion initialTiltRotation;
    private Vector3 wallVelocity;

    private void Start()
    {
        mover = GetComponent<Mover>();
        controller = GetComponent<AdvancedWalkerController>();
        wallRunTimer = maxWallRunTime;

        if (playerCamera != null) normalFov = playerCamera.fieldOfView;
        if (tiltTransform != null) initialTiltRotation = tiltTransform.localRotation;
    }

    private void Update()
    {
        // Tastendruck merken, ausgewertet wird in FixedUpdate
        if (isWallRunning && Input.GetKeyDown(jumpKey)) jumpRequested = true;
        UpdateCameraEffects();
    }

    private void FixedUpdate()
    {
        CheckForWall();

        if (exitWallTimer > 0f) exitWallTimer -= Time.fixedDeltaTime;
        if (controller.IsGrounded()) wallRunTimer = maxWallRunTime;

        bool canWallRun = hasWall
            && Input.GetAxisRaw("Vertical") > 0f
            && !controller.IsGrounded()
            && !Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, minJumpHeight, whatIsGround)
            && exitWallTimer <= 0f
            && wallRunTimer > 0f;

        if (!canWallRun)
        {
            if (isWallRunning) StopWallRun(wallVelocity);
            return;
        }

        isWallRunning = true;
        wallRunTimer -= Time.fixedDeltaTime;

        if (jumpRequested) WallJump();
        else WallRunningMovement();
    }

    private void CheckForWall()
    {
        Vector3 origin = transform.position + Vector3.up * checkHeight;
        Vector3 right = Vector3.ProjectOnPlane(orientation.right, Vector3.up).normalized;

        wallIsRight = Physics.Raycast(origin, right, out wallHit, wallCheckDistance, whatIsWall);
        hasWall = wallIsRight || Physics.Raycast(origin, -right, out wallHit, wallCheckDistance, whatIsWall);
    }

    private void WallRunningMovement()
    {
        Vector3 wallForward = Vector3.Cross(wallHit.normal, Vector3.up).normalized;
        if (Vector3.Dot(wallForward, orientation.forward) < 0f) wallForward = -wallForward;

        float vertical = -wallGravity;
        if (Input.GetKey(upwardsRunKey)) vertical = wallClimbSpeed;
        if (Input.GetKey(downwardsRunKey)) vertical = -wallClimbSpeed;

        wallVelocity = wallForward * wallRunSpeed + Vector3.up * vertical;

        // Gravity, die der Controller angesammelt hat, löschen
        controller.AddMomentum(-controller.GetMomentum());
        mover.SetVelocity(wallVelocity - wallHit.normal * stickSpeed);
    }

    private void WallJump()
    {
        Vector3 jump = Vector3.ProjectOnPlane(wallVelocity, Vector3.up)
            + Vector3.up * wallJumpUpForce
            + wallHit.normal * wallJumpSideForce;

        StopWallRun(jump);
        mover.SetVelocity(jump);
        exitWallTimer = exitWallTime;
        wallRunTimer = maxWallRunTime;
    }

    // Übergibt die Geschwindigkeit an den Controller, damit es flüssig weitergeht
    private void StopWallRun(Vector3 exitVelocity)
    {
        isWallRunning = false;
        jumpRequested = false;
        controller.AddMomentum(exitVelocity - controller.GetMomentum());
    }

    private void UpdateCameraEffects()
    {
        float t = Time.deltaTime * transitionSpeed;

        if (playerCamera != null)
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, isWallRunning ? wallRunFov : normalFov, t);

        if (tiltTransform != null)
        {
            float targetTilt = !isWallRunning ? 0f : (wallIsRight ? cameraTilt : -cameraTilt);
            currentTilt = Mathf.Lerp(currentTilt, targetTilt, t);
            tiltTransform.localRotation = initialTiltRotation * Quaternion.Euler(0f, 0f, currentTilt);
        }
    }

    private void OnDisable()
    {
        isWallRunning = false;
        jumpRequested = false;
    }
}