using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Wand-Klettern für das CMF-Paket (umgebaute Version des Rigidbody-Climbing-Scripts).
///
/// - Klettern: Auf eine Wand zulaufen (WASD, kamerarelativ) -> Spieler klettert nach oben
/// - Klettern ist zeitlich begrenzt (maxClimbTime), die Zeit lädt sich an einer neuen Wand
///   oder am Boden wieder auf
/// - Climb-Jump: Leertaste an der Wand -> Absprung von der Wand weg (begrenzte Anzahl)
///
/// Während des Kletterns wird der AdvancedWalkerController deaktiviert und dieses Script
/// steuert den Mover direkt. Danach wird der Walker wieder aktiviert und bekommt Momentum.
/// Das Script ist komplett unabhängig von PlayerMovementAdvanced / Rigidbody-Referenzen.
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFClimbing : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Layer der Wände, an denen geklettert werden darf (Spieler-Layer NICHT einschließen)")]
    public LayerMask whatIsWall;
    [Tooltip("Kamera für kamerarelative Richtung. Leer = Kamera-Referenz des Walkers, sonst Camera.main")]
    public Transform cameraTransform;

    [Header("Climbing")]
    [Tooltip("Kletter-Geschwindigkeit nach oben (m/s)")]
    public float climbSpeed = 5f;
    public float maxClimbTime = 1.5f;
    [Tooltip("Wie stark der Spieler beim Klettern an die Wand gedrückt wird (m/s)")]
    public float wallStickSpeed = 1.5f;
    [Tooltip("Wie viel vom Kletter-Speed nach oben beim Loslassen/Ende erhalten bleibt (0-1) - hilft beim Über-die-Kante-Kommen")]
    [Range(0f, 1f)] public float exitUpwardMomentum = 1f;

    [Header("Grapple Assist")]
    [Tooltip("Nach dem Greifhaken: so lange wird nach einer Wand gesucht und automatisch geklettert, auch ohne Eingabe")]
    public float grappleAssistTime = 0.75f;
    [Tooltip("Zusätzliche Reichweite der Wandsuche direkt nach dem Greifhaken")]
    public float assistExtraRange = 0.8f;
    [Tooltip("Geschwindigkeit, mit der man beim Start des Kletterns an die Wand gezogen wird (m/s)")]
    public float attachStickSpeed = 6f;
    [Tooltip("So lange (s) nach dem Klettern-Start wird stärker an die Wand gezogen")]
    public float attachTime = 0.25f;

    [Header("ClimbJumping")]
    [Tooltip("Sprung nach oben (m/s)")]
    public float climbJumpUpForce = 10f;
    [Tooltip("Sprung von der Wand weg (m/s)")]
    public float climbJumpBackForce = 8f;
    public KeyCode jumpKey = KeyCode.Space;
    public int climbJumps = 1;
    private int climbJumpsLeft;

    [Header("Detection")]
    [Tooltip("Höhe über den Füßen, von der aus nach Wänden gesucht wird (ca. Brusthöhe)")]
    public float castHeight = 1f;
    [Tooltip("Reichweite ab Mitte des Spielers - muss größer sein als der Collider-Radius (ca. +0.4)")]
    public float detectionLength = 0.9f;
    public float sphereCastRadius = 0.25f;
    [Tooltip("Maximaler Winkel zwischen Laufrichtung und Wand-Normale, damit geklettert wird")]
    public float maxWallLookAngle = 30f;
    public float minWallNormalAngleChange = 15f;

    [Header("Exiting")]
    public bool exitingWall;
    public float exitWallTime = 0.3f;
    private float exitWallTimer;

    [Header("Visuals")]
    [Tooltip("Wie schnell sich das Modell zur Wand dreht")]
    public float modelTurnSpeed = 15f;

    // ------------------------------------------------------------------ Öffentlich
    public bool IsClimbing => climbing;
    /// <summary>Collider der Wand, an der man gerade klettert (für das Plattform-System).</summary>
    public Collider CurrentWallCollider => frontWallHit.collider;

    /// <summary>Bricht das Klettern sofort ab (z. B. für den Dash).</summary>
    public void CancelClimb()
    {
        StopClimbing();
    }

    /// <summary>
    /// Wird vom Greifhaken aufgerufen, wenn der Flug an einer Wand endet: sucht eine Wand in Richtung
    /// des Zielpunkts und geht automatisch ins Klettern über (auch ohne Eingabe), mit frischer Kletterzeit.
    /// </summary>
    public bool TryAssistClimb(Vector3 targetPoint, LayerMask extraWallMask)
    {
        Vector3 origin = tr.position + tr.up * castHeight;

        Vector3 dir = Vector3.ProjectOnPlane(targetPoint - origin, tr.up);
        if (dir.sqrMagnitude < 0.01f) dir = lastCastDir;
        dir.Normalize();

        // Die Fläche, an der man sich festgehakt hat, zählt hier immer als Wand
        int mask = whatIsWall.value | extraWallMask.value;

        if (!Physics.SphereCast(origin, sphereCastRadius, dir, out RaycastHit hit, detectionLength + assistExtraRange,
                mask, QueryTriggerInteraction.Ignore))
            return false;

        // Nur echte Wände, keine Böden oder Decken
        if (Mathf.Abs(Vector3.Dot(hit.normal, tr.up)) > 0.5f) return false;

        // Gerade auf die Wand ausrichten (sonst scheitert der Winkel-Check bei schrägem Anflug)
        Vector3 straightToWall = Vector3.ProjectOnPlane(-hit.normal, tr.up);
        lastCastDir = straightToWall.sqrMagnitude > 0.01f ? straightToWall.normalized : dir;

        assistMask = extraWallMask;
        assistTimer = grappleAssistTime;

        // Wie an einer neuen Wand: Kletterzeit und Climb-Jumps auffrischen
        lastWall = null;
        climbTimer = maxClimbTime;
        climbJumpsLeft = climbJumps;
        exitingWall = false;

        return true;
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

    private float climbTimer;
    private bool climbing;
    private bool jumpPressedFlag;

    private bool hasInput;
    private Vector3 lastCastDir;
    private RaycastHit frontWallHit;
    private bool wallFront;
    private float wallLookAngle;

    private float assistTimer; // Zeitfenster nach dem Greifhaken, in dem automatisch geklettert wird
    private bool assistClimb;  // aktuelles Klettern wurde durch die Hilfe gestartet (Eingabe nicht nötig)
    private LayerMask assistMask; // Layer der Greifhaken-Wand: darf nach dem Greifhaken beklettert werden
    private float climbStartTime;

    private Transform lastWall;
    private Vector3 lastWallNormal;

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

        lastCastDir = tr.forward;
    }

    // ------------------------------------------------------------------ Update: Input + Modell-Drehung
    private void Update()
    {
        if (Input.GetKeyDown(jumpKey))
            jumpPressedFlag = true; // wird im nächsten FixedUpdate verarbeitet

        if (climbing && modelTransform != null)
        {
            Vector3 toWall = Vector3.ProjectOnPlane(-frontWallHit.normal, tr.up);
            if (toWall.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(toWall, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }
    }

    // ------------------------------------------------------------------ FixedUpdate: Logik + Bewegung
    private void FixedUpdate()
    {
        // Walker ist von einem anderen Script übernommen (z. B. Slide) -> nichts tun
        if (!climbing && !walker.enabled)
        {
            jumpPressedFlag = false;
            return;
        }

        if (assistTimer > 0f) assistTimer -= Time.fixedDeltaTime;

        WallCheck();
        StateMachine(Time.fixedDeltaTime);

        if (climbing && !exitingWall) ClimbingMovement();

        jumpPressedFlag = false;
    }

    private void StateMachine(float dt)
    {
        bool wantsToClimb = wallFront && hasInput && wallLookAngle < maxWallLookAngle && !exitingWall;

        // State 1 - Climbing
        if (wantsToClimb)
        {
            if (!climbing && climbTimer > 0) StartClimbing();

            // timer
            if (climbTimer > 0) climbTimer -= dt;
            if (climbTimer < 0) StopClimbing();
        }

        // State 2 - Exiting
        else if (exitingWall)
        {
            if (climbing) StopClimbing();

            if (exitWallTimer > 0) exitWallTimer -= dt;
            if (exitWallTimer < 0) exitingWall = false;
        }

        // State 3 - None
        else
        {
            if (climbing) StopClimbing();
        }

        // Climb-Jump nur an der Wand in der Luft oder beim Klettern (am Boden springt normal der Walker)
        if (wallFront && jumpPressedFlag && climbJumpsLeft > 0 && (climbing || !mover.IsGrounded()))
            ClimbJump();
    }

    private void WallCheck()
    {
        // Suchrichtung = kamerarelative Eingabe, ohne Eingabe die zuletzt benutzte Richtung
        Vector3 input = GetWorldInput();
        bool realInput = input.sqrMagnitude > 0.01f;
        if (realInput) lastCastDir = input.normalized;

        // Nach dem Greifhaken zählt der Spieler als "drückt zur Wand", solange er nicht selbst eine Richtung eingibt
        hasInput = realInput || assistTimer > 0f || (climbing && assistClimb);

        Vector3 origin = tr.position + tr.up * castHeight;
        // Direkt nach dem Greifhaken darf auch an Flächen geklettert werden, an denen man sich festgehakt hat
        int wallMask = whatIsWall.value;
        if (assistTimer > 0f || (climbing && assistClimb)) wallMask |= assistMask.value;

        wallFront = Physics.SphereCast(origin, sphereCastRadius, lastCastDir, out frontWallHit,
            detectionLength, wallMask, QueryTriggerInteraction.Ignore);

        bool newWall = false;
        if (wallFront)
        {
            wallLookAngle = Vector3.Angle(lastCastDir, -frontWallHit.normal);
            newWall = frontWallHit.transform != lastWall
                      || Mathf.Abs(Vector3.Angle(lastWallNormal, frontWallHit.normal)) > minWallNormalAngleChange;
        }

        if (newWall || mover.IsGrounded())
        {
            climbTimer = maxClimbTime;
            climbJumpsLeft = climbJumps;
        }
    }

    private void StartClimbing()
    {
        climbing = true;
        assistClimb = assistTimer > 0f;
        assistTimer = 0f;
        climbStartTime = Time.time;

        lastWall = frontWallHit.transform;
        lastWallNormal = frontWallHit.normal;

        // Walker abschalten, ab jetzt steuert dieses Script den Mover
        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;

        /// idea - camera fov change
    }

    private void ClimbingMovement()
    {
        mover.CheckForGround();
        mover.SetExtendSensorRange(false); // sonst zieht die Boden-Korrektur den Spieler wieder nach unten

        // Direkt nach dem Start kräftiger an die Wand ziehen, damit man auch aus kleinem Abstand Kontakt bekommt
        float stickSpeed = (Time.time - climbStartTime) < attachTime
            ? Mathf.Max(wallStickSpeed, attachStickSpeed)
            : wallStickSpeed;

        Vector3 velocity = tr.up * climbSpeed - frontWallHit.normal * stickSpeed;
        mover.SetVelocity(velocity);

        /// idea - sound effect
    }

    private void StopClimbing()
    {
        if (!climbing) return;
        climbing = false;
        assistClimb = false;

        walker.enabled = true;
        if (turnScript != null) turnScript.enabled = true;

        // Veraltete Lauf-Geschwindigkeit (in die Wand) darf der Walker nicht als Momentum übernehmen
        ResetWalkerMovementVelocity();

        // Optional kleiner Hüpfer nach oben beim Ende (hilft über Kanten); am Boden nicht
        Vector3 exitMomentum = mover.IsGrounded() ? Vector3.zero : tr.up * climbSpeed * exitUpwardMomentum;
        walker.SetMomentum(exitMomentum);

        /// idea - particle effect
        /// idea - sound effect
    }

    private void ClimbJump()
    {
        exitingWall = true;
        exitWallTimer = exitWallTime;

        if (climbing) StopClimbing();

        // Horizontales Momentum bleibt erhalten, vertikales wird ersetzt (wie rb.velocity.y = 0 im Original)
        Vector3 horizontalMomentum = Vector3.ProjectOnPlane(walker.GetMomentum(), tr.up);
        Vector3 forceToApply = tr.up * climbJumpUpForce + frontWallHit.normal * climbJumpBackForce;
        walker.SetMomentum(horizontalMomentum + forceToApply);

        climbJumpsLeft--;
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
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