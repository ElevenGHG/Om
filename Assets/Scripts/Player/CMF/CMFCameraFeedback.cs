using System;
using UnityEngine;
using CMF;

/// <summary>
/// Zentrales Camera-Feedback-System für das CMF-Movement:
/// Dynamic FOV, Camera Roll/Tilt, Camera Impacts (Federn), Look-Ahead.
///
/// EINBAU
/// - Script auf das Kamera-Objekt (die Camera, die unterhalb des Kamera-Pivots mit dem CMF-CameraController hängt).
/// - Das Script verändert NUR FOV, localRotation (zusätzlich zur Mouse-Look-Rotation) und optional localPosition
///   dieser Kamera. Mouse Look (CameraController) läuft unverändert weiter.
/// - Erkennt automatisch, wenn ein anderes Script Rotation/Position/FOV neu setzt (z. B. CameraController, Crouch-Pivot,
///   ADS-Zoom), übernimmt das als neue Basis und legt die Effekte darüber. Es gibt keinen doppelten Camera-Controller.
///
/// LIEST (ohne Änderungen an diesen Scripts):
///   CMFSlide, CMFDashing, CMFGrappling, CMFSwinging, CMFClimbing (alle optional), AdvancedWalkerController, Mover.
///
/// WALL RUN / WALL JUMP (eigene Scripts): einfach aufrufen
///   cameraFeedback.SetWallRun(true, side);      // side: -1 = Wand links, +1 = Wand rechts; false beim Beenden
///   cameraFeedback.WallJump(wallNormal);        // Normale zeigt von der Wand weg
///
/// Mehrere Effekte gleichzeitig: Dauerzustände (Sprint, Slide, Wall Run, Grapple/Swing) werden per Maximum kombiniert,
/// Impacts laufen über Federn und addieren sich. Alle Übergänge sind exponentiell geglättet (framerate-unabhängig).
/// </summary>
[DefaultExecutionOrder(100)] // nach CameraController & Co., damit die Effekte zuletzt draufgelegt werden
[DisallowMultipleComponent]
public class CMFCameraFeedback : MonoBehaviour
{
    // =====================================================================================================
    // Einstellungs-Gruppen (erscheinen im Inspector als aufklappbare Blöcke)
    // =====================================================================================================

    [Serializable]
    public class FovSettings
    {
        [Tooltip("Globaler Multiplikator für alle FOV-Zusätze (0 = aus)")]
        [Range(0f, 2f)] public float intensity = 1f;

        [Header("Basis")]
        [Tooltip("An: Basis-FOV aus dem Feld darunter. Aus: FOV der Kamera beim Start bzw. der zuletzt von anderen Scripts gesetzte Wert")]
        public bool overrideBaseFov = false;
        public float baseFov = 75f;

        [Header("Zusatz-FOV pro Movement (Grad, wird auf das Basis-FOV addiert)")]
        [Tooltip("Sprint / Running")] public float sprint = 6f;
        [Tooltip("Slide (stärker als Sprint)")] public float slide = 12f;
        [Tooltip("Wall Run (über SetWallRun)")] public float wallRun = 6f;
        [Tooltip("Klettern")] public float climb = 0f;

        [Header("Grapple / Swing (abhängig von der aktuellen Geschwindigkeit)")]
        [Tooltip("Maximaler Zusatz-FOV bei 'Flight Max Speed'")] public float flight = 22f;
        [Tooltip("Ab dieser Geschwindigkeit (m/s) beginnt der Zusatz-FOV")] public float flightMinSpeed = 8f;
        [Tooltip("Bei dieser Geschwindigkeit (m/s) ist der maximale Zusatz-FOV erreicht")] public float flightMaxSpeed = 30f;

        [Header("Übergänge")]
        [Tooltip("FOV Transition Speed: wie schnell das FOV größer wird (höher = schneller)")]
        public float transitionSpeed = 6f;
        [Tooltip("Wie schnell das FOV wieder zurückgeht (kleiner = weicher)")]
        public float recoverySpeed = 4f;
        [Tooltip("Sicherheits-Grenzen für das Endergebnis")]
        public float minFov = 40f;
        public float maxFov = 120f;
    }

    [Serializable]
    public class RollSettings
    {
        [Tooltip("Camera Roll Strength: globaler Multiplikator für alle Rolls (0 = aus)")]
        [Range(0f, 2f)] public float strength = 1f;

