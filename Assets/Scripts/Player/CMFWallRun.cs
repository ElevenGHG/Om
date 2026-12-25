using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Wall Run für das CMF-Paket (ersetzt das alte Wall-Run-Script).
///
/// - In der Luft seitlich an einer Wand entlanglaufen (Wand links oder rechts von der Laufrichtung)
/// - Voraussetzung: genug Geschwindigkeit, Eingabe in Laufrichtung, Mindest-Abstand zum Boden
/// - Zeitlich begrenzt (maxWallRunTime), lädt sich am Boden oder an einer neuen Wand wieder auf
/// - Wall Jump: Sprungtaste während des Wall Runs springt von der Wand weg
/// - Meldet Wall Run und Wall Jump automatisch an CMFCameraFeedback (FOV, Neigung, Impuls)
///
/// Während des Wall Runs wird der AdvancedWalkerController deaktiviert und dieses Script steuert den Mover.
/// Slide, Dash, Grapple, Swing und Klettern können nicht starten, solange der Wall Run läuft
/// (Dash, Grapple und Swing unterbrechen ihn über CancelWallRun).
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFWallRun : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Layer der Wände, an denen man laufen darf (Spieler-Layer NICHT einschließen)")]
    public LayerMask whatIsWall;
    [Tooltip("Layer für die Mindesthöhe über dem Boden (Spieler-Layer am besten ausschließen)")]
    public LayerMask whatIsGround = ~0;
    [Tooltip("Kamera für die Eingaberichtung. Leer = Kamera-Referenz des Walkers, sonst Camera.main")]
    public Transform cameraTransform;
    [Tooltip("Kamera-Feedback (FOV, Neigung, Impulse). Leer = wird unter dem Spieler gesucht")]
    public CMFCameraFeedback cameraFeedback;
    [Tooltip("Optional: Partikel, die während des Wall Runs abgespielt werden (z. B. Staub/Funken an der Wand)")]
    public ParticleSystem wallRunParticles;

    [Header("Wall Running")]
    [Tooltip("Geschwindigkeit entlang der Wand (m/s)")]
    public float wallRunSpeed = 11f;
    [Tooltip("Wie schnell die Wall-Run-Geschwindigkeit erreicht wird (m/s²)")]
    public float acceleration = 25f;
    public float maxWallRunTime = 1.8f;
    [Tooltip("Schwerkraft während des Wall Runs (0 = keine, 1 = normal)")]
    [Range(0f, 1f)] public float gravityScale = 0.1f;
    [Tooltip("Maximale Sinkgeschwindigkeit an der Wand (m/s)")]
    public float maxSinkSpeed = 3f;
    [Tooltip("Wie stark der Spieler an die Wand gedrückt wird (m/s)")]
    public float wallStickSpeed = 2f;
    [Tooltip("Wie viel vom Wall-Run-Speed nach dem Ende als Momentum bleibt (0-1)")]
    [Range(0f, 1f)] public float exitMomentumFactor = 1f;

    [Header("Wall Jump")]
    public KeyCode jumpKey = KeyCode.Space;
    [Tooltip("Sprung nach oben (m/s)")]
    public float wallJumpUpForce = 9f;
    [Tooltip("Sprung von der Wand weg (m/s)")]
    public float wallJumpSideForce = 9f;
    [Tooltip("Wie viel der Lauf-Geschwindigkeit entlang der Wand beim Absprung erhalten bleibt (0-1)")]
    [Range(0f, 1f)] public float wallJumpKeepForward = 0.6f;
    [Tooltip("So lange (s) nach dem Wall Run kann nicht sofort wieder angedockt werden")]
    public float exitWallTime = 0.3f;

    [Header("Detection")]
    [Tooltip("Höhe über den Füßen, von der aus nach Wänden gesucht wird (ca. Brusthöhe)")]
    public float castHeight = 1f;
    [Tooltip("Reichweite ab Mitte des Spielers - muss größer sein als der Collider-Radius (ca. +0.4)")]
    public float wallCheckDistance = 0.9f;
    public float sphereCastRadius = 0.2f;
    [Tooltip("Mindesthöhe über dem Boden, damit ein Wall Run startet (m)")]
    public float minHeightAboveGround = 1.2f;
    [Tooltip("Mindest-Geschwindigkeit (m/s) zum Starten eines Wall Runs")]
    public float minEntrySpeed = 5f;
    [Tooltip("Maximaler Betrag des Cosinus zwischen Laufrichtung und Wand-Normale. Kleiner = man muss paralleler zur Wand laufen")]
    [Range(0.1f, 1f)] public float maxWallApproach = 0.6f;
    [Tooltip("An: Wall Run endet, wenn keine Bewegungstaste gedrückt wird")]
    public bool requireInput = true;

    [Header("Visuals")]
    [Tooltip("Wie schnell sich das Modell in Laufrichtung dreht (nur 3rd Person)")]
    public float modelTurnSpeed = 15f;
    [Tooltip("Partikel an der Wand ausrichten und mitführen")]
    public bool alignParticlesToWall = true;

    // ------------------------------------------------------------------ Öffentlich
    public bool IsWallRunning => wallRunning;
    /// <summary>-1 = Wand links, +1 = Wand rechts (aus Sicht der Kamera).</summary>
    public float WallSide => cameraSide;

    /// <summary>Beendet den Wall Run sofort (z. B. für Dash, Grapple, Swing).</summary>
    public void CancelWallRun()
    {
        if (wallRunning) EndWallRun(false);
    }

    // ------------------------------------------------------------------ Intern
    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CharacterInput characterInput;
    private TurnTowardControllerVelocity turnScript;
    private Transform modelTransform;

    private static readonly FieldInfo SavedMovementVelocityField = typeof(AdvancedWalkerController)
        .GetField("savedMovementVelocity", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private bool wallRunning;
    private bool jumpPressed;

    private Vector3 trackedPosition;
    private Vector3 trackedVelocity;

    private Vector3 wallNormal;
    private Vector3 runDirection;
    private float currentSpeed;
    private float verticalSpeed;
    private float cameraSide;

    private float runTimer;
    private float exitWallTimer;
    private Transform lastWall;

    private Vector3 lastPosition;
    private float blockedTimer;
    private int stepsInRun;

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        characterInput = GetComponent<CharacterInput>();
        turnScript = GetComponentInChildren<TurnTowardControllerVelocity>();
        modelTransform = turnScript != null ? turnScript.transform : null;

        if (cameraTransform == null) cameraTransform = walker.cameraTransform;
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        if (cameraFeedback == null) cameraFeedback = GetComponentInChildren<CMFCameraFeedback>(true);

        runTimer = maxWallRunTime;
        trackedPosition = tr.position;

        if (wallRunParticles != null) wallRunParticles.Stop();
    }

    // ------------------------------------------------------------------ Update: Input, Modell, Partikel
    private void Update()
    {
        if (Input.GetKeyDown(jumpKey))
            jumpPressed = true; // wird im nächsten FixedUpdate verarbeitet

        if (!wallRunning) return;

        if (modelTransform != null)
        {
            Vector3 flat = Vector3.ProjectOnPlane(runDirection, tr.up);
            if (flat.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(flat, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }

        if (wallRunParticles != null && alignParticlesToWall)
        {
            Transform p = wallRunParticles.transform;
            p.position = tr.position + tr.up * 0.3f - wallNormal * 0.45f;
            p.rotation = Quaternion.LookRotation(wallNormal, tr.up);
        }
    }

    // ------------------------------------------------------------------ FixedUpdate
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Tatsächliche Geschwindigkeit aus der Positionsänderung
        trackedVelocity = (tr.position - trackedPosition) / dt;
        trackedPosition = tr.position;

        if (exitWallTimer > 0f) exitWallTimer -= dt;

        if (wallRunning)
        {
            WallRunStep(dt);
            jumpPressed = false;
            return;
        }

        // Ein anderes Script (Slide, Dash, Grapple, Swing, Klettern) hat den Walker übernommen
        if (!walker.enabled)
        {
            jumpPressed = false;
            return;
        }

        // Am Boden: Wall-Run-Zeit auffrischen
        if (mover.IsGrounded())
        {
            runTimer = maxWallRunTime;
            lastWall = null;
        }
        else
        {
            TryStartWallRun();
        }

        jumpPressed = false;
    }

    // ------------------------------------------------------------------ Start
    private void TryStartWallRun()
    {
        if (exitWallTimer > 0f || runTimer <= 0f) return;

        Vector3 up = tr.up;
        Vector3 velocityFlat = Vector3.ProjectOnPlane(trackedVelocity, up);
        float speed = velocityFlat.magnitude;
        if (speed < minEntrySpeed) return;

        Vector3 travel = velocityFlat / speed;

        // Eingabe muss grob in Laufrichtung zeigen
        Vector3 input = GetWorldInput();
        bool hasInput = input.sqrMagnitude > 0.01f;
        if (requireInput && !hasInput) return;
        if (hasInput && Vector3.Dot(input.normalized, travel) < 0.3f) return;

        // Zu nah am Boden: kein Wall Run
        if (HasGroundBelow()) return;

        if (!FindWall(travel, out RaycastHit hit, out float side)) return;

        // Nicht frontal in die Wand laufen (das wäre Klettern)
        if (Mathf.Abs(Vector3.Dot(travel, hit.normal)) > maxWallApproach) return;

        // Neue Wand: Zeit auffrischen
        if (hit.transform != lastWall) runTimer = maxWallRunTime;
        if (runTimer <= 0f) return;

        StartWallRun(hit, travel, velocityFlat);
    }

    private void StartWallRun(RaycastHit hit, Vector3 travel, Vector3 velocityFlat)
    {
        Vector3 up = tr.up;

        wallRunning = true;
        wallNormal = hit.normal;
        lastWall = hit.transform;

        Vector3 along = Vector3.Cross(wallNormal, up).normalized;
        if (Vector3.Dot(along, travel) < 0f) along = -along;
        runDirection = along;

        currentSpeed = Mathf.Max(Vector3.Dot(velocityFlat, along), minEntrySpeed);
        verticalSpeed = Vector3.Dot(trackedVelocity, up);

        lastPosition = tr.position;
        blockedTimer = 0f;
        stepsInRun = 0;

        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;

        UpdateCameraSide();
        if (cameraFeedback != null) cameraFeedback.SetWallRun(true, cameraSide);
        if (wallRunParticles != null) wallRunParticles.Play();
    }

    // ------------------------------------------------------------------ Lauf
    private void WallRunStep(float dt)
    {
        mover.CheckForGround();
        mover.SetExtendSensorRange(false);

        // Gelandet: Wall Run beenden
        if (mover.IsGrounded())
        {
            EndWallRun(false);
            return;
        }

        // Wall Jump
        if (jumpPressed)
        {
            EndWallRun(true);
            return;
        }

        // Wand weiter vorhanden? (folgt auch Kurven)
        if (!RedetectWall(out RaycastHit hit))
        {
            EndWallRun(false);
            return;
        }
        wallNormal = hit.normal;

        // Eingabe prüfen: loslassen, nach hinten oder stark von der Wand weg beendet den Wall Run
        Vector3 input = GetWorldInput();
        bool hasInput = input.sqrMagnitude > 0.01f;
        if (requireInput && !hasInput)
        {
            EndWallRun(false);
            return;
        }
        if (hasInput)
        {
            Vector3 inputDir = input.normalized;
            if (Vector3.Dot(inputDir, runDirection) < -0.3f || Vector3.Dot(inputDir, wallNormal) > 0.8f)
            {
                EndWallRun(false);
                return;
            }
        }

        runTimer -= dt;
        if (runTimer <= 0f)
        {
            EndWallRun(false);
            return;
        }

        // Richtung entlang der Wand neu berechnen (Kurven)
        Vector3 up = tr.up;
        Vector3 along = Vector3.Cross(wallNormal, up).normalized;
        if (Vector3.Dot(along, runDirection) < 0f) along = -along;
        runDirection = along;

        currentSpeed = Mathf.MoveTowards(currentSpeed, wallRunSpeed, acceleration * dt);

        verticalSpeed -= walker.gravity * gravityScale * dt;
        verticalSpeed = Mathf.Max(verticalSpeed, -maxSinkSpeed);

        // Hindernis (Ecke, Pfosten) voraus? Dann beenden
        if (stepsInRun > 1)
        {
            float movedAlong = Vector3.Dot(tr.position - lastPosition, runDirection) / dt;
            if (movedAlong < currentSpeed * 0.3f) blockedTimer += dt;
            else blockedTimer = 0f;

            if (blockedTimer > 0.1f)
            {
                currentSpeed = 0f;
                EndWallRun(false);
                return;
            }
        }
        lastPosition = tr.position;
        stepsInRun++;

        Vector3 velocity = runDirection * currentSpeed + up * verticalSpeed - wallNormal * wallStickSpeed;
        mover.SetVelocity(velocity);

        UpdateCameraSide();
        if (cameraFeedback != null) cameraFeedback.SetWallRun(true, cameraSide);
    }

    private void EndWallRun(bool jumped)
    {
        if (!wallRunning) return;
        wallRunning = false;

        Vector3 up = tr.up;
        Vector3 momentum;

        if (jumped)
        {
            // Absprung von der Wand: nach oben, von der Wand weg, dazu ein Teil des Lauf-Schwungs
            momentum = up * wallJumpUpForce
                       + wallNormal * wallJumpSideForce
                       + runDirection * (currentSpeed * wallJumpKeepForward);

            if (cameraFeedback != null) cameraFeedback.WallJump(wallNormal);
        }
        else
        {
            momentum = (runDirection * currentSpeed * exitMomentumFactor) + up * verticalSpeed;
        }

        exitWallTimer = exitWallTime;

        walker.enabled = true;
        if (turnScript != null) turnScript.enabled = true;

        // Veraltete Lauf-Geschwindigkeit darf der Walker nicht zusätzlich als Momentum übernehmen
        ResetWalkerMovementVelocity();
        walker.SetMomentum(momentum);

        if (cameraFeedback != null) cameraFeedback.SetWallRun(false, 0f);
        if (wallRunParticles != null) wallRunParticles.Stop();
    }

    // ------------------------------------------------------------------ Wand-Suche
    /// <summary>Sucht links/rechts der Laufrichtung nach einer steilen Wand. side: +1 rechts, -1 links (relativ zur Laufrichtung).</summary>
    private bool FindWall(Vector3 travel, out RaycastHit hit, out float side)
    {
        Vector3 up = tr.up;
        Vector3 right = Vector3.Cross(up, travel);
        Vector3 origin = tr.position + up * castHeight;

        bool hitRight = Physics.SphereCast(origin, sphereCastRadius, right, out RaycastHit hitR,
            wallCheckDistance, whatIsWall, QueryTriggerInteraction.Ignore);
        bool hitLeft = Physics.SphereCast(origin, sphereCastRadius, -right, out RaycastHit hitL,
            wallCheckDistance, whatIsWall, QueryTriggerInteraction.Ignore);

        // Nur steile Flächen zählen als Wand
        if (hitRight && Mathf.Abs(Vector3.Dot(hitR.normal, up)) > 0.5f) hitRight = false;
        if (hitLeft && Mathf.Abs(Vector3.Dot(hitL.normal, up)) > 0.5f) hitLeft = false;

        if (!hitRight && !hitLeft)
        {
            hit = default;
            side = 0f;
            return false;
        }

        if (hitRight && (!hitLeft || hitR.distance <= hitL.distance))
        {
            hit = hitR;
            side = 1f;
        }
        else
        {
            hit = hitL;
            side = -1f;
        }
        return true;
    }

    /// <summary>Während des Wall Runs: Wand in Richtung der letzten Normale erneut suchen (folgt Kurven).</summary>
    private bool RedetectWall(out RaycastHit hit)
    {
        Vector3 up = tr.up;
        Vector3 origin = tr.position + up * castHeight;

        if (Physics.SphereCast(origin, sphereCastRadius, -wallNormal, out hit,
                wallCheckDistance + 0.3f, whatIsWall, QueryTriggerInteraction.Ignore))
        {
            return Mathf.Abs(Vector3.Dot(hit.normal, up)) <= 0.5f;
        }
        return false;
    }

    private bool HasGroundBelow()
    {
        Vector3 origin = tr.position + tr.up * 0.2f;
        return Physics.Raycast(origin, -tr.up, minHeightAboveGround, whatIsGround, QueryTriggerInteraction.Ignore);
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
    /// <summary>Wandseite aus Sicht der Kamera: -1 = links, +1 = rechts (für Kamera-Neigung).</summary>
    private void UpdateCameraSide()
    {
        Transform c = cameraTransform != null ? cameraTransform : tr;
        Vector3 right = Vector3.ProjectOnPlane(c.right, tr.up).normalized;
        Vector3 towardWall = -wallNormal;
        cameraSide = Mathf.Clamp(Vector3.Dot(towardWall, right) * 2f, -1f, 1f);
    }

    private void ResetWalkerMovementVelocity()
    {
        if (SavedMovementVelocityField != null)
            SavedMovementVelocityField.SetValue(walker, Vector3.zero);
    }

    /// <summary>WASD-Eingabe als Weltrichtung (kamerarelativ, flach auf der Bodenebene).</summary>
    private Vector3 GetWorldInput()
    {
        float h = characterInput != null ? characterInput.GetHorizontalMovementInput() : Input.GetAxisRaw("Horizontal");
        float v = characterInput != null ? characterInput.GetVerticalMovementInput() : Input.GetAxisRaw("Vertical");

        Vector3 up = tr.up;
        Vector3 dir;
        if (cameraTransform != null)
        {
            dir = Vector3.ProjectOnPlane(cameraTransform.right, up).normalized * h
                + Vector3.ProjectOnPlane(cameraTransform.forward, up).normalized * v;
        }
        else
        {
            dir = tr.right * h + tr.forward * v;
        }

        return dir.sqrMagnitude > 1f ? dir.normalized : dir;
    }
}