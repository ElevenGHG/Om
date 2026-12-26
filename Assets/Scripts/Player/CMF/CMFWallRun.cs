using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Wall Run für das CMF-Paket.
///
/// - In der Luft seitlich an einer Wand entlanglaufen (auch bei schrägem Anflug)
/// - Einstieg auch direkt aus Dash, Swing und Grapple: Fliegst du dort an einer Wand entlang,
///   wird die Fähigkeit unterbrochen und der Wall Run startet nahtlos
/// - Zeitlich begrenzt (maxWallRunTime), lädt sich am Boden oder an einer neuen Wand wieder auf
/// - Wall Jump: Sprungtaste während des Wall Runs springt von der Wand weg
/// - Meldet Wall Run und Wall Jump automatisch an CMFCameraFeedback (FOV, Neigung, Impuls)
///
/// Während des Wall Runs wird der AdvancedWalkerController deaktiviert und dieses Script steuert den Mover.
/// Slide und Klettern können nicht starten, solange der Wall Run läuft; Dash, Grapple und Swing
/// unterbrechen ihn über CancelWallRun.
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
    [Tooltip("Wie schnell man abgebremst wird, wenn man schneller als Wall-Run-Speed ankommt (m/s²)")]
    public float fastEntryDeceleration = 6f;
    public float maxWallRunTime = 1.8f;
    [Tooltip("Wie schnell man an der Wand langsam nach unten rutscht (m/s)")]
    public float sinkSpeed = 1f;
    [Tooltip("Wie schnell die vertikale Geschwindigkeit beim Andocken abgebaut wird (m/s²). Höher = man 'klebt' schneller an der Wand")]
    public float verticalDamping = 18f;
    [Tooltip("Maximale Aufwärts-Geschwindigkeit an der Wand (m/s)")]
    public float maxRiseSpeed = 4f;
    [Tooltip("Maximale Geschwindigkeit, mit der man zur Wand gezogen wird, wenn man Abstand hat (m/s)")]
    public float wallStickSpeed = 3f;
    [Tooltip("Wie schnell sich die Laufrichtung zur Wand-Richtung dreht (Grad/s). Höher = härteres Einrasten")]
    public float alignSpeed = 540f;
    [Tooltip("So lange (s) darf die Wand kurz fehlen (Ecken, Fugen), ohne dass der Wall Run endet")]
    public float wallLostGrace = 0.15f;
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

    [Header("Einstieg aus anderen Fähigkeiten")]
    [Tooltip("An: Aus Dash, Swing und Grapple direkt in den Wall Run wechseln, sobald eine Wand seitlich erreicht wird")]
    public bool enterFromAbilities = true;
    [Tooltip("An: Auch beim Einstieg aus Dash/Swing/Grapple muss eine Bewegungstaste gedrückt sein")]
    public bool inputRequiredFromAbilities = false;

    [Header("Detection")]
    [Tooltip("Höhe über den Füßen, von der aus nach Wänden gesucht wird (ca. Brusthöhe)")]
    public float castHeight = 1f;
    [Tooltip("Reichweite ab Mitte des Spielers - muss größer sein als der Collider-Radius (ca. +0.4)")]
    public float wallCheckDistance = 0.9f;
    public float sphereCastRadius = 0.2f;
    [Tooltip("Mindesthöhe über dem Boden, damit ein Wall Run startet (m)")]
    public float minHeightAboveGround = 0.8f;
    [Tooltip("Mindest-Geschwindigkeit (m/s) zum Starten eines Wall Runs")]
    public float minEntrySpeed = 5f;
    [Tooltip("Maximaler Betrag des Cosinus zwischen Laufrichtung und Wand-Normale. Kleiner = man muss paralleler zur Wand laufen (0.75 = bis ca. 50° Anflugwinkel)")]
    [Range(0.1f, 1f)] public float maxWallApproach = 0.75f;
    [Tooltip("An: Wall Run endet, wenn keine Bewegungstaste gedrückt wird")]
    public bool requireInput = true;
    [Tooltip("Zeichnet die Such-Strahlen in der Scene-View (zum Einstellen der Wand-Erkennung)")]
    public bool debugDraw = false;

    [Header("Visuals")]
    [Tooltip("Wie schnell sich das Modell in Laufrichtung dreht (nur 3rd Person)")]
    public float modelTurnSpeed = 15f;
    [Tooltip("Partikel an der Wand ausrichten und mitführen")]
    public bool alignParticlesToWall = true;

    // ------------------------------------------------------------------ Öffentlich
    public bool IsWallRunning => wallRunning;
    /// <summary>Collider der Wand, an der man gerade läuft (für das Plattform-System).</summary>
    public Collider CurrentWallCollider => wallCollider;
    /// <summary>-1 = Wand links, +1 = Wand rechts (aus Sicht der Kamera).</summary>
    public float WallSide => cameraSide;

    /// <summary>Beendet den Wall Run sofort (z. B. für Dash, Grapple, Swing).</summary>
    public void CancelWallRun()
    {
        if (wallRunning) EndWallRun(false);
    }

    // ------------------------------------------------------------------ Intern
    private const float WallStickGain = 12f;

    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CharacterInput characterInput;
    private TurnTowardControllerVelocity turnScript;
    private Transform modelTransform;
    private CMFDashing dash;        // optional
    private CMFSwinging swing;      // optional
    private CMFGrappling grapple;   // optional

    private static readonly FieldInfo SavedMovementVelocityField = typeof(AdvancedWalkerController)
        .GetField("savedMovementVelocity", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private static readonly RaycastHit[] HitBuffer = new RaycastHit[10];

    private bool wallRunning;
    private bool jumpPressed;

    private Vector3 trackedPosition;
    private Vector3 trackedVelocity;

    private Vector3 wallNormal;
    private Vector3 runDirection;   // Richtung entlang der Wand
    private Vector3 moveDirection;  // tatsächliche Laufrichtung (dreht weich zu runDirection)
    private float currentSpeed;
    private float verticalSpeed;
    private float cameraSide;
    private float colliderRadius;
    private float wallLostTimer;

    private float runTimer;
    private float exitWallTimer;
    private Transform lastWall;
    private Collider wallCollider;
    private CMFPlatformRider platformRider; // optional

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
        dash = GetComponent<CMFDashing>();
        swing = GetComponent<CMFSwinging>();
        grapple = GetComponent<CMFGrappling>();
        platformRider = GetComponent<CMFPlatformRider>();

        if (cameraTransform == null) cameraTransform = walker.cameraTransform;
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        if (cameraFeedback == null) cameraFeedback = GetComponentInChildren<CMFCameraFeedback>(true);

        // Collider-Radius aus dem Mover (Feld ist nicht public) - wird für den Wandabstand gebraucht
        colliderRadius = ReadMoverFloat("colliderThickness", 1f) * 0.5f;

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
            Vector3 flat = Vector3.ProjectOnPlane(moveDirection, tr.up);
            if (flat.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(flat, tr.up);
                modelTransform.rotation = Quaternion.Slerp(modelTransform.rotation, look, modelTurnSpeed * Time.deltaTime);
            }
        }

        if (wallRunParticles != null && alignParticlesToWall)
        {
            Transform p = wallRunParticles.transform;
            p.position = tr.position + tr.up * 0.3f - wallNormal * (colliderRadius + 0.05f);
            p.rotation = Quaternion.LookRotation(wallNormal, tr.up);
        }
    }

    // ------------------------------------------------------------------ FixedUpdate
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        // Tatsächliche Geschwindigkeit aus der Positionsänderung (funktioniert auch, wenn ein anderes Script bewegt)
        trackedVelocity = (tr.position - trackedPosition) / dt;
        trackedPosition = tr.position;

        if (exitWallTimer > 0f) exitWallTimer -= dt;

        if (wallRunning)
        {
            WallRunStep(dt);
            jumpPressed = false;
            return;
        }

        if (!walker.enabled)
        {
            // Ein anderes Script steuert gerade: Dash, Swing und Grapple können direkt in den Wall Run übergehen
            if (enterFromAbilities && IsEnterableAbilityActive())
                TryStartWallRun(true);

            jumpPressed = false;
            return;
        }

        // Am Boden: Wall-Run-Zeit auffrischen, sonst Einstieg versuchen
        if (mover.IsGrounded())
        {
            runTimer = maxWallRunTime;
            lastWall = null;
        }
        else
        {
            TryStartWallRun(false);
        }

        jumpPressed = false;
    }

    private bool IsEnterableAbilityActive()
    {
        if (dash != null && dash.IsDashing) return true;
        if (swing != null && swing.IsSwinging) return true;
        if (grapple != null && grapple.IsGrappling()) return true;
        return false;
    }

    private void CancelActiveAbility()
    {
        if (dash != null && dash.IsDashing) dash.CancelDash();
        if (swing != null && swing.IsSwinging) swing.StopSwing();
        if (grapple != null && grapple.IsGrappling()) grapple.StopGrapple();
    }

    // ------------------------------------------------------------------ Start
    private bool TryStartWallRun(bool fromAbility)
    {
        if (exitWallTimer > 0f) return false;
        if (mover.IsGrounded()) return false;

        Vector3 up = tr.up;
        Vector3 velocityFlat = Vector3.ProjectOnPlane(trackedVelocity, up);
        float speed = velocityFlat.magnitude;
        if (speed < minEntrySpeed) return false;

        Vector3 travel = velocityFlat / speed;

        // Eingabe
        Vector3 input = GetWorldInput();
        bool hasInput = input.sqrMagnitude > 0.01f;
        bool needInput = fromAbility ? (requireInput && inputRequiredFromAbilities) : requireInput;
        if (needInput && !hasInput) return false;
        if (!fromAbility && hasInput && Vector3.Dot(input.normalized, travel) < 0.3f) return false;

        // Zu nah am Boden: kein Wall Run
        if (HasGroundBelow()) return false;

        if (!FindWall(travel, out RaycastHit hit)) return false;

        // Nicht frontal in die Wand laufen (das wäre Klettern)
        if (Mathf.Abs(Vector3.Dot(travel, hit.normal)) > maxWallApproach) return false;

        // Neue Wand: Zeit auffrischen
        if (hit.transform != lastWall) runTimer = maxWallRunTime;
        if (runTimer <= 0f) return false;

        if (fromAbility) CancelActiveAbility();

        StartWallRun(hit, travel, speed);
        return true;
    }

    private void StartWallRun(RaycastHit hit, Vector3 travel, float entrySpeed)
    {
        Vector3 up = tr.up;

        wallRunning = true;
        wallNormal = hit.normal;
        lastWall = hit.transform;
        wallCollider = hit.collider;
        wallLostTimer = 0f;

        Vector3 along = Vector3.Cross(wallNormal, up).normalized;
        if (Vector3.Dot(along, travel) < 0f) along = -along;
        runDirection = along;
        moveDirection = travel; // dreht in den nächsten Schritten weich zur Wand-Richtung

        currentSpeed = Mathf.Max(entrySpeed, minEntrySpeed);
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

        // Wand weiter vorhanden? (folgt auch Kurven; kurze Lücken werden überbrückt)
        float pull = 0f;
        if (RedetectWall(out RaycastHit hit))
        {
            wallNormal = hit.normal;
            wallCollider = hit.collider;
            wallLostTimer = 0f;

            // Abstand zwischen Collider und Wand: nur heranziehen, nie in die Wand drücken (keine Reibung)
            float wallDistance = hit.distance + sphereCastRadius;
            float gap = wallDistance - colliderRadius;
            if (gap > 0.03f) pull = Mathf.Min(gap * WallStickGain, wallStickSpeed);
        }
        else
        {
            wallLostTimer += dt;
            if (wallLostTimer > wallLostGrace)
            {
                EndWallRun(false);
                return;
            }
        }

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

        Vector3 up = tr.up;

        // Richtung entlang der Wand neu berechnen (Kurven) und die Laufrichtung weich dorthin drehen
        Vector3 along = Vector3.Cross(wallNormal, up).normalized;
        if (Vector3.Dot(along, runDirection) < 0f) along = -along;
        runDirection = along;
        moveDirection = Vector3.RotateTowards(moveDirection, runDirection, alignSpeed * Mathf.Deg2Rad * dt, 0f);

        // Geschwindigkeit: zu langsam -> beschleunigen, zu schnell -> sanft abbremsen
        float rate = currentSpeed > wallRunSpeed ? fastEntryDeceleration : acceleration;
        currentSpeed = Mathf.MoveTowards(currentSpeed, wallRunSpeed, rate * dt);

        // Vertikal: Schwung nach oben/unten schnell abbauen, dann langsam an der Wand abrutschen
        verticalSpeed = Mathf.MoveTowards(verticalSpeed, -sinkSpeed, verticalDamping * dt);
        verticalSpeed = Mathf.Min(verticalSpeed, maxRiseSpeed);

        // Hindernis (Ecke, Pfosten) voraus? Dann beenden
        if (stepsInRun > 1)
        {
            // Bewegung der Wand-Plattform abziehen, sonst würde eine gegenläufige Wand wie ein Hindernis wirken
            Vector3 platformDelta = platformRider != null ? platformRider.PlatformVelocity * dt : Vector3.zero;
            float movedAlong = Vector3.Dot(tr.position - lastPosition - platformDelta, moveDirection) / dt;
            if (movedAlong < currentSpeed * 0.25f) blockedTimer += dt;
            else blockedTimer = 0f;

            if (blockedTimer > 0.2f)
            {
                currentSpeed = 0f;
                EndWallRun(false);
                return;
            }
        }
        lastPosition = tr.position;
        stepsInRun++;

        Vector3 velocity = moveDirection * currentSpeed + up * verticalSpeed - wallNormal * pull;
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
                       + moveDirection * (currentSpeed * wallJumpKeepForward);

            if (cameraFeedback != null) cameraFeedback.WallJump(wallNormal);
        }
        else
        {
            momentum = moveDirection * (currentSpeed * exitMomentumFactor) + up * verticalSpeed;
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
    /// <summary>
    /// Sucht seitlich und schräg nach vorne nach einer steilen Wand (auch bei schrägem Anflug).
    /// Eigene Collider werden ignoriert.
    /// </summary>
    private bool FindWall(Vector3 travel, out RaycastHit hit)
    {
        Vector3 up = tr.up;
        Vector3 right = Vector3.Cross(up, travel).normalized;
        Vector3 origin = tr.position + up * castHeight;

        float bestDistance = float.MaxValue;
        hit = default;
        bool found = false;

        // Seitlich links/rechts und schräg nach vorne links/rechts (45°)
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 sideDir = right * s;
            ConsiderCandidate(origin, sideDir, wallCheckDistance, ref hit, ref bestDistance, ref found);
            ConsiderCandidate(origin, (sideDir + travel).normalized, wallCheckDistance / 0.75f, ref hit, ref bestDistance, ref found);
        }

        return found;
    }

    private void ConsiderCandidate(Vector3 origin, Vector3 direction, float distance,
        ref RaycastHit best, ref float bestDistance, ref bool found)
    {
        if (CastWall(origin, direction, distance, out RaycastHit h))
        {
            if (debugDraw) Debug.DrawRay(origin, direction * h.distance, Color.green, 0.05f);

            // Entfernung auf die Wand-Normale beziehen, damit schräge Treffer fair verglichen werden
            float normalDistance = h.distance * Mathf.Abs(Vector3.Dot(direction, -h.normal));
            if (normalDistance < bestDistance)
            {
                bestDistance = normalDistance;
                best = h;
                found = true;
            }
        }
        else if (debugDraw)
        {
            Debug.DrawRay(origin, direction * distance, Color.red, 0.05f);
        }
    }

    /// <summary>Während des Wall Runs: Wand in Richtung der letzten Normale erneut suchen (folgt Kurven).</summary>
    private bool RedetectWall(out RaycastHit hit)
    {
        Vector3 origin = tr.position + tr.up * castHeight;
        return CastWall(origin, -wallNormal, wallCheckDistance + 0.4f, out hit);
    }

    /// <summary>SphereCast, der eigene Collider, Start-Überlappungen und flache Flächen (Boden/Decke) ignoriert.</summary>
    private bool CastWall(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
    {
        best = default;
        bool found = false;
        float bestDistance = float.MaxValue;

        int count = Physics.SphereCastNonAlloc(origin, sphereCastRadius, direction, HitBuffer, distance,
            whatIsWall, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = HitBuffer[i];
            if (h.collider == null) continue;
            if (h.collider.transform.IsChildOf(tr)) continue;          // eigene Collider
            if (h.distance <= 0.0001f) continue;                        // Start innerhalb des Colliders
            if (Mathf.Abs(Vector3.Dot(h.normal, tr.up)) > 0.5f) continue; // nur steile Flächen zählen als Wand

            if (h.distance < bestDistance)
            {
                bestDistance = h.distance;
                best = h;
                found = true;
            }
        }
        return found;
    }

    private bool HasGroundBelow()
    {
        Vector3 origin = tr.position + tr.up * 0.2f;
        int count = Physics.RaycastNonAlloc(origin, -tr.up, HitBuffer, minHeightAboveGround,
            whatIsGround, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider c = HitBuffer[i].collider;
            if (c == null || c.transform.IsChildOf(tr)) continue; // eigene Collider zählen nicht als Boden
            return true;
        }
        return false;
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

    private float ReadMoverFloat(string fieldName, float fallback)
    {
        FieldInfo field = typeof(Mover).GetField(fieldName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field != null ? (float)field.GetValue(mover) : fallback;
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