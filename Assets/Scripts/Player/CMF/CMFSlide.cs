using System;
using UnityEngine;
using CMF;

/// <summary>
/// Slide-Fähigkeit für das CMF-Paket (Character Movement Fundamentals).
///
/// - Nur beim Sprinten: Strg (Standard: LeftControl) + gehaltene Sprint-Taste des Walkers
/// - In jede Richtung (WASD, kamerarelativ)
/// - Auf schrägen Flächen bergab: Speed baut sich auf, Slide kann beliebig lang dauern
/// - Auf ebenem Boden: maximale Slide-Distanz (bremst gleichmäßig und stoppt spätestens dort)
/// - Strg in der Luft wird vorgemerkt, der Slide startet bei der Landung
/// - Collider + Modell werden kleiner (Höhe wird von CMFCrouch verwaltet)
///
/// Während des Slides wird der AdvancedWalkerController deaktiviert und dieses Script
/// übernimmt die Bewegung (über den Mover). Beim Ende wird der Speed als Momentum zurückgegeben.
/// </summary>
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
[RequireComponent(typeof(CMFCrouch))]
public class CMFSlide : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private KeyCode slideKey = KeyCode.LeftControl;
    [Tooltip("An: Slide endet beim Loslassen der Taste. Aus: Taste nur antippen.")]
    [SerializeField] private bool endOnKeyRelease = false;
    [Tooltip("Kamera für kamerarelative Richtung. Leer = Kamera-Referenz des Walkers, sonst Camera.main")]
    [SerializeField] private Transform cameraTransform;
    [Tooltip("Zeit, in der ein zu früh gedrückter Slide-Input gemerkt wird (z. B. kurz vor der Landung)")]
    [SerializeField] private float inputBuffer = 0.15f;
    [Tooltip("Wie lange ein in der Luft gedrückter Slide-Input vorgemerkt bleibt (Slide startet bei der Landung)")]
    [SerializeField] private float airInputBuffer = 1.5f;
    [SerializeField] private float cooldown = 0.4f;

    [Header("Sprint-Bedingung")]
    [Tooltip("An: Slide nur möglich, wenn die Sprint-Taste des Walkers gedrückt ist")]
    [SerializeField] private bool requireSprint = true;
    [Tooltip("An: Auch ohne gedrückte Sprint-Taste erlaubt, wenn du schneller als Gehtempo bist (z. B. Schwung nach Rampe/Sprung)")]
    [SerializeField] private bool momentumCountsAsSprint = true;

    [Header("Geschwindigkeit")]
    [Tooltip("Start-Speed des Slides (m/s). Läufst du schneller, wird dein aktueller Speed genommen.")]
    [SerializeField] private float startSpeed = 11f;
    [Tooltip("Unterhalb dieses Speeds endet der Slide")]
    [SerializeField] private float minSlideSpeed = 2.5f;
    [SerializeField] private float maxSlideSpeed = 24f;

    [Header("Ebener Boden")]
    [Tooltip("Maximale Slide-Distanz auf ebenem Boden (m)")]
    [SerializeField] private float maxFlatDistance = 8f;

    [Header("Schräge Flächen")]
    [Tooltip("Ab diesem Neigungswinkel gilt der Boden als Schräge")]
    [SerializeField] private float minSlopeAngle = 5f;
    [Tooltip("Verstärkt die Hangabtriebskraft (1 = physikalisch)")]
    [SerializeField] private float slopeAcceleration = 1.5f;
    [Tooltip("Reibung auf Schrägen (m/s²) - bestimmt zusammen mit maxSlideSpeed den Top-Speed")]
    [SerializeField] private float slopeFriction = 1f;
    [Tooltip("Wie stark der Slide Richtung Gefälle gezogen wird (Grad/s bei 90° Neigung)")]
    [SerializeField] private float slopeSteering = 120f;
    [Tooltip("An: Auf Schrägen wird die Distanz für ebenen Boden zurückgesetzt")]
    [SerializeField] private bool refillDistanceOnSlope = true;

    [Header("Steuerung")]
    [Tooltip("Wie schnell man mit WASD die Slide-Richtung korrigieren kann (Grad/s). 0 = gar nicht")]
    [SerializeField] private float steerSpeed = 40f;
    [Tooltip("Wie viel vom Slide-Speed nach dem Slide an den Walker-Controller übergeben wird")]
    [SerializeField, Range(0f, 1f)] private float exitMomentumFactor = 1f;
    [Tooltip("Kurze Zeit ohne Bodenkontakt, die der Slide übersteht (Bodenwellen)")]
    [SerializeField] private float airGraceTime = 0.12f;

    [Header("Visuals")]
    [Tooltip("Wie schnell das Modell in Slide-Richtung dreht (Modell wird in CMFCrouch eingetragen)")]
    [SerializeField] private float modelTurnSpeed = 15f;

    [Header("Animator (optional)")]
    [SerializeField] private Animator animator;
    [SerializeField] private string slideBoolName = "IsSliding";

    // ------------------------------------------------------------------ Öffentlich
    public bool IsSliding => state == State.Sliding;
    /// <summary>Strg wurde gedrückt und der Slide wird (bei Sprint) gleich starten bzw. bei der Landung starten.</summary>
    public bool IsSlidePending => state == State.Idle && bufferTimer > 0f
                                  && IsSprintingForSlide(GetEntryHorizontalVelocity().magnitude);
    public float CurrentSpeed => speed;
    public float RemainingFlatDistance => Mathf.Max(0f, maxFlatDistance - flatDistance);
    public event Action OnSlideStart;
    public event Action OnSlideEnd;

    /// <summary>Bricht einen laufenden Slide sofort ab (z. B. für den Dash).</summary>
    public void CancelSlide()
    {
        if (state == State.Sliding) EndSlide();
    }

    /// <summary>
    /// Vom Plattform-System aufgerufen, wenn eine drehende Plattform den Spieler mitdreht:
    /// Die Slide-Richtung dreht mit, damit sie relativ zur Kamera gleich bleibt.
    /// </summary>
    public void ApplyCarriedRotation(Quaternion rotation)
    {
        if (state == State.Sliding) slideDir = rotation * slideDir;
    }

    // ------------------------------------------------------------------ Intern
    private enum State { Idle, Sliding }

    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CharacterInput characterInput;
    private TurnTowardControllerVelocity turnScript;
    private CMFCrouch crouch;
    private CMFPlatformRider platformRider; // optional
    private Transform modelTransform;

    private State state = State.Idle;
    private float bufferTimer;
    private float cooldownTimer;
    private Vector3 airHorizontalVelocity;
    private float airMemoryTimer;
    private bool stopRequested;
    private bool prevJumpPressed;

    private Vector3 slideDir;
    private Vector3 lastVelocity;
    private Vector3 airVelocity;
    private Vector3 lastPosition;
    private float speed;
    private float flatDistance;
    private float airTime;
    private float blockedTimer;
    private int stepsInSlide;

    private int slideHash;
    private bool hasSlideParam;

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        characterInput = GetComponent<CharacterInput>();
        turnScript = GetComponentInChildren<TurnTowardControllerVelocity>();
        crouch = GetComponent<CMFCrouch>();
        platformRider = GetComponent<CMFPlatformRider>();
        modelTransform = crouch.ModelTransform;

        // Gleiche Kamera-Referenz wie der Walker nutzen, damit die Richtung identisch ist
        if (cameraTransform == null) cameraTransform = walker.cameraTransform;
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        if (animator != null)
        {
            slideHash = Animator.StringToHash(slideBoolName);
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.nameHash == slideHash && p.type == AnimatorControllerParameterType.Bool)
                    hasSlideParam = true;
        }
    }

    // ------------------------------------------------------------------ Update: Input + Modell-Drehung
    private void Update()
    {
        if (Input.GetKeyDown(slideKey))
            bufferTimer = mover.IsGrounded() ? inputBuffer : airInputBuffer;

        if (state == State.Sliding && endOnKeyRelease && !Input.GetKey(slideKey))
            stopRequested = true;

        if (state == State.Sliding && modelTransform != null)
        {
            Vector3 flat = Vector3.ProjectOnPlane(slideDir, tr.up);
            if (flat.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(flat, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }
    }

    // ------------------------------------------------------------------ FixedUpdate: Physik
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        cooldownTimer -= dt;
        bufferTimer -= dt;

        if (state == State.Sliding)
        {
            SlideStep(dt);
            return;
        }

        // Horizontalen Speed aus der Luft merken, damit er bei der Landung noch zur Verfügung steht
        if (!mover.IsGrounded())
        {
            airHorizontalVelocity = Vector3.ProjectOnPlane(walker.GetVelocity(), tr.up);
            airMemoryTimer = 0.2f;
        }
        else
        {
            airMemoryTimer -= dt;
        }

        if (bufferTimer > 0f && cooldownTimer <= 0f)
        {
            if (TryGetStartDirection(out Vector3 dir, out float entrySpeed))
            {
                StartSlide(dir, entrySpeed);
                SlideStep(dt);
                return;
            }

            // Gelandet, aber kein Slide möglich (z. B. nicht gesprintet): Vormerkung nicht ewig behalten
            if (mover.IsGrounded())
                bufferTimer = Mathf.Min(bufferTimer, inputBuffer);
        }
    }

    /// <summary>Horizontale Geschwindigkeit beim Start (inkl. gemerktem Luft-Speed, da der Walker bei der Landung sofort dämpft).</summary>
    private Vector3 GetEntryHorizontalVelocity()
    {
        Vector3 v = Vector3.ProjectOnPlane(walker.GetVelocity(), tr.up);
        if (airMemoryTimer > 0f && airHorizontalVelocity.sqrMagnitude > v.sqrMagnitude)
            v = airHorizontalVelocity;
        return v;
    }

    private bool IsSprintingForSlide(float horizontalSpeed)
    {
        if (!requireSprint) return true;
        if (Input.GetKey(walker.sprintKey)) return true;
        return momentumCountsAsSprint && horizontalSpeed > walker.movementSpeed + 0.5f;
    }

    private bool TryGetStartDirection(out Vector3 dir, out float entrySpeed)
    {
        dir = Vector3.zero;
        entrySpeed = 0f;

        if (!mover.IsGrounded()) return false;
        if (!walker.enabled) return false; // Walker ist von einem anderen Script übernommen (z. B. Klettern)

        Vector3 normal = mover.GetGroundNormal();
        Vector3 horizontalVelocity = GetEntryHorizontalVelocity();
        entrySpeed = horizontalVelocity.magnitude;

        if (!IsSprintingForSlide(entrySpeed)) return false;

        Vector3 input = GetWorldInput();
        if (input.sqrMagnitude > 0.01f) dir = input.normalized;            // Richtung der WASD-Eingabe
        else if (entrySpeed > 1f) dir = horizontalVelocity.normalized;      // sonst aktuelle Laufrichtung
        else return false;                                                  // Stillstand ohne Input: kein Slide

        dir = Vector3.ProjectOnPlane(dir, normal).normalized;
        return dir.sqrMagnitude > 0.001f;
    }

    private void StartSlide(Vector3 dir, float entrySpeed)
    {
        state = State.Sliding;
        slideDir = dir;
        speed = Mathf.Min(maxSlideSpeed, Mathf.Max(startSpeed, entrySpeed));
        flatDistance = 0f;
        airTime = 0f;
        airVelocity = Vector3.zero;
        blockedTimer = 0f;
        stepsInSlide = 0;
        stopRequested = false;
        bufferTimer = 0f;
        lastPosition = tr.position;
        lastVelocity = slideDir * speed;
        prevJumpPressed = characterInput != null && characterInput.IsJumpKeyPressed();

        walker.enabled = false;
        if (turnScript != null) turnScript.enabled = false;

        crouch.SetSlideLowered(true);
        if (hasSlideParam) animator.SetBool(slideHash, true);

        OnSlideStart?.Invoke();
    }

    private void SlideStep(float dt)
    {
        // Springen bricht den Slide ab (der Walker springt danach normal)
        bool jumpPressed = characterInput != null && characterInput.IsJumpKeyPressed();
        bool jumpDown = jumpPressed && !prevJumpPressed;
        prevJumpPressed = jumpPressed;
        if (stopRequested || jumpDown)
        {
            EndSlide();
            return;
        }

        mover.CheckForGround();

        if (mover.IsGrounded())
        {
            airTime = 0f;
            airVelocity = Vector3.zero;

            Vector3 normal = mover.GetGroundNormal();
            float angle = Vector3.Angle(normal, tr.up);
            bool onSlope = angle >= minSlopeAngle;

            // Richtung immer in die Bodenebene legen -> folgt Rampen und Hängen
            slideDir = Vector3.ProjectOnPlane(slideDir, normal).normalized;

            // Leichte Lenkung mit WASD
            Vector3 input = GetWorldInput();
            if (steerSpeed > 0f && input.sqrMagnitude > 0.01f)
            {
                Vector3 target = Vector3.ProjectOnPlane(input, normal);
                if (target.sqrMagnitude > 0.001f)
                    slideDir = Vector3.RotateTowards(slideDir, target.normalized, steerSpeed * Mathf.Deg2Rad * dt, 0f);
            }

            if (onSlope)
            {
                Vector3 downhill = Vector3.ProjectOnPlane(-tr.up, normal).normalized;
                float sin = Mathf.Sin(angle * Mathf.Deg2Rad);
                float along = Vector3.Dot(slideDir, downhill); // +1 bergab, -1 bergauf

                // Hangabtrieb: bergab schneller, bergauf langsamer
                speed += Physics.gravity.magnitude * sin * slopeAcceleration * along * dt;
                speed -= slopeFriction * dt;

                // Slide wird zum Gefälle hin gekrümmt
                if (along > -0.99f)
                    slideDir = Vector3.RotateTowards(slideDir, downhill, slopeSteering * Mathf.Deg2Rad * sin * dt, 0f);

                if (refillDistanceOnSlope) flatDistance = 0f;
            }
            else
            {
                // Konstante Bremsung, die genau bei maxFlatDistance zum Stillstand führt
                float remaining = Mathf.Max(maxFlatDistance - flatDistance, 0.25f);
                speed -= (speed * speed) / (2f * remaining) * dt;
                flatDistance += speed * dt;
            }

            slideDir = Vector3.ProjectOnPlane(slideDir, normal).normalized;
            speed = Mathf.Min(speed, maxSlideSpeed);

            if (speed <= minSlideSpeed || flatDistance >= maxFlatDistance)
            {
                EndSlide();
                return;
            }
        }
        else
        {
            // Kurz ohne Boden (Bodenwelle): mit Schwerkraft weitergleiten, sonst Slide beenden
            airTime += dt;
            if (airTime > airGraceTime)
            {
                EndSlide();
                return;
            }
            airVelocity += Physics.gravity * dt;
        }

        // Wand / Hindernis getroffen? Dann tatsächlich zurückgelegte Strecke mit Soll vergleichen
        if (stepsInSlide > 1)
        {
            // Bewegung der Plattform abziehen, sonst würde eine gegenläufige Plattform wie eine Wand wirken
            Vector3 platformDelta = platformRider != null ? platformRider.PlatformVelocity * dt : Vector3.zero;
            float movedAlong = Vector3.Dot(tr.position - lastPosition - platformDelta, slideDir) / dt;
            if (movedAlong < speed * 0.35f) blockedTimer += dt;
            else blockedTimer = 0f;

            if (blockedTimer > 0.12f)
            {
                speed = 0f;
                lastVelocity = Vector3.zero;
                EndSlide();
                return;
            }
        }
        lastPosition = tr.position;
        stepsInSlide++;

        lastVelocity = slideDir * speed + airVelocity;
        mover.SetVelocity(lastVelocity);
    }

    private void EndSlide()
    {
        state = State.Idle;
        cooldownTimer = cooldown;
        stopRequested = false;

        walker.enabled = true;
        walker.AddMomentum(lastVelocity * exitMomentumFactor);
        if (turnScript != null) turnScript.enabled = true;

        // Aufstehen bzw. Übergang ins Hocken übernimmt CMFCrouch (inkl. Platz-Check über dem Kopf)
        crouch.SetSlideLowered(false);
        if (hasSlideParam) animator.SetBool(slideHash, false);

        OnSlideEnd?.Invoke();
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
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