        [Tooltip("Maximale dauerhafte Neigung in Grad (Impacts kommen darauf)")]
        public float maxRoll = 12f;
        [Tooltip("Roll Transition Speed: wie schnell sich die Neigung ändert (höher = schneller)")]
        public float transitionSpeed = 8f;
        [Tooltip("Seitliche Geschwindigkeit (m/s) relativ zur Kamera, bei der die volle Neigung erreicht wird")]
        public float lateralReferenceSpeed = 12f;

        [Header("Neigung pro Movement (Grad)")]
        [Tooltip("Wall Run: positiv = Kamera neigt sich von der Wand weg, negativ = zur Wand hin")]
        public float wallRun = 8f;
        [Tooltip("Slide: zusätzliche Neigung in Richtung der Seitenbewegung")]
        public float slide = 3f;
        [Tooltip("Slide: dauerhafte Seitenneigung (-1 = links, +1 = rechts). 0 = nur durch Seitenbewegung")]
        [Range(-1f, 1f)] public float slideBias = 0.35f;
        [Tooltip("Grapple / Swing: Neigung abhängig von der seitlichen Bewegungsrichtung")]
        public float flight = 5f;
        [Tooltip("Normales Movement: Strafe-Neigung (sehr subtil)")]
        public float strafe = 1f;
    }

    [Serializable]
    public class ImpactKick
    {
        [Tooltip("Nick-Impuls in Grad. Positiv = Kamera kippt nach unten, negativ = nach oben")]
        public float pitch;
        [Tooltip("Gier-Impuls in Grad. Positiv = nach rechts")]
        public float yaw;
        [Tooltip("Roll-Impuls in Grad. Positiv = Kamera kippt nach rechts")]
        public float roll;
        [Tooltip("FOV-Punch in Grad (positiv = kurz weiter)")]
        public float fov;
        [Tooltip("Kamera-Absenkung in Metern (positiv = nach unten)")]
        public float positionDip;
        [Tooltip("Stärke dieses einzelnen Impacts (Multiplikator)")]
        [Range(0f, 3f)] public float strength = 1f;
    }

    [Serializable]
    public class SpeedKick : ImpactKick
    {
        [Tooltip("Bei dieser Geschwindigkeit (m/s) wirkt der Impact mit voller Stärke")]
        public float referenceSpeed = 25f;
        [Tooltip("Anteil der Stärke bei sehr niedriger Geschwindigkeit (0-1)")]
        [Range(0f, 1f)] public float minScale = 0.3f;
    }

    [Serializable]
    public class WallJumpKick : ImpactKick
    {
        // Roll: positiv = Kamera kippt kurz zur Wand hin (Gegenimpuls zur Wall-Run-Neigung)
    }

    [Serializable]
    public class LandingSettings
    {
        public bool enabled = true;
        [Tooltip("Landing Impact Strength: Dip in Grad bei maximaler Fallgeschwindigkeit (positiv = nach unten)")]
        public float pitch = 5f;
        [Tooltip("Zusätzliche Kamera-Absenkung in Metern bei maximaler Fallgeschwindigkeit")]
        public float positionDip = 0.1f;
        [Tooltip("Kurzer FOV-Punch beim Aufkommen (Grad)")]
        public float fov = 0f;
        [Tooltip("Ab dieser Fallgeschwindigkeit (m/s) gibt es einen Dip")]
        public float minFallSpeed = 7f;
        [Tooltip("Bei dieser Fallgeschwindigkeit (m/s) ist der Dip maximal")]
        public float maxFallSpeed = 25f;
        [Tooltip("Anteil der Stärke bei minimaler Fallgeschwindigkeit (0-1)")]
        [Range(0f, 1f)] public float minIntensity = 0.25f;
        [Tooltip("So lange (s) muss man mindestens in der Luft gewesen sein")]
        public float minAirTime = 0.15f;
        [Range(0f, 3f)] public float strength = 1f;
    }

