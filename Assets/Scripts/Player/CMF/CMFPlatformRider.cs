using System;
using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Nimmt den Spieler mit bewegten Plattformen (CMFMovingPlatform) mit. Zentrale Stelle für ALLE Movement-Scripts:
/// Slide, Crouch, Dash, Klettern, Wall Run, Grapple und Swing müssen nichts über Plattformen wissen.
///
/// WIE ES FUNKTIONIERT
/// 1. Dieses Script läuft im Physik-Takt NACH allen Movement-Scripts (Execution Order 200). Die Movement-Scripts
///    setzen ihre Geschwindigkeit wie gewohnt (relativ zum Untergrund).
/// 2. Danach addiert dieses Script die Geschwindigkeit hinzu, mit der sich der Kontaktpunkt auf der Plattform in
///    diesem Physik-Schritt bewegt (inkl. Drehung auf dem Kreisbogen). Die Plattform hat ihre Pose für diesen Schritt
///    vorher festgelegt (Execution Order -200). Dadurch bewegen sich Spieler und Plattform exakt gleich.
/// 3. Kontakt = Boden unter den Füßen (Mover), oder beim Klettern / Wall Run die Wand, an der man hängt.
/// 4. Verlässt man die Plattform (Sprung, Abgrund, Wand-Ende), bleibt der Plattform-Schwung als Momentum erhalten.
///
/// KEIN MITNEHMEN (der Schwung wird stattdessen direkt in der Fähigkeit gehalten):
/// - Während des Swingens und während des Grapple-Flugs. Beide arbeiten in Welt-Koordinaten.
///
/// EINBAU: Script auf das Spieler-Objekt (zu Mover und Walker). Der Rigidbody sollte auf 'Interpolate' stehen
/// (wird standardmäßig automatisch gesetzt).
/// </summary>
[DefaultExecutionOrder(200)] // nach allen Movement-Scripts
[DisallowMultipleComponent]
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
[RequireComponent(typeof(Rigidbody))]
public class CMFPlatformRider : MonoBehaviour
{
    [Header("Mitnahme")]
    [Tooltip("Master-Schalter: aus = Spieler wird nicht mehr von Plattformen mitgenommen")]
    [SerializeField] private bool carryEnabled = true;
    [Tooltip("Dreht den Spieler (und damit die Kamera) mit drehenden Plattformen mit")]
    [SerializeField] private bool carryRotation = true;

    [Header("Verlassen der Plattform")]
    [Tooltip("Wie viel vom Plattform-Schwung beim Verlassen als Momentum bleibt (0 = Spieler bleibt stehen, 1 = voller Schwung)")]
    [SerializeField, Range(0f, 1f)] private float inheritMomentum = 1f;
    [Tooltip("An: Auch der senkrechte Schwung (Aufzug) wird mitgenommen")]
    [SerializeField] private bool inheritVertical = true;
    [Tooltip("So lange (s) zählt ein kurzer Verlust des Bodenkontakts (Bodenwelle, Kante, Sprung-Start) noch als 'auf der Plattform'")]
    [SerializeField] private float detachGrace = 0.1f;

    [Header("Physik")]
    [Tooltip("Setzt den Rigidbody des Spielers auf 'Interpolate', damit Spieler und Plattform gleich weich laufen")]
    [SerializeField] private bool forceInterpolation = true;
    [Tooltip("Nur für den Notfall: Layer für den eigenen Boden-Strahl, falls der Mover keinen Boden-Collider liefert")]
    [SerializeField] private LayerMask fallbackGroundMask = ~0;

    // ------------------------------------------------------------------ Öffentlich
    /// <summary>
    /// Geschwindigkeit, die im letzten Physik-Schritt zusätzlich zur Bewegung des Spielers durch die Plattform
    /// addiert wurde. Scripts, die die tatsächlich zurückgelegte Strecke prüfen (Hindernis-Erkennung), ziehen
    /// diesen Wert ab.
    /// </summary>
    public Vector3 PlatformVelocity => platformVelocity;
    public CMFMovingPlatform CurrentPlatform => current;
    public bool IsOnPlatform => current != null;

    // ------------------------------------------------------------------ Intern
    private static readonly RaycastHit[] HitBuffer = new RaycastHit[8];

    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private Rigidbody rb;
    private CMFSlide slide;
    private CMFClimbing climb;
    private CMFWallRun wallRun;
    private CMFSwinging swing;
    private CMFGrappling grapple;

    private Func<Collider> groundColliderGetter;

    private CMFMovingPlatform current;
    private Vector3 platformVelocity;
    private float graceTimer;

    private Collider cachedCollider;
    private CMFMovingPlatform cachedPlatform;

    private Vector3 BodyVelocity
    {
#if UNITY_6000_0_OR_NEWER
        get { return rb.linearVelocity; }
        set { rb.linearVelocity = value; }
#else
        get { return rb.velocity; }
        set { rb.velocity = value; }
#endif
    }

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        rb = GetComponent<Rigidbody>();
        slide = GetComponent<CMFSlide>();
        climb = GetComponent<CMFClimbing>();
        wallRun = GetComponent<CMFWallRun>();
        swing = GetComponent<CMFSwinging>();
        grapple = GetComponent<CMFGrappling>();

