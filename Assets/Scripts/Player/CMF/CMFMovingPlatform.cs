using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bewegte Plattform / bewegtes Objekt für das CMF-Movement-System (eigenes Script, nutzt nichts von CMF).
///
/// BEWEGUNG (alles im Physik-Takt, kinematischer Rigidbody mit Interpolation = ruckelfrei):
/// - Waypoints:  fährt Punkte ab (PingPong, Loop oder Once), mit Wartezeit und weichem Anfahren/Abbremsen
/// - Oscillate:  schwingt sinusförmig entlang einer Achse (Aufzug, Pendel-Plattform)
/// - SpinOnly:   nur Drehung (Drehscheibe, Zahnrad)
/// - External:   bewegt sich nicht selbst, sondern wird von Animator, einem anderen Script oder Physik bewegt;
///               die Bewegung wird nur gemessen
/// Zusätzlich zu jeder Art kann eine Drehung (spinSpeed) laufen.
///
/// AKTIVIERUNG: Always (läuft immer), WhenRidden (läuft nur, solange der Spieler draufsteht/dranhängt)
/// oder Manual (SetActive / Toggle aus eigenen Scripts, z. B. Schalter).
///
/// ZUSAMMENSPIEL: CMFPlatformRider (am Spieler) fragt pro Physik-Schritt ab, wie sich ein Punkt auf dieser
/// Plattform bewegen wird (GetStepDisplacement / GetStepYaw) und nimmt den Spieler exakt mit.
///
/// EINBAU: Script auf das Plattform-Objekt (mit Collider). Der Rigidbody wird automatisch hinzugefügt.
/// Waypoints sind normale Objekte in der Szene (Transform-Liste); ihre Positionen werden beim Start gelesen.
/// </summary>
[DefaultExecutionOrder(-200)] // vor allen Spieler-Scripts, damit die Plattform-Pose für den Schritt feststeht
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class CMFMovingPlatform : MonoBehaviour
{
    public enum MotionType { Waypoints, Oscillate, SpinOnly, External }
    public enum LoopMode { PingPong, Loop, Once }
    public enum ActivationMode { Always, WhenRidden, Manual }

    [Header("Bewegung")]
    [Tooltip("Waypoints = Punkte abfahren, Oscillate = hin und her schwingen, SpinOnly = nur drehen, " +
             "External = wird von Animator/anderem Script bewegt (nur messen)")]
    [SerializeField] private MotionType motion = MotionType.Waypoints;
    [Tooltip("Always = läuft immer, WhenRidden = nur solange der Spieler drauf ist, Manual = per SetActive/Toggle")]
    [SerializeField] private ActivationMode activation = ActivationMode.Always;
    [Tooltip("Nur bei Manual: Plattform startet aktiv")]
    [SerializeField] private bool startActive = true;

    [Header("Waypoints")]
    [Tooltip("Punkte (leere Objekte in der Szene), die abgefahren werden. Nicht als Kind der Plattform anlegen")]
    [SerializeField] private Transform[] waypoints;
    [Tooltip("An: Die Startposition der Plattform ist der erste Punkt des Weges")]
    [SerializeField] private bool includeStartPosition = true;
    [SerializeField] private LoopMode loopMode = LoopMode.PingPong;
    [Tooltip("Geschwindigkeit (m/s) entlang des Weges")]
    [SerializeField] private float speed = 3f;
    [Tooltip("Wartezeit (s) an jedem Punkt")]
    [SerializeField] private float waitTime = 1f;
    [Tooltip("An: Weiches Anfahren und Abbremsen an jedem Punkt")]
    [SerializeField] private bool smoothEnds = true;

    [Header("Oscillate")]
    [SerializeField] private Vector3 oscillateAxis = Vector3.up;
    [Tooltip("An: Achse relativ zur Start-Rotation der Plattform")]
    [SerializeField] private bool oscillateInLocalSpace = false;
    [Tooltip("Ausschlag in Metern nach jeder Seite")]
    [SerializeField] private float amplitude = 2f;
    [Tooltip("Dauer (s) für eine volle Schwingung")]
    [SerializeField] private float period = 4f;
    [Tooltip("Startphase in Grad")]
    [SerializeField] private float phase = 0f;

    [Header("Drehung (zusätzlich zu jeder Bewegungsart)")]
    [Tooltip("Drehgeschwindigkeit in Grad pro Sekunde je Achse")]
    [SerializeField] private Vector3 spinSpeed = Vector3.zero;
    [Tooltip("An: Drehung um die eigenen Achsen. Aus: um die Welt-Achsen")]
    [SerializeField] private bool spinInLocalSpace = true;

    // ------------------------------------------------------------------ Öffentlich
    /// <summary>Läuft die Plattform gerade (abhängig vom Aktivierungsmodus)?</summary>
    public bool IsRunning
    {
        get
        {
            switch (activation)
            {
                case ActivationMode.WhenRidden: return riderCount > 0;
                case ActivationMode.Manual: return manualActive;
                default: return true;
            }
        }
    }

    public int RiderCount => riderCount;

    /// <summary>Nur bei Manual: Plattform an/aus schalten (z. B. von einem Schalter).</summary>
    public void SetActive(bool active) { manualActive = active; }
    public void Toggle() { manualActive = !manualActive; }

    /// <summary>Vom CMFPlatformRider aufgerufen.</summary>
    public void RiderEntered() { riderCount++; }
    public void RiderLeft() { riderCount = Mathf.Max(0, riderCount - 1); }

    /// <summary>
    /// Verschiebung (Welt), die ein Punkt, der gerade fest auf der Plattform sitzt, im aktuellen Physik-Schritt
    /// erfährt. Berücksichtigt Bewegung UND Drehung der Plattform (Punkt wandert auf dem Kreisbogen).
    /// </summary>
    public Vector3 GetStepDisplacement(Vector3 worldPoint)
    {
        Vector3 local = Quaternion.Inverse(stepOldRot) * (worldPoint - stepOldPos);
        Vector3 moved = stepNewPos + stepNewRot * local;
        return moved - worldPoint;
    }

    /// <summary>Drehung (Grad) der Plattform im aktuellen Physik-Schritt um die angegebene Hoch-Achse.</summary>
    public float GetStepYaw(Vector3 up)
    {
        Quaternion delta = stepNewRot * Quaternion.Inverse(stepOldRot);
        delta.ToAngleAxis(out float angle, out Vector3 axis);

        if (angle < 0.0001f || float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return 0f;
        if (angle > 180f) angle -= 360f;

        return angle * Vector3.Dot(axis.normalized, up);
    }

    // ------------------------------------------------------------------ Intern
    private Rigidbody rb;
    private Transform tr;

    private Vector3[] points;
    private int segFrom;
    private int segTo = 1;
    private int dir = 1;
    private float segT;
    private float segLength;
    private float waitTimer;
    private bool finished;

    private Vector3 startPosition;
    private Quaternion startRotation;
    private float oscTime;

    private bool manualActive;
    private int riderCount;

    // Pose am Anfang und am Ende des aktuellen Physik-Schritts
    private Vector3 stepOldPos;
    private Vector3 stepNewPos;
    private Quaternion stepOldRot = Quaternion.identity;
    private Quaternion stepNewRot = Quaternion.identity;

    // Nur für External
    private Vector3 lastObservedPos;
    private Quaternion lastObservedRot;
    private bool hasObserved;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        tr = transform;

        if (motion != MotionType.External)
        {
            // Plattform wird per MovePosition/MoveRotation bewegt -> kinematisch und interpoliert
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        startPosition = rb.position;
        startRotation = rb.rotation;
        manualActive = startActive;

        stepOldPos = stepNewPos = startPosition;
        stepOldRot = stepNewRot = startRotation;

        if (motion == MotionType.Waypoints) BuildPath();
    }

    private void BuildPath()
    {
        List<Vector3> list = new List<Vector3>();
        if (includeStartPosition) list.Add(startPosition);

        if (waypoints != null)
        {
            foreach (Transform w in waypoints)
                if (w != null) list.Add(w.position);
        }

        points = list.ToArray();
        if (points.Length < 2) return;

        // Ohne Start-Punkt beginnt die Plattform am ersten Waypoint
        if (!includeStartPosition)
        {
            rb.position = points[0];
            tr.position = points[0];
            startPosition = points[0];
            stepOldPos = stepNewPos = points[0];
        }

        segFrom = 0;
        segTo = 1;
        dir = 1;
        segT = 0f;
        segLength = Vector3.Distance(points[segFrom], points[segTo]);
    }

    // ------------------------------------------------------------------ Bewegung im Physik-Takt
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        if (motion == MotionType.External)
        {
            StepExternal();
            return;
        }

        Vector3 oldPos = rb.position;
        Quaternion oldRot = rb.rotation;
        Vector3 newPos = oldPos;
        Quaternion newRot = oldRot;

        if (IsRunning)
        {
            if (motion == MotionType.Waypoints) newPos = StepWaypoints(dt, oldPos);
            else if (motion == MotionType.Oscillate) newPos = StepOscillate(dt);

            if (spinSpeed != Vector3.zero)
            {
                Quaternion delta = Quaternion.Euler(spinSpeed * dt);
                newRot = spinInLocalSpace ? oldRot * delta : delta * oldRot;
            }
        }

        rb.MovePosition(newPos);
        rb.MoveRotation(newRot);

        // Für den Rider: Pose vor und nach diesem Schritt
        stepOldPos = oldPos;
        stepNewPos = newPos;
        stepOldRot = oldRot;
        stepNewRot = newRot;
    }

    private Vector3 StepWaypoints(float dt, Vector3 currentPos)
    {
        if (points == null || points.Length < 2 || finished) return currentPos;

        if (waitTimer > 0f)
        {
            waitTimer -= dt;
            return currentPos;
        }

        float duration = Mathf.Max(0.01f, segLength / Mathf.Max(0.01f, speed));
        segT += dt / duration;

        if (segT >= 1f)
        {
            Vector3 arrived = points[segTo];
            AdvanceSegment();
            waitTimer = waitTime;
            return arrived;
        }

        float e = smoothEnds ? segT * segT * (3f - 2f * segT) : segT;
        return Vector3.Lerp(points[segFrom], points[segTo], e);
    }

    private void AdvanceSegment()
    {
        int last = points.Length - 1;

        switch (loopMode)
        {
            case LoopMode.PingPong:
                segFrom = segTo;
                if (dir > 0)
                {
                    if (segTo >= last) { dir = -1; segTo = segFrom - 1; }
                    else segTo = segFrom + 1;
                }
                else
                {
                    if (segTo <= 0) { dir = 1; segTo = segFrom + 1; }
                    else segTo = segFrom - 1;
                }
                break;

            case LoopMode.Loop:
                segFrom = segTo;
                segTo = (segTo + 1) % points.Length;
                break;

            case LoopMode.Once:
                if (segTo >= last)
                {
                    finished = true;
                    return;
                }
                segFrom = segTo;
                segTo = segFrom + 1;
                break;
        }

        segT = 0f;
        segLength = Vector3.Distance(points[segFrom], points[segTo]);
    }

    private Vector3 StepOscillate(float dt)
    {
        oscTime += dt;

        float angle = (oscTime / Mathf.Max(0.01f, period)) * Mathf.PI * 2f + phase * Mathf.Deg2Rad;
        Vector3 axis = oscillateAxis.sqrMagnitude > 0.0001f ? oscillateAxis.normalized : Vector3.up;
        if (oscillateInLocalSpace) axis = startRotation * axis;

        return startPosition + axis * (Mathf.Sin(angle) * amplitude);
    }

    /// <summary>
    /// External: Die Plattform wird von außen bewegt. Die letzte Bewegung wird als Bewegung des
    /// kommenden Schritts angenommen (gleichmäßige Bewegung wird dadurch exakt mitgenommen).
    /// Für Animator-Plattformen: Update Mode auf 'Animate Physics' stellen.
    /// </summary>
    private void StepExternal()
    {
        Vector3 pos = tr.position;
        Quaternion rot = tr.rotation;

        if (!hasObserved)
        {
            lastObservedPos = pos;
            lastObservedRot = rot;
            hasObserved = true;
        }

        Vector3 delta = pos - lastObservedPos;
        Quaternion deltaRot = rot * Quaternion.Inverse(lastObservedRot);

        stepOldPos = pos;
        stepNewPos = pos + delta;
        stepOldRot = rot;
        stepNewRot = deltaRot * rot;

        lastObservedPos = pos;
        lastObservedRot = rot;
    }

    // ------------------------------------------------------------------ Editor
    private void OnValidate()
    {
        speed = Mathf.Max(0.01f, speed);
        period = Mathf.Max(0.01f, period);
        waitTime = Mathf.Max(0f, waitTime);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3[] path = null;

        if (Application.isPlaying && points != null)
        {
            path = points;
        }
        else if (motion == MotionType.Waypoints)
        {
            List<Vector3> list = new List<Vector3>();
            if (includeStartPosition) list.Add(transform.position);
            if (waypoints != null)
                foreach (Transform w in waypoints)
                    if (w != null) list.Add(w.position);
            path = list.ToArray();
        }

        if (path != null && path.Length > 0)
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < path.Length; i++)
            {
                Gizmos.DrawWireSphere(path[i], 0.25f);
                if (i > 0) Gizmos.DrawLine(path[i - 1], path[i]);
            }
            if (loopMode == LoopMode.Loop && path.Length > 2)
                Gizmos.DrawLine(path[path.Length - 1], path[0]);
        }

        if (motion == MotionType.Oscillate)
        {
            Vector3 axis = oscillateAxis.sqrMagnitude > 0.0001f ? oscillateAxis.normalized : Vector3.up;
            Vector3 origin = Application.isPlaying ? startPosition : transform.position;
            Quaternion rot = Application.isPlaying ? startRotation : transform.rotation;
            if (oscillateInLocalSpace) axis = rot * axis;

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin - axis * amplitude, origin + axis * amplitude);
            Gizmos.DrawWireSphere(origin - axis * amplitude, 0.2f);
            Gizmos.DrawWireSphere(origin + axis * amplitude, 0.2f);
        }
    }
}