    [Serializable]
    public class ImpactSettings
    {
        [Tooltip("Camera Impact Strength: globaler Multiplikator für alle Impacts (0 = aus)")]
        [Range(0f, 3f)] public float strength = 1f;
        [Tooltip("Impact Recovery Speed: wie schnell die Kamera zurückfedert (höher = schneller, ca. 6-16)")]
        public float recoverySpeed = 10f;
        [Tooltip("Dämpfung: 1 = kein Nachschwingen, kleiner = leichtes Nachwippen")]
        [Range(0.3f, 1.5f)] public float damping = 0.8f;
        [Tooltip("Rückfederung des FOV-Punches (höher = kürzerer Punch)")]
        public float fovPunchRecoverySpeed = 12f;
        [Tooltip("Sicherheits-Grenzen für Winkel (Grad) und Absenkung (m)")]
        public float maxAngle = 12f;
        public float maxPositionDip = 0.25f;

        [Header("Impacts")]
        [Tooltip("Dash: kurzer Recoil + FOV-Punch")]
        public ImpactKick dash = new ImpactKick { pitch = -2.5f, fov = 12f };
        [Tooltip("Wall Jump: kurzer Impuls mit Gegen-Roll")]
        public WallJumpKick wallJump = new WallJumpKick { pitch = -2f, roll = 4f, fov = 3f };
        [Tooltip("Grapple Launch: dezenter Impuls beim Abheben (skaliert mit der Geschwindigkeit)")]
        public SpeedKick grappleLaunch = new SpeedKick { pitch = -1.5f, fov = 5f };
        [Tooltip("Grapple Release: kleiner Recoil beim Ende (skaliert mit der Geschwindigkeit)")]
        public SpeedKick grappleRelease = new SpeedKick { pitch = 1.2f, fov = 3f };
        [Tooltip("Landing: Camera Dip mit weicher Erholung (skaliert mit der Fallgeschwindigkeit)")]
        public LandingSettings landing = new LandingSettings();
    }

    [Serializable]
    public class LookAheadSettings
    {
        public bool enabled = true;
        [Tooltip("Globaler Multiplikator für das Look-Ahead (0 = aus)")]
        [Range(0f, 2f)] public float intensity = 1f;
        [Tooltip("Look Ahead Distance: wie weit voraus (Meter, bei Referenz-Geschwindigkeit) der Blickpunkt liegt")]
        public float distance = 1f;
        [Tooltip("Entfernung (m) des Punktes, auf den sich der Winkel bezieht. Größer = kleinere Winkel")]
        public float focusDepth = 10f;
        [Tooltip("Maximaler Look-Ahead-Winkel in Grad (Sicherheit für die Kontrolle)")]
        public float maxAngle = 4f;
        [Tooltip("Seitliche/vertikale Geschwindigkeit (m/s) für den vollen Effekt")]
        public float referenceSpeed = 12f;
        [Tooltip("Look Ahead Smoothness: Glättungszeit in Sekunden (höher = weicher und träger)")]
        public float smoothness = 0.2f;
        [Tooltip("Wirkung nach oben/unten im Verhältnis zur Seite (0 = nur seitlich)")]
        [Range(0f, 1f)] public float verticalMultiplier = 0.5f;

        [Header("Multiplikator pro Movement")]
        [Tooltip("Normales Movement (sehr subtil)")] public float walk = 0.25f;
        public float sprint = 0.6f;
        public float slide = 0.6f;
        public float wallRun = 0.3f;
        public float dash = 1f;
        [Tooltip("Richtung des Grapple-Flugs")] public float grapple = 1f;
        public float swing = 1f;
    }

    [Serializable]
    public class DetectionSettings
    {
        [Tooltip("Ab dieser horizontalen Geschwindigkeit (m/s) zählt Sprint-Taste + Bewegung als Sprint. 0 = automatisch (1,15 x Geh-Speed des Walkers)")]
        public float sprintSpeedThreshold = 0f;
        [Tooltip("Geschwindigkeit, ab der ein Grapple als 'Flug' zählt (vorher: Verzögerung)")]
        public float minFlightSpeed = 2f;
        [Tooltip("Grapple Launch löst aus, wenn die Geschwindigkeit diesen Wert überschreitet")]
        public float minLaunchSpeed = 3f;
        [Tooltip("Grapple Release löst nur aus, wenn der Flug mindestens so schnell war")]
        public float minReleaseSpeed = 4f;
        [Tooltip("Glättung der gemessenen Geschwindigkeit (höher = direkter)")]
        public float velocitySmoothing = 12f;
    }

