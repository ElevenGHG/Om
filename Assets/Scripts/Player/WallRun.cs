
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class WallRun : MonoBehaviour
{
    [Header("Wallrunning")]
    public LayerMask whatIsWall;
    public LayerMask whatIsGround;

    public float wallRunForce = 20f;
    public float wallJumpUpForce = 7f;
    public float wallJumpSideForce = 7f;
    public float wallClimbSpeed = 5f;
    public float maxWallRunTime = 3f;

    private float wallRunTimer;

    [Header("Input")]
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode upwardsRunKey = KeyCode.LeftShift;
    public KeyCode downwardsRunKey = KeyCode.LeftControl;

    private bool upwardsRunning;
    private bool downwardsRunning;

    private float horizontalInput;
    private float verticalInput;

    [Header("Detection")]
    public float wallCheckDistance = 0.8f;
    public float minJumpHeight = 1.5f;

    private RaycastHit leftWallhit;
    private RaycastHit rightWallhit;

    private bool wallLeft;
    private bool wallRight;

    [Header("Exiting")]
    public float exitWallTime = 0.2f;

    private bool exitingWall;
    private float exitWallTimer;

    [Header("Gravity")]
    public bool useGravity = true;
    public float gravityCounterForce = 10f;

    [Header("References")]
    public Transform orientation;
    public Camera playerCamera;
    public Transform cameraHolder;

    [Header("Camera Effects")]
    public float normalFov = 80f;
    public float wallRunFov = 90f;
    public float fovTransitionSpeed = 8f;
    public float cameraTilt = 5f;
    public float tiltTransitionSpeed = 8f;

    private Rigidbody rb;

    private bool isWallRunning;

    private float currentTilt;
    private float targetTilt;
    private Quaternion initialCameraRotation;

    private bool originalGravity;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();

        originalGravity = rb.useGravity;

        if (playerCamera != null)
            playerCamera.fieldOfView = normalFov;

        if (cameraHolder != null)
            initialCameraRotation = cameraHolder.localRotation;
    }

    private void Update()
    {
        CheckForWall();
        StateMachine();
        UpdateCameraEffects();
    }

    private void FixedUpdate()
    {
        if (isWallRunning)
            WallRunningMovement();
    }

    private void CheckForWall()
    {
        wallRight = Physics.Raycast(
            transform.position,
            orientation.right,
            out rightWallhit,
            wallCheckDistance,
            whatIsWall
        );

        wallLeft = Physics.Raycast(
            transform.position,
            -orientation.right,
            out leftWallhit,
            wallCheckDistance,
            whatIsWall
        );
    }

    private bool AboveGround()
    {
        return !Physics.Raycast(
            transform.position,
            Vector3.down,
            minJumpHeight,
            whatIsGround
        );
    }

    private void StateMachine()
    {
        horizontalInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");

        upwardsRunning = Input.GetKey(upwardsRunKey);
        downwardsRunning = Input.GetKey(downwardsRunKey);

        if ((wallLeft || wallRight) &&
            verticalInput > 0 &&
            AboveGround() &&
            !exitingWall)
        {
            if (!isWallRunning)
                StartWallRun();

            if (wallRunTimer > 0)
                wallRunTimer -= Time.deltaTime;

            if (wallRunTimer <= 0)
            {
                exitingWall = true;
                exitWallTimer = exitWallTime;
            }

            if (Input.GetKeyDown(jumpKey))
                WallJump();
        }
        else if (exitingWall)
        {
            if (isWallRunning)
                StopWallRun();

            if (exitWallTimer > 0)
                exitWallTimer -= Time.deltaTime;

            if (exitWallTimer <= 0)
                exitingWall = false;
        }
        else
        {
            if (isWallRunning)
                StopWallRun();
        }
    }

    private void StartWallRun()
    {
        isWallRunning = true;

        wallRunTimer = maxWallRunTime;

        rb.linearVelocity = new Vector3(
            rb.linearVelocity.x,
            0f,
            rb.linearVelocity.z
        );

        rb.useGravity = useGravity;

        targetTilt = wallLeft ? -cameraTilt : cameraTilt;
    }

    private void WallRunningMovement()
    {
        rb.useGravity = useGravity;

        Vector3 wallNormal = wallRight
            ? rightWallhit.normal
            : leftWallhit.normal;

        Vector3 wallForward = Vector3.Cross(
            wallNormal,
            transform.up
        );

        if ((orientation.forward - wallForward).magnitude >
            (orientation.forward + wallForward).magnitude)
        {
            wallForward = -wallForward;
        }

        // Forward movement
        rb.AddForce(
            wallForward * wallRunForce,
            ForceMode.Force
        );

        // Climbing
        if (upwardsRunning)
        {
            rb.linearVelocity = new Vector3(
                rb.linearVelocity.x,
                wallClimbSpeed,
                rb.linearVelocity.z
            );
        }

        // Descending
        if (downwardsRunning)
        {
            rb.linearVelocity = new Vector3(
                rb.linearVelocity.x,
                -wallClimbSpeed,
                rb.linearVelocity.z
            );
        }

        // Push towards wall
        if (!(wallLeft && horizontalInput > 0) &&
            !(wallRight && horizontalInput < 0))
        {
            rb.AddForce(
                -wallNormal * 100f,
                ForceMode.Force
            );
        }

        // Counter gravity
        if (useGravity)
        {
            rb.AddForce(
                transform.up * gravityCounterForce,
                ForceMode.Force
            );
        }
    }

    private void StopWallRun()
    {
        isWallRunning = false;

        rb.useGravity = originalGravity;

        targetTilt = 0f;
    }

    private void WallJump()
    {
        exitingWall = true;
        exitWallTimer = exitWallTime;

        Vector3 wallNormal = wallRight
            ? rightWallhit.normal
            : leftWallhit.normal;

        Vector3 forceToApply =
            transform.up * wallJumpUpForce +
            wallNormal * wallJumpSideForce;

        rb.linearVelocity = new Vector3(
            rb.linearVelocity.x,
            0f,
            rb.linearVelocity.z
        );

        rb.AddForce(
            forceToApply,
            ForceMode.Impulse
        );

        StopWallRun();
    }

    private void UpdateCameraEffects()
    {
        if (playerCamera != null)
        {
            float targetFov = isWallRunning
                ? wallRunFov
                : normalFov;

            playerCamera.fieldOfView = Mathf.Lerp(
                playerCamera.fieldOfView,
                targetFov,
                Time.deltaTime * fovTransitionSpeed
            );
        }

        if (cameraHolder != null)
        {
            currentTilt = Mathf.Lerp(
                currentTilt,
                targetTilt,
                Time.deltaTime * tiltTransitionSpeed
            );

            cameraHolder.localRotation =
                initialCameraRotation *
                Quaternion.Euler(0f, 0f, currentTilt);
        }
    }

    private void OnDisable()
    {
        if (rb != null)
            rb.useGravity = originalGravity;

        isWallRunning = false;
        exitingWall = false;
        targetTilt = 0f;
    }
}
