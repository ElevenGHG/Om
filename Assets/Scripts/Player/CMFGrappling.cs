using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Greifhaken für das CMF-Paket (umgebaute Version des Rigidbody-Grappling-Scripts).
///
/// - Taste (Standard: Maustaste rechts): Zielpunkt aus der Kamera-Blickrichtung
/// - Kurze Verzögerung (grappleDelayTime), in der der Spieler festgehalten wird
/// - Danach fliegt der Spieler auf einer berechneten Flugbahn zum Zielpunkt
///   (höchster Punkt = Zielpunkt + overshootYAxis)
/// - Zielpunkt an einer Wand: Sobald der Spieler an der Wand ankommt, geht er automatisch
///   ins Klettern (CMFClimbing) über, statt an der Wand herunterzufallen
/// - Unterbricht einen laufenden Slide (CMFSlide), das Klettern (CMFClimbing) und den Dash (CMFDashing)
///
/// Während Verzögerung und Flug wird der AdvancedWalkerController deaktiviert und dieses Script
/// steuert den Mover direkt. Nach dem Flug bekommt der Walker das Momentum zurück.
/// Ergänzt: freeze (Verzögerung), JumpToPosition und CalculateJumpVelocity (früher in PlayerMovementGrappling).
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFGrappling : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Kamera für die Zielrichtung. Leer = Camera.main, sonst Kamera-Referenz des Walkers")]
    public Transform cam;
    [Tooltip("Startpunkt des Seils (z. B. Hand/Waffe). Leer = Körpermitte")]
    public Transform gunTip;
    [Tooltip("Layer, an denen man sich festhaken kann (Spieler-Layer NICHT einschließen)")]
    public LayerMask whatIsGrappleable;
    [Tooltip("Optional: Seil-Darstellung")]
    public LineRenderer lr;

    [Header("Grappling")]
    [Tooltip("Reichweite ab Kamera. In 3rd Person den Abstand der Kamera zum Spieler dazurechnen")]
    public float maxGrappleDistance = 30f;
    public float grappleDelayTime = 0.25f;
    [Tooltip("Wie viele Meter über dem Zielpunkt der höchste Punkt der Flugbahn liegt")]
    public float overshootYAxis = 2f;
    [Tooltip("Höhe der Körpermitte über den Füßen (Start der Flugbahn)")]
    public float bodyCenterHeight = 1f;
    [Tooltip("Wie viel vom Flug-Speed nach dem Flug als Momentum an den Walker übergeben wird (0-1)")]
    [Range(0f, 1f)] public float exitMomentumFactor = 1f;
    [Tooltip("Zusatzzeit nach der berechneten Flugzeit, bis der Flug abgebrochen wird")]
    public float flightTimeoutExtra = 1f;

    [Header("Wand-Griff")]
    [Tooltip("An: Kommt der Spieler an einer Wand an, geht er automatisch ins Klettern über (CMFClimbing nötig)")]
    public bool wallClimbAssist = true;
    [Tooltip("Ab dieser waagrechten Entfernung zum Zielpunkt gilt der Spieler als an der Wand angekommen (Collider-Radius + ca. 0.25)")]
    public float wallArriveDistance = 0.75f;
    [Tooltip("Maximaler Höhenunterschied zum Zielpunkt, damit die Ankunft zählt")]
    public float wallArriveHeight = 1.5f;
    [Tooltip("Bei Wand-Zielen wird die Flugbahn so viel tiefer gelegt, damit die Brust die Wand trifft statt darüber zu schweben")]
    public float wallTargetLowering = 0.4f;

    [Header("Cooldown")]
    public float grapplingCd = 1f;

    [Header("Input")]
    public KeyCode grappleKey = KeyCode.Mouse1;

    [Header("Visuals")]
    [Tooltip("Wie schnell sich das Modell zum Zielpunkt dreht (nur 3rd Person)")]
    public float modelTurnSpeed = 15f;

    // ------------------------------------------------------------------ Intern
    private enum State { Idle, Delay, Flying }

    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private TurnTowardControllerVelocity turnScript;
    private Transform modelTransform;
    private CMFSlide slide;         // optional
    private CMFClimbing climbing;   // optional
    private CMFDashing dashing;     // optional
    private CMFSwinging swinging;   // optional
    private CMFWallRun wallRun;     // optional

    private static readonly FieldInfo SavedMovementVelocityField = typeof(AdvancedWalkerController)
        .GetField("savedMovementVelocity", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private State state = State.Idle;
    private bool grappling;
    private bool grapplePressed;
    private bool grappleHit;
    private bool grappleIsWall;
    private Vector3 grapplePoint;

    private float grapplingCdTimer;
    private float delayTimer;

    private Vector3 launchVelocity;
    private Vector3 lastVelocity;
    private Vector3 lastPosition;
    private float flightDuration;
    private float flightTime;
    private float blockedTimer;
    private int stepsInFlight;

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        turnScript = GetComponentInChildren<TurnTowardControllerVelocity>();
        modelTransform = turnScript != null ? turnScript.transform : null;
        slide = GetComponent<CMFSlide>();
        climbing = GetComponent<CMFClimbing>();
        dashing = GetComponent<CMFDashing>();
        swinging = GetComponent<CMFSwinging>();
        wallRun = GetComponent<CMFWallRun>();

        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        if (cam == null) cam = walker.cameraTransform;

        if (lr != null)
        {
            lr.positionCount = 2;
            lr.enabled = false;
        }
    }

    // ------------------------------------------------------------------ Update: Input + Modell
    private void Update()
    {
        if (Input.GetKeyDown(grappleKey))
            grapplePressed = true; // wird im nächsten FixedUpdate verarbeitet

        if (state != State.Idle && modelTransform != null)
        {
            Vector3 toTarget = Vector3.ProjectOnPlane(grapplePoint - tr.position, tr.up);
            if (toTarget.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(toTarget, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }
    }

    private void LateUpdate()
    {
        if (lr == null) return;

        // Seil nur zeigen, solange wirklich gegrappelt wird (nicht mehr beim Klettern an der Wand)
        bool showRope = grappling && !(climbing != null && climbing.IsClimbing);

        if (showRope)
        {
            Vector3 start = gunTip != null ? gunTip.position : tr.position + tr.up * bodyCenterHeight;
            lr.enabled = true;
            lr.SetPosition(0, start);
            lr.SetPosition(1, grapplePoint);
        }
        else if (lr.enabled)
        {
            lr.enabled = false;
        }
    }

    // ------------------------------------------------------------------ FixedUpdate
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (grapplingCdTimer > 0f) grapplingCdTimer -= dt;

        if (state == State.Delay)
        {
            grapplePressed = false;
            DelayStep(dt);
            return;
        }

        if (state == State.Flying)
        {
            grapplePressed = false;
            FlightStep(dt);
            return;
        }

        if (grapplePressed)
        {
            grapplePressed = false;
            StartGrapple();
        }
    }

    private void StartGrapple()
    {
        if (grapplingCdTimer > 0f) return;

        // Andere Fähigkeiten, die den Walker übernommen haben, werden unterbrochen
        if (slide != null && slide.IsSliding) slide.CancelSlide();
        if (climbing != null && climbing.IsClimbing) climbing.CancelClimb();
        if (dashing != null && dashing.IsDashing) dashing.CancelDash();
        if (swinging != null && swinging.IsSwinging) swinging.StopSwing();
        if (wallRun != null && wallRun.IsWallRunning) wallRun.CancelWallRun();

        if (!walker.enabled) return; // ein unbekanntes Script hat die Kontrolle

        grappling = true;
        TakeOverWalker();

        // Zielpunkt bestimmen (wie im Original sofort beim Drücken)
        if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, maxGrappleDistance,
                whatIsGrappleable, QueryTriggerInteraction.Ignore))
        {
            grapplePoint = hit.point;
            grappleHit = true;
            // Steile Fläche = Wand (Boden/Decke sind flach)
            grappleIsWall = Mathf.Abs(Vector3.Dot(hit.normal, tr.up)) < 0.5f;
        }
        else
        {
            grapplePoint = cam.position + cam.forward * maxGrappleDistance;
            grappleHit = false;
            grappleIsWall = false;
        }

        // 'freeze': Spieler wird während der Verzögerung festgehalten
        state = State.Delay;
        delayTimer = grappleDelayTime;
        lastVelocity = Vector3.zero;
    }

    private void DelayStep(float dt)
    {
        delayTimer -= dt;

        mover.CheckForGround();
        mover.SetExtendSensorRange(mover.IsGrounded());
        mover.SetVelocity(Vector3.zero);

        if (delayTimer > 0f) return;

        if (grappleHit) ExecuteGrapple();
        else StopGrapple(); // nichts getroffen
    }

    private void ExecuteGrapple()
    {
        // Bei Wänden etwas tiefer zielen: So trifft die Brust die Wand, statt über die Kante zu schweben
        Vector3 target = grapplePoint;
        if (grappleIsWall) target -= tr.up * wallTargetLowering;

        Vector3 start = tr.position + tr.up * bodyCenterHeight;

        float grapplePointRelativeYPos = Vector3.Dot(target - start, tr.up);
        float highestPointOnArc = grapplePointRelativeYPos + overshootYAxis;

        if (grapplePointRelativeYPos < 0f) highestPointOnArc = overshootYAxis;

        JumpToPosition(target, highestPointOnArc);
    }

    /// <summary>Startet einen Flug zum Zielpunkt. trajectoryHeight = Höhe des höchsten Punkts über dem Startpunkt.</summary>
    public void JumpToPosition(Vector3 targetPosition, float trajectoryHeight)
    {
        if (state == State.Idle)
        {
            grappling = true;
            grapplePoint = targetPosition;
            grappleIsWall = false;
            TakeOverWalker();
        }

        Vector3 start = tr.position + tr.up * bodyCenterHeight;
        launchVelocity = CalculateJumpVelocity(start, targetPosition, trajectoryHeight, out flightDuration);

        state = State.Flying;
        flightTime = 0f;
        blockedTimer = 0f;
        stepsInFlight = 0;
        lastPosition = tr.position;
        lastVelocity = launchVelocity;
    }

    /// <summary>Startgeschwindigkeit, mit der man (unter der Walker-Schwerkraft) vom Start zum Ziel fliegt.</summary>
    public Vector3 CalculateJumpVelocity(Vector3 startPoint, Vector3 endPoint, float trajectoryHeight, out float totalFlightTime)
    {
        float g = Mathf.Max(0.01f, walker.gravity);
        Vector3 up = tr.up;

        Vector3 displacement = endPoint - startPoint;
        float displacementY = Vector3.Dot(displacement, up);
        Vector3 displacementXZ = Vector3.ProjectOnPlane(displacement, up);

        float height = Mathf.Max(0f, trajectoryHeight);

        float timeUp = Mathf.Sqrt(2f * height / g);
        float timeDown = Mathf.Sqrt(2f * Mathf.Max(0f, height - displacementY) / g);
        totalFlightTime = Mathf.Max(0.05f, timeUp + timeDown);

        Vector3 velocityY = up * Mathf.Sqrt(2f * g * height);
        Vector3 velocityXZ = displacementXZ / totalFlightTime;

        return velocityXZ + velocityY;
    }

    private void FlightStep(float dt)
    {
        flightTime += dt;
        if (flightTime > flightDuration + flightTimeoutExtra)
        {
            EndGrapple(true);
            return;
        }

        mover.CheckForGround();
        bool grounded = mover.IsGrounded();

        // Flugbahn: Startgeschwindigkeit minus Schwerkraft des Walkers
        Vector3 velocity = launchVelocity - tr.up * walker.gravity * flightTime;
        float upSpeed = Vector3.Dot(velocity, tr.up);

        // Gelandet?
        if (flightTime > 0.2f && grounded && upSpeed <= 0f)
        {
            lastVelocity = velocity;
            EndGrapple(false);
            return;
        }

        // An der Wand angekommen? Dann sofort ins Klettern übergehen (bevor man herunterfällt)
        if (grappleIsWall && flightTime > 0.1f && IsNearWallTarget() && TryFinishOnWall())
            return;

        mover.SetExtendSensorRange(false); // sonst zieht die Boden-Korrektur den Spieler nach unten

        // Hindernis getroffen (Wand, Decke)? Waagrecht und aufwärts getrennt prüfen,
        // denn an einer Wand rutscht man sonst weiter nach unten und es würde nie als blockiert erkannt
        if (stepsInFlight > 2)
        {
            Vector3 moveDelta = tr.position - lastPosition;

            float horizontalExpected = Vector3.ProjectOnPlane(velocity, tr.up).magnitude;
            float horizontalMoved = Vector3.ProjectOnPlane(moveDelta, tr.up).magnitude / dt;
            float upwardMoved = Mathf.Max(0f, Vector3.Dot(moveDelta, tr.up) / dt);

            bool blockedHorizontal = horizontalExpected > 2f && horizontalMoved < horizontalExpected * 0.3f;
            bool blockedUpward = upSpeed > 2f && upwardMoved < upSpeed * 0.3f;

            if (blockedHorizontal || blockedUpward) blockedTimer += dt;
            else blockedTimer = 0f;

            if (blockedTimer > 0.05f)
            {
                lastVelocity = Vector3.zero;
                EndGrapple(true); // an einer Wand: nahtlos ins Klettern übergehen
                return;
            }
        }
        lastPosition = tr.position;
        stepsInFlight++;

        lastVelocity = velocity;
        mover.SetVelocity(velocity);
    }

    private bool IsNearWallTarget()
    {
        Vector3 center = tr.position + tr.up * bodyCenterHeight;
        Vector3 toPoint = grapplePoint - center;

        float horizontal = Vector3.ProjectOnPlane(toPoint, tr.up).magnitude;
        float vertical = Mathf.Abs(Vector3.Dot(toPoint, tr.up));

        return horizontal <= wallArriveDistance && vertical <= wallArriveHeight;
    }

    private bool TryFinishOnWall()
    {
        if (!wallClimbAssist || climbing == null) return false;
        if (!climbing.TryAssistClimb(grapplePoint, whatIsGrappleable)) return false;

        lastVelocity = Vector3.zero;
        EndGrapple(false);
        return true;
    }

    /// <summary>Beendet den Greifhaken sofort (auch von außen aufrufbar).</summary>
    public void StopGrapple()
    {
        EndGrapple(false);
    }

    private void EndGrapple(bool tryWallClimb)
    {
        if (state == State.Idle) return;

        bool wasFlying = state == State.Flying;

        // Kletter-Hilfe prüfen, solange der Walker noch abgeschaltet ist
        bool climbAssisted = tryWallClimb && wasFlying && wallClimbAssist && climbing != null
                             && climbing.TryAssistClimb(grapplePoint, whatIsGrappleable);

        Vector3 exitMomentum = (wasFlying && !climbAssisted) ? lastVelocity * exitMomentumFactor : Vector3.zero;

        walker.enabled = true;
        if (turnScript != null) turnScript.enabled = true;

        // Veraltete Lauf-Geschwindigkeit darf der Walker nicht zusätzlich als Momentum übernehmen
        ResetWalkerMovementVelocity();
        walker.SetMomentum(exitMomentum);

        state = State.Idle;
        grappling = false;
        grapplingCdTimer = grapplingCd;

        if (lr != null) lr.enabled = false; // Seil sofort weg
    }

    public bool IsGrappling()
    {
        return grappling;
    }

    public Vector3 GetGrapplePoint()
    {
        return grapplePoint;
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
    private void TakeOverWalker()
    {
        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;
    }

    private void ResetWalkerMovementVelocity()
    {
        if (SavedMovementVelocityField != null)
            SavedMovementVelocityField.SetValue(walker, Vector3.zero);
    }
}