    // =====================================================================================================
    // Inspector
    // =====================================================================================================

    [Header("References")]
    [Tooltip("Kamera, deren FOV/Rotation verändert wird. Leer = Camera auf diesem Objekt (oder darunter)")]
    [SerializeField] private Camera targetCamera;
    [Tooltip("Spieler-Root (Objekt mit Mover und AdvancedWalkerController). Leer = wird in den Parent-Objekten gesucht")]
    [SerializeField] private Transform playerRoot;
    [Tooltip("Schaltet den eingebauten FOV-Effekt von CMFDashing zur Laufzeit ab, damit nur dieses System das FOV steuert")]
    [SerializeField] private bool disableDashScriptFov = true;

    [Header("Global")]
    [Tooltip("Alle Effekte an/aus (Aus blendet die Effekte nicht aus, sondern setzt sie sofort auf 0)")]
    [SerializeField] private bool effectsEnabled = true;

    [Header("1) Dynamic FOV")]
    public FovSettings fov = new FovSettings();

    [Header("2) Camera Tilt / Roll")]
    public RollSettings roll = new RollSettings();

    [Header("3) Camera Impact / Recoil")]
    public ImpactSettings impact = new ImpactSettings();

    [Header("4) Dynamic Look Ahead")]
    public LookAheadSettings lookAhead = new LookAheadSettings();

    [Header("Erkennung")]
    public DetectionSettings detection = new DetectionSettings();

    // =====================================================================================================
    // Öffentliche API (für eigene Wall-Run / Wall-Jump-Scripts und beliebige weitere Impacts)
    // =====================================================================================================

    /// <summary>Wall Run an/aus. side: -1 = Wand links, +1 = Wand rechts.</summary>
    public void SetWallRun(bool active, float side)
    {
        externalWallRun = active;
        externalWallSide = Mathf.Clamp(side, -1f, 1f);
    }

    /// <summary>Wall Jump: kurzer Impuls. wallNormal zeigt von der Wand weg.</summary>
    public void WallJump(Vector3 wallNormal)
    {
        float side = 0f;
        if (wallNormal.sqrMagnitude > 0.0001f)
            side = -Mathf.Clamp(Vector3.Dot(wallNormal.normalized, baseWorldRotation * Vector3.right) * 2f, -1f, 1f); // +1 = Wand rechts

        ImpactKick k = impact.wallJump;
        Kick(k.pitch, k.yaw, k.roll * side, k.fov, k.positionDip, k.strength);
    }

    /// <summary>Freier Impact (Winkel in Grad, positiv Pitch = nach unten, Roll positiv = nach rechts).</summary>
    public void AddImpact(float pitch, float yaw, float roll, float fovPunch, float positionDip = 0f)
    {
        Kick(pitch, yaw, roll, fovPunch, positionDip, 1f);
    }

    /// <summary>Kurzer FOV-Punch in Grad.</summary>
    public void AddFovPunch(float degrees)
    {
        Kick(0f, 0f, 0f, degrees, 0f, 1f);
    }

    // =====================================================================================================
    // Intern
    // =====================================================================================================

    private struct Spring
    {
        public float x;
        public float v;

        // 'amount' entspricht in etwa dem maximalen Ausschlag
        public void Kick(float amount, float omega)
        {
            v += amount * omega * 2.7182818f; // Eulersche Zahl: so entspricht 'amount' etwa dem maximalen Ausschlag
        }