        if (forceInterpolation && rb.interpolation != RigidbodyInterpolation.Interpolate)
            rb.interpolation = RigidbodyInterpolation.Interpolate;

        // Boden-Collider vom Mover holen (Methode per Delegate, damit es auch bei abweichenden CMF-Versionen kompiliert)
        MethodInfo method = typeof(Mover).GetMethod("GetGroundCollider", BindingFlags.Instance | BindingFlags.Public);
        if (method != null && method.ReturnType == typeof(Collider) && method.GetParameters().Length == 0)
            groundColliderGetter = (Func<Collider>)Delegate.CreateDelegate(typeof(Func<Collider>), mover, method);
    }

    private void OnDisable()
    {
        if (current != null) current.RiderLeft();
        current = null;
        platformVelocity = Vector3.zero;
    }

    // ------------------------------------------------------------------ Physik-Takt
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        bool carryAllowed = carryEnabled && IsCarryAllowed();

        // 1) Kontakt bestimmen (Boden oder Wand)
        CMFMovingPlatform contact = carryAllowed ? FindPlatform(GetContactCollider()) : null;

        // 2) Kurzen Kontaktverlust überbrücken (Bodenwelle, Sprung-Start), damit nichts ruckelt
        if (contact != null)
        {
            graceTimer = 0f;
        }
        else if (current != null && carryAllowed)
        {
            graceTimer += dt;
            if (graceTimer < detachGrace) contact = current;
        }

        // 3) Plattform-Wechsel behandeln (Betreten, Verlassen, Schwung mitnehmen)
        if (contact != current) SwitchPlatform(contact);

        if (current == null)
        {
            platformVelocity = Vector3.zero;
            return;
        }

        ApplyCarry(dt);
    }

    /// <summary>Mitnahme ist nicht erlaubt, wenn eine Fähigkeit in Welt-Koordinaten arbeitet (Swing, Grapple-Flug).</summary>
    private bool IsCarryAllowed()
    {
        if (swing != null && swing.IsSwinging) return false;
        if (grapple != null && grapple.IsFlying) return false;
        return true;
    }

    /// <summary>Womit hat der Spieler gerade Kontakt: Wand (Klettern, Wall Run) vor Boden.</summary>
    private Collider GetContactCollider()
    {
        if (climb != null && climb.IsClimbing) return climb.CurrentWallCollider;
        if (wallRun != null && wallRun.IsWallRunning) return wallRun.CurrentWallCollider;
        if (mover.IsGrounded()) return GetGroundCollider();
        return null;
    }

    private Collider GetGroundCollider()
    {
        if (groundColliderGetter != null) return groundColliderGetter();

        // Notfall: eigener Strahl nach unten, eigene Collider werden ignoriert
        Vector3 origin = tr.position + tr.up * 0.5f;
        int count = Physics.RaycastNonAlloc(origin, -tr.up, HitBuffer, 1.5f, fallbackGroundMask, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        Collider result = null;
        for (int i = 0; i < count; i++)
        {
            Collider c = HitBuffer[i].collider;
            if (c == null || c.transform.IsChildOf(tr)) continue;
            if (HitBuffer[i].distance < best)
            {
                best = HitBuffer[i].distance;
                result = c;
            }
        }
        return result;
    }

    private CMFMovingPlatform FindPlatform(Collider c)
    {
        if (c == null) return null;
        if (c == cachedCollider) return cachedPlatform;

        cachedCollider = c;
        cachedPlatform = c.GetComponentInParent<CMFMovingPlatform>();
        return cachedPlatform;
    }

    private void SwitchPlatform(CMFMovingPlatform next)
    {
        CMFMovingPlatform previous = current;
        current = next;
        graceTimer = 0f;

        if (previous != null) previous.RiderLeft();
        if (next != null) next.RiderEntered();

        // Plattform wirklich verlassen (nicht nur auf eine andere gewechselt): Schwung mitnehmen
        if (previous != null && next == null && inheritMomentum > 0f && walker.enabled)
        {
            Vector3 inherit = platformVelocity * inheritMomentum;
            if (!inheritVertical) inherit = Vector3.ProjectOnPlane(inherit, tr.up);

            walker.AddMomentum(inherit); // für die kommenden Schritte
            BodyVelocity += inherit;     // für diesen Schritt (sonst fehlt er einmal)
        }
    }

    private void ApplyCarry(float dt)
    {
        // Verschiebung des Kontaktpunkts auf der Plattform in diesem Physik-Schritt
        Vector3 displacement = current.GetStepDisplacement(tr.position);
        Vector3 velocity = displacement / dt;

        // Die Movement-Scripts haben ihre Geschwindigkeit in diesem Schritt bereits gesetzt: Plattform dazuaddieren
        BodyVelocity += velocity;
        platformVelocity = velocity;

        // Drehende Plattform: Spieler und Kamera drehen mit
        if (carryRotation)
        {
            float yaw = current.GetStepYaw(tr.up);
            if (Mathf.Abs(yaw) > 0.001f)
            {
                Quaternion rotation = Quaternion.AngleAxis(yaw, tr.up);
                rb.MoveRotation(rotation * rb.rotation);

                if (slide != null) slide.ApplyCarriedRotation(rotation);
            }
        }
    }
}