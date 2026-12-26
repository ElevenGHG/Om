using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Dash für das CMF-Paket (umgebaute Version des Rigidbody-Dashing-Scripts).
///
/// - Taste (Standard: E): kurzer Geschwindigkeitsschub in Blick- oder Eingaberichtung
/// - Funktioniert in 3rd und 1st Person (Richtung kommt von der Kamera)
/// - Bricht einen laufenden Slide (CMFSlide) oder das Klettern (CMFClimbing) ab und dasht sofort
/// - Danach bekommt der Walker einen Teil des Dash-Speeds als Momentum zurück
///
/// Während des Dashs wird der AdvancedWalkerController deaktiviert und dieses Script steuert
/// den Mover direkt. Alle Werte sind in m/s (nicht mehr als Rigidbody-Impuls).
/// Ersetzt: Dashing, PlayerMovementDashing-Referenzen, Rigidbody und PlayerCam.DoFov.
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFDashing : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Kamera/Kamera-Pivot für die Dash-Richtung. Leer = Kamera-Referenz des Walkers, sonst Camera.main")]
    public Transform playerCam;

    [Header("Dashing")]
    [Tooltip("Dash-Geschwindigkeit (m/s). Distanz = dashForce * dashDuration")]
    public float dashForce = 25f;
    [Tooltip("Zusätzliche Geschwindigkeit nach oben während des Dashs (m/s)")]
    public float dashUpwardForce = 0f;
    [Tooltip("Maximale Aufwärts-Geschwindigkeit während des Dashs (0 = kein Limit)")]
    public float maxDashYSpeed = 0f;
    public float dashDuration = 0.2f;
    [Tooltip("Wie viel vom Dash-Speed danach als Momentum an den Walker übergeben wird (0-1)")]
    [Range(0f, 1f)] public float endMomentumFactor = 0.6f;

    [Header("CameraEffects")]
    public bool useFovEffect = true;
    [Tooltip("Leer = Camera in/unter playerCam, sonst Camera.main")]
    public Camera dashCamera;
    public float dashFov = 95f;
    public float fovLerpSpeed = 12f;

    [Header("Settings")]
    [Tooltip("An: dasht dorthin, wohin die Kamera schaut (inkl. hoch/runter) - ideal für 1st Person.\n" +
             "Aus: flach auf dem Boden (ohne hoch/runter) - ideal für 3rd Person, wo die Kamera nach unten geneigt ist.")]
    public bool useCameraForward = false;
    [Tooltip("An: Richtung aus WASD (kamerarelativ). Aus: immer nach vorne")]
    public bool allowAllDirections = true;
    public bool disableGravity = false;
    [Tooltip("An: bisherige Geschwindigkeit wird ersetzt. Aus: wird zum Dash addiert")]
    public bool resetVel = true;
    [Tooltip("Wie schnell sich das Modell in Dash-Richtung dreht (nur 3rd Person)")]
    public float modelTurnSpeed = 20f;

    [Header("Cooldown")]
    public float dashCd = 1.5f;

    [Header("Input")]
    public KeyCode dashKey = KeyCode.E;

    // ------------------------------------------------------------------ Öffentlich
    public bool IsDashing => dashing;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

    /// <summary>Bricht einen laufenden Dash sofort ab (z. B. für den Greifhaken).</summary>
    public void CancelDash()
    {
        if (dashing) EndDash(false);
    }

    // ------------------------------------------------------------------ Intern
    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CharacterInput characterInput;
    private TurnTowardControllerVelocity turnScript;
    private Transform modelTransform;
    private CMFSlide slide;         // optional
    private CMFClimbing climbing;   // optional
    private CMFSwinging swinging;   // optional
    private CMFWallRun wallRun;     // optional
    private CMFPlatformRider platformRider; // optional

    private static readonly FieldInfo SavedMovementVelocityField = typeof(AdvancedWalkerController)
        .GetField("savedMovementVelocity", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private bool dashing;
    private bool dashPressed;
    private float cooldownTimer;
    private float dashTimer;
    private Vector3 dashVelocity;
    private Vector3 lastVelocity;
    private Vector3 lastPosition;
    private float gravityVelocity;
    private float blockedTimer;
    private int stepsInDash;

    private bool fovActive;
    private float baseFov;

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        characterInput = GetComponent<CharacterInput>();
        turnScript = GetComponentInChildren<TurnTowardControllerVelocity>();
        modelTransform = turnScript != null ? turnScript.transform : null;
        slide = GetComponent<CMFSlide>();
        climbing = GetComponent<CMFClimbing>();
        swinging = GetComponent<CMFSwinging>();
        wallRun = GetComponent<CMFWallRun>();
        platformRider = GetComponent<CMFPlatformRider>();

        if (playerCam == null) playerCam = walker.cameraTransform;
        if (playerCam == null && Camera.main != null) playerCam = Camera.main.transform;

        if (dashCamera == null && playerCam != null) dashCamera = playerCam.GetComponentInChildren<Camera>();
        if (dashCamera == null) dashCamera = Camera.main;
    }

    // ------------------------------------------------------------------ Update: Input, FOV, Modell
    private void Update()
    {
        if (Input.GetKeyDown(dashKey))
            dashPressed = true; // wird im nächsten FixedUpdate verarbeitet

        UpdateFov();

        if (dashing && modelTransform != null)
        {
            Vector3 flat = Vector3.ProjectOnPlane(dashVelocity, tr.up);
            if (flat.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(flat, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }
    }

    private void UpdateFov()
    {
        if (!useFovEffect || dashCamera == null || !fovActive) return;

        float target = dashing ? dashFov : baseFov;
        dashCamera.fieldOfView = Mathf.Lerp(dashCamera.fieldOfView, target, fovLerpSpeed * Time.deltaTime);

        if (!dashing && Mathf.Abs(dashCamera.fieldOfView - baseFov) < 0.05f)
        {
            dashCamera.fieldOfView = baseFov;
            fovActive = false;
        }
    }

    // ------------------------------------------------------------------ FixedUpdate: Dash
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (cooldownTimer > 0f) cooldownTimer -= dt;

        if (dashing)
        {
            dashPressed = false;
            DashStep(dt);
            return;
        }

        if (dashPressed)
        {
            dashPressed = false;
            TryStartDash();
        }
    }

    private void TryStartDash()
    {
        if (cooldownTimer > 0f) return;

        // Andere Fähigkeiten, die den Walker übernommen haben, werden vom Dash unterbrochen
        if (slide != null && slide.IsSliding) slide.CancelSlide();
        if (climbing != null && climbing.IsClimbing) climbing.CancelClimb();
        if (swinging != null && swinging.IsSwinging) swinging.StopSwing();
        if (wallRun != null && wallRun.IsWallRunning) wallRun.CancelWallRun();

        if (!walker.enabled) return; // ein unbekanntes Script hat die Kontrolle

        StartDash();
    }

    private void StartDash()
    {
        dashing = true;
        dashTimer = 0f;
        cooldownTimer = dashCd;
        gravityVelocity = 0f;
        blockedTimer = 0f;
        stepsInDash = 0;
        lastPosition = tr.position;

        Vector3 direction = GetDirection();
        dashVelocity = direction * dashForce + tr.up * dashUpwardForce;
        if (!resetVel) dashVelocity += walker.GetVelocity();
        lastVelocity = dashVelocity;

        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;

        if (useFovEffect && dashCamera != null)
        {
            if (!fovActive) baseFov = dashCamera.fieldOfView; // nur merken, wenn nicht gerade zurückgeblendet wird
            fovActive = true;
        }
    }

    private void DashStep(float dt)
    {
        dashTimer += dt;
        if (dashTimer >= dashDuration)
        {
            EndDash(false);
            return;
        }

        mover.CheckForGround();
        bool grounded = mover.IsGrounded();

        Vector3 velocity = dashVelocity;

        // Schwerkraft nur in der Luft aufbauen (am Boden führt der Mover den Spieler am Untergrund entlang)
        if (!disableGravity)
        {
            if (grounded && Vector3.Dot(dashVelocity, tr.up) <= 0.1f) gravityVelocity = 0f;
            else if (!grounded) gravityVelocity += walker.gravity * dt;
        }
        velocity -= tr.up * gravityVelocity;

        // Aufwärts-Limit (wie maxYSpeed im Original)
        if (maxDashYSpeed > 0f)
        {
            float up = Vector3.Dot(velocity, tr.up);
            if (up > maxDashYSpeed) velocity -= tr.up * (up - maxDashYSpeed);
        }

        mover.SetExtendSensorRange(grounded && Vector3.Dot(velocity, tr.up) <= 0.1f);

        // Hindernis getroffen? Dann Dash früh beenden, statt in die Wand zu drücken
        if (stepsInDash > 1)
        {
            // Bewegung der Plattform abziehen, sonst würde eine gegenläufige Plattform wie eine Wand wirken
            Vector3 carry = platformRider != null ? platformRider.PlatformVelocity : Vector3.zero;
            float moved = ((tr.position - lastPosition) / dt - carry).magnitude;
            if (moved < velocity.magnitude * 0.3f) blockedTimer += dt;
            else blockedTimer = 0f;

            if (blockedTimer > 0.06f)
            {
                EndDash(true);
                return;
            }
        }
        lastPosition = tr.position;
        stepsInDash++;

        lastVelocity = velocity;
        mover.SetVelocity(velocity);
    }

    private void EndDash(bool blocked)
    {
        dashing = false;

        walker.enabled = true;
        if (turnScript != null) turnScript.enabled = true;

        // Veraltete Lauf-Geschwindigkeit darf der Walker nicht zusätzlich als Momentum übernehmen
        ResetWalkerMovementVelocity();

        Vector3 exitMomentum = blocked ? Vector3.zero : lastVelocity * endMomentumFactor;
        walker.SetMomentum(exitMomentum);
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
    private Vector3 GetDirection()
    {
        float h = characterInput != null ? characterInput.GetHorizontalMovementInput() : Input.GetAxisRaw("Horizontal");
        float v = characterInput != null ? characterInput.GetVerticalMovementInput() : Input.GetAxisRaw("Vertical");

        Transform t = playerCam != null ? playerCam : tr;
        Vector3 forward;
        Vector3 right;

        if (useCameraForward)
        {
            forward = t.forward;  // dorthin, wo du hinschaust (inkl. hoch/runter)
            right = t.right;
        }
        else
        {
            forward = Vector3.ProjectOnPlane(t.forward, tr.up).normalized; // flach, ohne hoch/runter
            right = Vector3.ProjectOnPlane(t.right, tr.up).normalized;
        }

        Vector3 direction = allowAllDirections ? forward * v + right * h : forward;

        if (Mathf.Approximately(h, 0f) && Mathf.Approximately(v, 0f))
            direction = forward;

        if (direction.sqrMagnitude < 0.0001f)
            direction = tr.forward;

        return direction.normalized;
    }

    private void ResetWalkerMovementVelocity()
    {
        if (SavedMovementVelocityField != null)
            SavedMovementVelocityField.SetValue(walker, Vector3.zero);
    }
}