        public void Step(float dt, float omega, float zeta)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.01f));
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float a = -omega * omega * x - 2f * zeta * omega * v;
                v += a * h;
                x += v * h;
            }
        }
    }

    private Camera cam;
    private Transform camT;

    private AdvancedWalkerController walker;
    private Mover mover;
    private CMFSlide slide;
    private CMFDashing dash;
    private CMFGrappling grapple;
    private CMFSwinging swing;
    private CMFClimbing climb;
    private CMFPlatformRider rider;

    // Basis (alles, was andere Scripts setzen) + zuletzt von uns geschriebene Werte
    private Quaternion baseLocalRotation = Quaternion.identity;
    private Vector3 baseLocalPosition;
    private float baseFovLive;
    private Quaternion baseWorldRotation = Quaternion.identity;
    private Quaternion lastWrittenRotation;
    private Vector3 lastWrittenPosition;
    private float lastWrittenFov;
    private bool hasWritten;

    // Geschwindigkeit
    private Vector3 lastRootPosition;
    private Vector3 rawVelocity;
    private Vector3 smoothVelocity;
    private float rawSpeed;
    private float prevRawSpeed;

    // Zustände
    private bool sliding, dashing, swinging, climbing, grappling, flightActive, grounded, sprinting, wallRunning;
    private bool prevDashing, prevGrappling, prevGrounded, prevExitingWall;
    private bool externalWallRun;
    private float externalWallSide;
    private float sprintThreshold;

    // Landing
    private float airTime;
    private float airFallSpeed;

    // Grapple
    private bool launchFired;
    private float grapplePeakSpeed;

    // geglättete Werte
    private float fovAdd;
    private float rollCurrent;
    private float lookYaw, lookPitch, lookYawVel, lookPitchVel;

    // Federn
    private Spring pitchSpring, yawSpring, rollSpring, fovSpring, dipSpring;

    private void Awake()
    {
        cam = targetCamera != null ? targetCamera : GetComponent<Camera>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
        if (cam == null)
        {
            Debug.LogError("CMFCameraFeedback: Keine Camera gefunden. Script auf das Kamera-Objekt legen oder 'Target Camera' setzen.", this);
            enabled = false;
            return;
        }
        camT = cam.transform;

        if (playerRoot == null)
        {
            AdvancedWalkerController w = GetComponentInParent<AdvancedWalkerController>();
            if (w == null) w = camT.GetComponentInParent<AdvancedWalkerController>();
            if (w != null) playerRoot = w.transform;
        }
        if (playerRoot == null)
        {
            Debug.LogError("CMFCameraFeedback: Spieler-Root nicht gefunden. 'Player Root' im Inspector setzen.", this);
            enabled = false;
            return;
        }

        walker = playerRoot.GetComponent<AdvancedWalkerController>();
        mover = playerRoot.GetComponent<Mover>();
        slide = playerRoot.GetComponent<CMFSlide>();
        dash = playerRoot.GetComponent<CMFDashing>();
        grapple = playerRoot.GetComponent<CMFGrappling>();
        swing = playerRoot.GetComponent<CMFSwinging>();
        climb = playerRoot.GetComponent<CMFClimbing>();
        rider = playerRoot.GetComponent<CMFPlatformRider>();

        // Nur dieses System steuert das FOV
        if (disableDashScriptFov && dash != null) dash.useFovEffect = false;

        // Sprint-Schwelle automatisch aus dem Geh-Speed ableiten (bevor Crouch den Speed verändert)
        sprintThreshold = detection.sprintSpeedThreshold > 0f
            ? detection.sprintSpeedThreshold
            : (walker != null ? walker.movementSpeed * 1.15f : 8f);

        // Warnung: Wenn die Bewegungsrichtung an dieser Kamera hängt, würde Look-Ahead die Laufrichtung leicht mitdrehen
        if (walker != null && walker.cameraTransform == camT)
        {
            Debug.LogWarning("CMFCameraFeedback: Der Walker nutzt diese Kamera als 'Camera Transform'. " +
                             "Empfehlung: im Walker (und in Slide/Dash/Climbing) den Kamera-PIVOT (Objekt mit CameraController) eintragen, " +
                             "damit Kamera-Effekte (v. a. Look-Ahead) die Bewegungsrichtung nicht beeinflussen.", this);
        }

        lastRootPosition = playerRoot.position;
    }

    private void OnDisable()
    {
        // Effekte wieder entfernen
        if (!hasWritten || cam == null) return;
        camT.localRotation = baseLocalRotation;
        camT.localPosition = baseLocalPosition;
        cam.fieldOfView = CurrentBaseFov();
        hasWritten = false;
    }

    // ------------------------------------------------------------------ Geschwindigkeit (Physik-Takt, ruckelfrei)
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        // Relativ zur Plattform: Wer ruhig auf einer fahrenden Plattform steht, löst keine Geschwindigkeits-Effekte aus
        Vector3 v = (playerRoot.position - lastRootPosition) / dt - (rider != null ? rider.PlatformVelocity : Vector3.zero);
        lastRootPosition = playerRoot.position;

        if (v.magnitude > 200f) v = Vector3.zero; // Teleport/Respawn ignorieren
        rawVelocity = v;
        rawSpeed = v.magnitude;
    }

    // ------------------------------------------------------------------ Hauptschleife
    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        CaptureBase();

        float smoothK = 1f - Mathf.Exp(-detection.velocitySmoothing * dt);
        smoothVelocity = Vector3.Lerp(smoothVelocity, rawVelocity, smoothK);

        UpdateStates(dt);
        ProcessEvents(dt);

        UpdateFov(dt);
        UpdateRoll(dt);
        UpdateLookAhead(dt);
        StepSprings(dt);

        ApplyOutput();

        prevRawSpeed = rawSpeed;
    }

    /// <summary>Übernimmt Werte, die andere Scripts gesetzt haben, als Basis (Mouse Look, Crouch-Pivot, Zoom ...).</summary>
    private void CaptureBase()
    {
        Quaternion currentRot = camT.localRotation;
        if (!hasWritten || !SameRotation(currentRot, lastWrittenRotation)) baseLocalRotation = currentRot;

        Vector3 currentPos = camT.localPosition;
        if (!hasWritten || currentPos != lastWrittenPosition) baseLocalPosition = currentPos;

        float currentFov = cam.fieldOfView;
        if (!hasWritten || Mathf.Abs(currentFov - lastWrittenFov) > 0.001f) baseFovLive = currentFov;

        Quaternion parentRot = camT.parent != null ? camT.parent.rotation : Quaternion.identity;
        baseWorldRotation = parentRot * baseLocalRotation;
    }

    private float CurrentBaseFov()
    {
        return fov.overrideBaseFov ? fov.baseFov : baseFovLive;
    }

    // ------------------------------------------------------------------ Zustände
    private void UpdateStates(float dt)
    {
        sliding = slide != null && slide.IsSliding;
        dashing = dash != null && dash.IsDashing;
        swinging = swing != null && swing.IsSwinging;
        climbing = climb != null && climb.IsClimbing;
        grappling = grapple != null && grapple.IsGrappling();
        flightActive = grappling && rawSpeed > detection.minFlightSpeed;
        grounded = mover != null && mover.IsGrounded();
        wallRunning = externalWallRun;

        Vector3 up = playerRoot.up;
        float horizontalSpeed = Vector3.ProjectOnPlane(smoothVelocity, up).magnitude;

        // Sprint: Walker aktiv, Sprint-Taste gehalten und wirklich schneller als Gehen
        sprinting = walker != null && walker.enabled && Input.GetKey(walker.sprintKey) && horizontalSpeed > sprintThreshold;

        // Luftzeit und Fallgeschwindigkeit für Landing
        if (!grounded)
        {
            airTime += dt;
            float fall = -Vector3.Dot(rawVelocity, up);
            airFallSpeed = Mathf.Max(fall, airFallSpeed - 40f * dt); // Spitzenwert kurz halten
        }
    }

    // ------------------------------------------------------------------ Ereignisse -> Impacts
    private void ProcessEvents(float dt)
    {
        // Dash
        if (dashing && !prevDashing) KickPreset(impact.dash, 1f);
        prevDashing = dashing;

        // Wall Jump (CMFClimbing): exitingWall wird genau beim Climb-Jump true
        if (climb != null)
        {
            bool exiting = climb.exitingWall;
            if (exiting && !prevExitingWall)
            {
                Vector3 away = walker != null
                    ? Vector3.ProjectOnPlane(walker.GetMomentum(), playerRoot.up)
                    : Vector3.zero;
                WallJump(away);
            }
            prevExitingWall = exiting;
        }

        // Landing
        if (grounded)
        {
            if (!prevGrounded && impact.landing.enabled && airTime >= impact.landing.minAirTime
                && airFallSpeed >= impact.landing.minFallSpeed)
            {
                LandingSettings l = impact.landing;
                float t = Mathf.InverseLerp(l.minFallSpeed, l.maxFallSpeed, airFallSpeed);
                float intensity = Mathf.Lerp(l.minIntensity, 1f, t);
                Kick(l.pitch, 0f, 0f, l.fov, l.positionDip, l.strength * intensity);
            }
            airTime = 0f;
            airFallSpeed = 0f;
        }
        prevGrounded = grounded;

        // Grapple Launch / Release
        if (grappling)
        {
            grapplePeakSpeed = Mathf.Max(grapplePeakSpeed, rawSpeed);

            if (!launchFired && prevRawSpeed < detection.minLaunchSpeed && rawSpeed >= detection.minLaunchSpeed)
            {
                launchFired = true;
                KickSpeed(impact.grappleLaunch, rawSpeed);
            }
        }
        else if (prevGrappling)
        {
            if (grapplePeakSpeed >= detection.minReleaseSpeed)
                KickSpeed(impact.grappleRelease, grapplePeakSpeed);

            launchFired = false;
            grapplePeakSpeed = 0f;
        }
        prevGrappling = grappling;
    }

    private void KickPreset(ImpactKick k, float scale)
    {
        Kick(k.pitch, k.yaw, k.roll, k.fov, k.positionDip, k.strength * scale);
    }

    private void KickSpeed(SpeedKick k, float speed)
    {
        float t = Mathf.InverseLerp(0f, Mathf.Max(0.1f, k.referenceSpeed), speed);
        float scale = Mathf.Lerp(k.minScale, 1f, t);
        KickPreset(k, scale);
    }

    private void Kick(float pitch, float yawKick, float rollKick, float fovPunch, float dip, float scale)
    {
        float s = impact.strength * scale;
        if (s <= 0f) return;

        float w = Mathf.Max(0.1f, impact.recoverySpeed);
        float max = impact.maxAngle;

        pitchSpring.Kick(Mathf.Clamp(pitch * s, -max, max), w);
        yawSpring.Kick(Mathf.Clamp(yawKick * s, -max, max), w);
        rollSpring.Kick(Mathf.Clamp(rollKick * s, -max, max), w);
        dipSpring.Kick(Mathf.Clamp(dip * s, -impact.maxPositionDip, impact.maxPositionDip), w);
        fovSpring.Kick(fovPunch * s, Mathf.Max(0.1f, impact.fovPunchRecoverySpeed));
    }

    // ------------------------------------------------------------------ 1) FOV
    private void UpdateFov(float dt)
    {
        // Dauerzustände per Maximum kombinieren (Sprint + Slide verdoppeln sich nicht)
        float target = 0f;
        if (sprinting) target = Mathf.Max(target, fov.sprint);
        if (sliding) target = Mathf.Max(target, fov.slide);
        if (wallRunning) target = Mathf.Max(target, fov.wallRun);
        if (climbing) target = Mathf.Max(target, fov.climb);

        if (flightActive || swinging)
        {
            float t = Mathf.InverseLerp(fov.flightMinSpeed, fov.flightMaxSpeed, smoothVelocity.magnitude);
            target = Mathf.Max(target, fov.flight * t);
        }

        target *= fov.intensity;

        float rate = target > fovAdd ? fov.transitionSpeed : fov.recoverySpeed;
        fovAdd = Mathf.Lerp(fovAdd, target, 1f - Mathf.Exp(-rate * dt));
    }

    // ------------------------------------------------------------------ 2) Roll
    private void UpdateRoll(float dt)
    {
        Vector3 localVelocity = Quaternion.Inverse(baseWorldRotation) * smoothVelocity;
        float lateral = Mathf.Clamp(localVelocity.x / Mathf.Max(0.1f, roll.lateralReferenceSpeed), -1f, 1f);

        // Priorität: Wall Run > Grapple/Swing > Slide > normales Strafen (die Übergänge werden geglättet)
        float target = roll.strafe * lateral;
        if (sliding) target = roll.slide * Mathf.Clamp(lateral + roll.slideBias, -1f, 1f);
        if (flightActive || swinging) target = roll.flight * lateral;
        if (wallRunning) target = -externalWallSide * roll.wallRun; // +side = Wand rechts -> Kamera neigt sich nach links (weg)

        target = Mathf.Clamp(target * roll.strength, -roll.maxRoll, roll.maxRoll);

        rollCurrent = Mathf.Lerp(rollCurrent, target, 1f - Mathf.Exp(-roll.transitionSpeed * dt));
    }

    // ------------------------------------------------------------------ 4) Look Ahead
    private void UpdateLookAhead(float dt)
    {
        float targetYaw = 0f;
        float targetPitch = 0f;

        if (lookAhead.enabled && lookAhead.intensity > 0f)
        {
            float mul = lookAhead.walk;
            if (sprinting) mul = Mathf.Max(mul, lookAhead.sprint);
            if (sliding) mul = Mathf.Max(mul, lookAhead.slide);
            if (wallRunning) mul = Mathf.Max(mul, lookAhead.wallRun);
            if (dashing) mul = Mathf.Max(mul, lookAhead.dash);
            if (flightActive) mul = Mathf.Max(mul, lookAhead.grapple);
            if (swinging) mul = Mathf.Max(mul, lookAhead.swing);
            mul *= lookAhead.intensity;

            // Bewegung relativ zur Kamera (ohne unsere eigenen Effekte -> keine Rückkopplung)
            Vector3 local = Quaternion.Inverse(baseWorldRotation) * smoothVelocity;
            float reference = Mathf.Max(0.1f, lookAhead.referenceSpeed);
            float lateral = Mathf.Clamp(local.x / reference, -1f, 1f);
            float vertical = Mathf.Clamp(local.y / reference, -1f, 1f);

            float focus = Mathf.Max(0.1f, lookAhead.focusDepth);
            float aheadX = lateral * lookAhead.distance;
            float aheadY = vertical * lookAhead.distance * lookAhead.verticalMultiplier;

            targetYaw = Mathf.Atan2(aheadX, focus) * Mathf.Rad2Deg * mul;
            targetPitch = -Mathf.Atan2(aheadY, focus) * Mathf.Rad2Deg * mul; // nach oben bewegen = nach oben schauen

            targetYaw = Mathf.Clamp(targetYaw, -lookAhead.maxAngle, lookAhead.maxAngle);
            targetPitch = Mathf.Clamp(targetPitch, -lookAhead.maxAngle, lookAhead.maxAngle);
        }

        float smoothTime = Mathf.Max(0.0001f, lookAhead.smoothness);
        lookYaw = Mathf.SmoothDamp(lookYaw, targetYaw, ref lookYawVel, smoothTime, Mathf.Infinity, dt);
        lookPitch = Mathf.SmoothDamp(lookPitch, targetPitch, ref lookPitchVel, smoothTime, Mathf.Infinity, dt);
    }

    // ------------------------------------------------------------------ 3) Federn
    private void StepSprings(float dt)
    {
        float w = Mathf.Max(0.1f, impact.recoverySpeed);
        float z = impact.damping;

        pitchSpring.Step(dt, w, z);
        yawSpring.Step(dt, w, z);
        rollSpring.Step(dt, w, z);
        dipSpring.Step(dt, w, z);
        fovSpring.Step(dt, Mathf.Max(0.1f, impact.fovPunchRecoverySpeed), z);
    }

    // ------------------------------------------------------------------ Ausgabe
    private void ApplyOutput()
    {
        float m = effectsEnabled ? 1f : 0f;
        float maxA = impact.maxAngle;

        float pitch = (Mathf.Clamp(pitchSpring.x, -maxA, maxA) + lookPitch) * m;
        float yaw = (Mathf.Clamp(yawSpring.x, -maxA, maxA) + lookYaw) * m;
        float rollTotal = (rollCurrent + Mathf.Clamp(rollSpring.x, -maxA, maxA)) * m;
        float dip = Mathf.Clamp(dipSpring.x, -impact.maxPositionDip, impact.maxPositionDip) * m;
        float fovTotal = CurrentBaseFov() + (fovAdd + fovSpring.x) * m;

        // Intern gilt Roll positiv = Kamera kippt nach rechts. In Unity kippt eine positive Z-Rotation die Kamera
        // aber nach links, deshalb wird das Vorzeichen hier umgedreht.
        camT.localRotation = baseLocalRotation * Quaternion.Euler(pitch, yaw, -rollTotal);

        Vector3 worldDown = -playerRoot.up;
        Vector3 localDown = camT.parent != null ? camT.parent.InverseTransformDirection(worldDown) : worldDown;
        camT.localPosition = baseLocalPosition + localDown * dip;

        cam.fieldOfView = Mathf.Clamp(fovTotal, fov.minFov, fov.maxFov);

        lastWrittenRotation = camT.localRotation;
        lastWrittenPosition = camT.localPosition;
        lastWrittenFov = cam.fieldOfView;
        hasWritten = true;
    }

    private static bool SameRotation(Quaternion a, Quaternion b)
    {
        return a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
    }
}