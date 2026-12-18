
using UnityEngine;
using CMF;

[DefaultExecutionOrder(100)]
public class WallRun : MonoBehaviour
{
    [Header("Wallrunning")]
    public LayerMask whatIsWall;
    public float wallRunSpeed = 10f;
    public float maxWallRunTime = 3f;
    public float climbSpeed = 5f;
    public float wallRunAcceleration = 40f;
    public float wallStickSpeed = 2f;

    [Header("Exiting")]
    private bool exitingWall;
    public float exitWallTime = 0.2f;
    private float exitWallTimer;

    [Header("Gravity")]
    public float wallRunGravity = 15f;
    public float wallRunGravityMultiplier = 1f;
    public float maxWallRunFallSpeed = 8f;

    [Header("Wall Jump")]
    public float wallJumpUpForce = 12f;
    public float wallJumpSideForce = 15f;

    [Header("Input")]
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode upwardsRunKey = KeyCode.LeftShift;
    public KeyCode downwardsRunKey = KeyCode.LeftControl;

    [Header("Detection")]
    public float wallCheckDistance = 1f;

    [Header("References")]
    public Transform orientation;
    public AdvancedWalkerController controller;
    public WallRunCameraEffect wallRunCamera;

    private CharacterInput characterInput;

    private RaycastHit leftWallHit;
    private RaycastHit rightWallHit;

    private bool wallLeft;
    private bool wallRight;
    private bool wallRunning;

    private bool upwardsRunning;
    private bool downwardsRunning;

    private float verticalInput;
    private float wallRunTimer;

    private float originalGravity;
    private float originalAirFriction;

    private Vector3 wallNormal;
    private Vector3 wallForward;


    private void Start()
    {
        if (wallRunCamera == null)
            wallRunCamera = GetComponentInChildren<WallRunCameraEffect>();

        if (controller == null)
            controller = GetComponent<AdvancedWalkerController>();

        characterInput = GetComponent<CharacterInput>();

        if (controller == null || characterInput == null)
        {
            Debug.LogError("CMF components missing!", this);
            enabled = false;
            return;
        }

        if (orientation == null)
            orientation = transform;

        originalGravity = controller.gravity;
        originalAirFriction = controller.airFriction;
    }


    private void Update()
    {
        CheckForWall();

        verticalInput = characterInput.GetVerticalMovementInput();

        upwardsRunning = Input.GetKey(upwardsRunKey);
        downwardsRunning = Input.GetKey(downwardsRunKey);

        StateMachine();

        if (wallRunCamera != null)
        {
            wallRunCamera.SetWallRun(wallRunning, wallRight);
        }
    }


    private void FixedUpdate()
    {
        if (wallRunning)
            WallRunningMovement();
    }


    private void CheckForWall()
    {
        Vector3 origin = transform.position + transform.up;

        wallRight = Physics.Raycast(
            origin,
            orientation.right,
            out rightWallHit,
            wallCheckDistance,
            whatIsWall
        );

        wallLeft = Physics.Raycast(
            origin,
            -orientation.right,
            out leftWallHit,
            wallCheckDistance,
            whatIsWall
        );
    }


    private void StateMachine()
    {
        if ((wallLeft || wallRight) && verticalInput > 0f && !controller.IsGrounded() && !exitingWall)
        {
            if (!wallRunning)
                StartWallRun();

            if(wallRunTimer > 0f)
                wallRunTimer -= Time.deltaTime;

            if(wallRunTimer <= 0f)
            {
                exitingWall = true;
                exitWallTimer = exitWallTime;
            }

            if (Input.GetKeyDown(jumpKey))
                WallJump();
        }

        else if (exitingWall)
        {
            // Stop wallrunning while exiting the wall
            if (wallRunning)
                StopWallRun();

            // Count down the exit timer
            exitWallTimer -= Time.deltaTime;

            // Allow wallrunning again after the timer expires
            if (exitWallTimer <= 0f)
            {
                exitingWall = false;
            }
        }

        else if (wallRunning)
        {
            StopWallRun();
        }
    }


    private void StartWallRun()
    {
        wallRunning = true;
        wallRunTimer = maxWallRunTime;

        controller.gravity = 0f;
        controller.airFriction = 0f;

        UpdateWallNormal();
        CalculateWallDirection();
    }


    private void WallRunningMovement()
    {
        UpdateWallNormal();
        CalculateWallDirection();

        Vector3 currentMomentum = controller.GetMomentum();

        // Vertical movement
        float verticalSpeed = 0f;

        if (upwardsRunning)
            verticalSpeed = climbSpeed;
        else if (downwardsRunning)
            verticalSpeed = -climbSpeed;

        // Wallrun gravity
        currentMomentum += Vector3.down * wallRunGravity *
                           wallRunGravityMultiplier *
                           Time.fixedDeltaTime;

        // Limit falling speed
        float verticalVelocity = Vector3.Dot(currentMomentum, transform.up);

        if (verticalVelocity < -maxWallRunFallSpeed)
        {
            currentMomentum += transform.up *
                (-maxWallRunFallSpeed - verticalVelocity);
        }

        // Target momentum
        Vector3 targetMomentum =
            wallForward * wallRunSpeed +
            transform.up * verticalSpeed -
            wallNormal * wallStickSpeed;

        // Movement acceleration
        Vector3 newMomentum = Vector3.MoveTowards(
            currentMomentum,
            targetMomentum,
            wallRunAcceleration * Time.fixedDeltaTime
        );

        controller.SetMomentum(newMomentum);
    }


    private void UpdateWallNormal()
    {
        wallNormal = wallRight
            ? rightWallHit.normal
            : leftWallHit.normal;
    }


    private void CalculateWallDirection()
    {
        wallForward = Vector3.Cross(wallNormal, transform.up).normalized;

        if (Vector3.Dot(wallForward, orientation.forward) < 0f)
            wallForward = -wallForward;
    }


    private void WallJump()
    {
        exitingWall = true;
        exitWallTimer = exitWallTime;

        UpdateWallNormal();

        Vector3 currentMomentum = controller.GetMomentum();

        controller.SetMomentum(new Vector3(
            currentMomentum.x,
            0f,
            currentMomentum.z
        ));

        Vector3 jumpImpulse =
            transform.up * wallJumpUpForce +
            wallNormal * wallJumpSideForce;

        controller.AddMomentum(jumpImpulse);

        StopWallRun();
    }


    private void StopWallRun()
    {
        wallRunning = false;

        controller.gravity = originalGravity;
        controller.airFriction = originalAirFriction;
    }


    private void OnDisable()
    {
        if (controller != null && wallRunning)
            StopWallRun();
    }
}
