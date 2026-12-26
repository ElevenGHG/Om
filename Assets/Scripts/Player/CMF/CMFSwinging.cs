using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Schwingen am Seil für das CMF-Paket (umgebaute Version von SwingingDone, ohne SpringJoint/Rigidbody-Kräfte).
///
/// - Maustaste links gedrückt halten: Seil an den anvisierten Punkt, Spieler schwingt wie ein Pendel
/// - Loslassen: Spieler fliegt mit seinem Schwung weiter
/// - ODM-Gear: A/D = seitlich schieben, W = nach vorne schieben,
///   Leertaste = Seil verkürzen und zum Punkt ziehen, S = Seil verlängern
/// - Zielvorschau (predictionPoint) zeigt, wohin das Seil geht
/// - Unterbricht Slide, Klettern, Dash und den Greifhaken (CMFGrappling)
///
/// Während des Schwingens wird der AdvancedWalkerController deaktiviert; dieses Script simuliert
/// Schwerkraft und Seil selbst und steuert den Mover. Alle Kraft-Werte sind Beschleunigungen in m/s².
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFSwinging : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Seil-Darstellung. Nicht dasselbe LineRenderer-Objekt wie beim Greifhaken benutzen")]
    public LineRenderer lr;
    [Tooltip("Startpunkt des Seils (z. B. Hand/Waffe). Leer = Körpermitte")]
    public Transform gunTip;
    [Tooltip("Kamera für Zielrichtung und Schub-Richtung. Leer = Camera.main, sonst Kamera-Referenz des Walkers")]
    public Transform cam;
    [Tooltip("Layer, an denen man schwingen kann (Spieler-Layer NICHT einschließen)")]
    public LayerMask whatIsGrappleable;

    [Header("Swinging")]
    [Tooltip("Reichweite ab Kamera. In 3rd Person den Abstand der Kamera zum Spieler dazurechnen")]
    public float maxSwingDistance = 25f;
    [Tooltip("Höhe der Körpermitte über den Füßen (Ansatzpunkt des Seils)")]
    public float bodyCenterHeight = 1f;
    [Tooltip("Seillänge beim Start im Verhältnis zur Entfernung (0.8 = Seil zieht dich ein Stück zum Punkt)")]
    [Range(0.3f, 1f)] public float ropeLengthFactor = 0.8f;
    public float minRopeLength = 2f;
    [Tooltip("Schwerkraft-Faktor beim Schwingen (1 = wie normal)")]
    public float gravityScale = 0.8f;
    [Tooltip("Luftwiderstand pro Sekunde")]
    public float drag = 0.05f;
    public float maxSwingSpeed = 35f;
    [Tooltip("Wie viel vom Schwung nach dem Loslassen als Momentum an den Walker übergeben wird (0-1)")]
    [Range(0f, 1f)] public float exitMomentumFactor = 1f;

    [Header("OdmGear")]
    [Tooltip("Schub nach vorne/zur Seite (m/s²)")]
    public float horizontalThrustForce = 12f;
    [Tooltip("Zug zum Seilpunkt beim Verkürzen (m/s²)")]
    public float forwardThrustForce = 25f;
    [Tooltip("Seil verlängern (S), m/s")]
    public float extendCableSpeed = 8f;
    [Tooltip("Seil verkürzen, m/s")]
    public float shortenCableSpeed = 8f;
    public KeyCode shortenKey = KeyCode.Space;

    [Header("Seil-Physik")]
    [Tooltip("Wie schnell der Spieler zurück auf die Seillänge gezogen wird")]
    public float ropeStiffness = 8f;
    public float maxCorrectionSpeed = 20f;
    [Tooltip("Ab dieser Abweichung (m/s) zwischen gesetzter und tatsächlicher Bewegung gilt es als Kollision")]
    public float collisionThreshold = 2f;

    [Header("Prediction")]
    public RaycastHit predictionHit;
    public float predictionSphereCastRadius = 2f;
    [Tooltip("Optional: Marker, der am anvisierten Punkt angezeigt wird")]
    public Transform predictionPoint;

    [Header("Input")]
    public KeyCode swingKey = KeyCode.Mouse0;

    [Header("Visuals")]
    [Tooltip("Wie schnell sich das Modell in Schwungrichtung dreht (nur 3rd Person)")]
    public float modelTurnSpeed = 10f;

    // ------------------------------------------------------------------ Öffentlich
    public bool IsSwinging => swinging;
    public Vector3 SwingPoint => swingPoint;

    // ------------------------------------------------------------------ Intern
    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CharacterInput characterInput;
    private TurnTowardControllerVelocity turnScript;
    private Transform modelTransform;
    private CMFSlide slide;         // optional
    private CMFClimbing climbing;   // optional
    private CMFDashing dashing;     // optional
    private CMFGrappling grappling; // optional
    private CMFWallRun wallRun;     // optional

    private static readonly FieldInfo SavedMovementVelocityField = typeof(AdvancedWalkerController)
        .GetField("savedMovementVelocity", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private bool swinging;
    private bool swingPressed;
    private bool swingReleased;
    private bool hasPrediction;

    private Vector3 swingPoint;
    private CMFPlatformAnchor swingAnchor; // hält den Seilpunkt am getroffenen Objekt (bewegte Plattformen)
    private float ropeLength;
    private Vector3 velocity;
    private Vector3 lastSetVelocity;
    private int stepsInSwing;

    private Vector3 trackedPosition;
    private Vector3 trackedVelocity;
    private Vector3 currentGrapplePosition;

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
        dashing = GetComponent<CMFDashing>();
        grappling = GetComponent<CMFGrappling>();
        wallRun = GetComponent<CMFWallRun>();

        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        if (cam == null) cam = walker.cameraTransform;

        if (lr != null) lr.positionCount = 0;

        trackedPosition = tr.position;
    }

    // ------------------------------------------------------------------ Update: Input, Vorschau, Modell
    private void Update()
    {
        if (Input.GetKeyDown(swingKey)) swingPressed = true;   // wird im nächsten FixedUpdate verarbeitet
        if (Input.GetKeyUp(swingKey)) swingReleased = true;

        CheckForSwingPoints();

        if (swinging && modelTransform != null)
        {
            Vector3 flat = Vector3.ProjectOnPlane(velocity, tr.up);
            if (flat.sqrMagnitude < 1f) flat = Vector3.ProjectOnPlane(swingPoint - tr.position, tr.up);

            if (flat.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(flat, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }
    }

    private void LateUpdate()
    {
        DrawRope();
    }

    private void CheckForSwingPoints()
    {
        if (swinging || cam == null)
        {
            if (predictionPoint != null) predictionPoint.gameObject.SetActive(false);
            return;
        }

        RaycastHit rayHit;
        bool directHit = Physics.Raycast(cam.position, cam.forward, out rayHit, maxSwingDistance,
            whatIsGrappleable, QueryTriggerInteraction.Ignore);

        RaycastHit sphereHit = default;
        bool predictedHit = false;
        if (!directHit)
        {
            predictedHit = Physics.SphereCast(cam.position, predictionSphereCastRadius, cam.forward, out sphereHit,
                maxSwingDistance, whatIsGrappleable, QueryTriggerInteraction.Ignore);
        }

        hasPrediction = directHit || predictedHit;
        predictionHit = directHit ? rayHit : sphereHit;

        if (predictionPoint != null)
        {
            predictionPoint.gameObject.SetActive(hasPrediction);
            if (hasPrediction) predictionPoint.position = predictionHit.point;
        }
    }

    // ------------------------------------------------------------------ FixedUpdate
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Tatsächliche Geschwindigkeit aus der Positionsänderung (unabhängig davon, welches Script gerade bewegt)
        trackedVelocity = (tr.position - trackedPosition) / dt;
        trackedPosition = tr.position;

        if (swingPressed)
        {
            swingPressed = false;
            if (!swinging) StartSwing();
        }

        if (swingReleased)
        {
            swingReleased = false;
            if (swinging) StopSwing();
        }

        if (swinging) SwingStep(dt);
    }

    private void StartSwing()
    {
        if (!hasPrediction) return;

        // Andere Fähigkeiten, die den Walker übernommen haben, werden unterbrochen
        if (slide != null && slide.IsSliding) slide.CancelSlide();
        if (climbing != null && climbing.IsClimbing) climbing.CancelClimb();
        if (dashing != null && dashing.IsDashing) dashing.CancelDash();
        if (grappling != null && grappling.IsGrappling()) grappling.StopGrapple();
        if (wallRun != null && wallRun.IsWallRunning) wallRun.CancelWallRun();

        if (!walker.enabled) return; // ein unbekanntes Script hat die Kontrolle

        swinging = true;
        swingPoint = predictionHit.point;
        swingAnchor = CMFPlatformAnchor.Create(predictionHit.collider, predictionHit.point);
        velocity = trackedVelocity; // bisherigen Schwung mitnehmen

        float distanceFromPoint = Vector3.Distance(tr.position + tr.up * bodyCenterHeight, swingPoint);
        ropeLength = Mathf.Max(minRopeLength, distanceFromPoint * ropeLengthFactor);

        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;

        lastSetVelocity = velocity;
        stepsInSwing = 0;

        if (lr != null)
        {
            lr.positionCount = 2;
            lr.enabled = true;
        }
        currentGrapplePosition = GetRopeStart();
    }

    private void SwingStep(float dt)
    {
        mover.CheckForGround();
        bool grounded = mover.IsGrounded();

        // Seilpunkt folgt dem Objekt, an dem das Seil hängt (bewegte oder drehende Plattform)
        Vector3 newSwingPoint = swingAnchor.WorldPoint;
        Vector3 anchorVelocity = (newSwingPoint - swingPoint) / dt;
        swingPoint = newSwingPoint;

        // Kollision (Wand, Decke): tatsächliche Bewegung weicht stark von der gesetzten ab
        if (stepsInSwing > 1 && (trackedVelocity - lastSetVelocity).magnitude > collisionThreshold)
            velocity = trackedVelocity;

        Vector3 up = tr.up;
        Vector3 center = tr.position + up * bodyCenterHeight;

        // Schwerkraft
        velocity -= up * walker.gravity * gravityScale * dt;

        // ODM-Gear: A/D seitlich, W vorwärts (kamerarelativ)
        float h = characterInput != null ? characterInput.GetHorizontalMovementInput() : Input.GetAxisRaw("Horizontal");
        float v = characterInput != null ? characterInput.GetVerticalMovementInput() : Input.GetAxisRaw("Vertical");

        if (cam != null)
        {
            Vector3 right = Vector3.ProjectOnPlane(cam.right, up).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(cam.forward, up).normalized;

            Vector3 thrust = right * h + forward * Mathf.Max(0f, v);
            if (thrust.sqrMagnitude > 1f) thrust.Normalize();
            velocity += thrust * horizontalThrustForce * dt;
        }

        Vector3 toPoint = swingPoint - center;
        float distance = toPoint.magnitude;
        Vector3 dirToPoint = toPoint / Mathf.Max(distance, 0.001f);

        if (Input.GetKey(shortenKey))
        {
            // Seil verkürzen und zum Punkt ziehen
            velocity += dirToPoint * forwardThrustForce * dt;
            ropeLength = Mathf.Max(minRopeLength, Mathf.Min(ropeLength, distance) - shortenCableSpeed * dt);
        }
        else if (v < -0.5f)
        {
            // Seil verlängern
            ropeLength = Mathf.Min(maxSwingDistance, ropeLength + extendCableSpeed * dt);
        }

        velocity *= Mathf.Max(0f, 1f - drag * dt);

        // Seil: keine Bewegung nach außen, überstrecktes Seil zieht zurück
        Vector3 correction = Vector3.zero;
        if (distance > ropeLength)
        {
            Vector3 radial = -dirToPoint; // vom Ankerpunkt zum Spieler
            // Nur die Bewegung RELATIV zum Anker zählt (der Anker kann sich mit der Plattform bewegen)
            float outward = Vector3.Dot(velocity - anchorVelocity, radial);
            if (outward > 0f) velocity -= radial * outward;

            float correctionSpeed = Mathf.Min((distance - ropeLength) * ropeStiffness, maxCorrectionSpeed);
            correction = -radial * correctionSpeed;
        }

        // Am Boden nicht in den Boden drücken
        float downward = Vector3.Dot(velocity, up);
        if (grounded && downward < 0f) velocity -= up * downward;

        velocity = Vector3.ClampMagnitude(velocity, maxSwingSpeed);

        Vector3 setVelocity = velocity + correction;
        mover.SetExtendSensorRange(false);
        mover.SetVelocity(setVelocity);

        lastSetVelocity = setVelocity;
        stepsInSwing++;
    }

    /// <summary>Beendet das Schwingen sofort (auch von außen aufrufbar). Der Schwung bleibt erhalten.</summary>
    public void StopSwing()
    {
        if (!swinging) return;
        swinging = false;

        walker.enabled = true;
        if (turnScript != null) turnScript.enabled = true;

        // Veraltete Lauf-Geschwindigkeit darf der Walker nicht zusätzlich als Momentum übernehmen
        ResetWalkerMovementVelocity();
        walker.SetMomentum(velocity * exitMomentumFactor);

        if (lr != null) lr.positionCount = 0;
    }

    // ------------------------------------------------------------------ Seil
    private void DrawRope()
    {
        // Nicht schwingen = kein Seil
        if (!swinging || lr == null) return;

        currentGrapplePosition = Vector3.Lerp(currentGrapplePosition, swingAnchor.WorldPoint, Time.deltaTime * 8f);

        lr.SetPosition(0, GetRopeStart());
        lr.SetPosition(1, currentGrapplePosition);
    }

    private Vector3 GetRopeStart()
    {
        return gunTip != null ? gunTip.position : tr.position + tr.up * bodyCenterHeight;
    }

    private void ResetWalkerMovementVelocity()
    {
        if (SavedMovementVelocityField != null)
            SavedMovementVelocityField.SetValue(walker, Vector3.zero);
    }
}