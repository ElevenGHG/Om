using UnityEngine;
using UnityEngine.UI;
using CMF;

/// <summary>
/// Speed Lines am Bildschirmrand.
///
/// - Baut zur Laufzeit selbst einen Overlay-Canvas mit Vollbild-RawImage und dem Shader "CMF/UI Speed Lines" auf
///   (kein manuelles Anlegen von Canvas, Image oder Material nötig).
/// - Die Stärke hängt von der Geschwindigkeit ab und wird durch Movement-Zustände (Slide, Dash, Grapple, Swing,
///   Wall Run ...) mindestens auf einen einstellbaren Wert gehoben.
/// - Dash löst einen kurzen Burst aus, der wieder ausklingt.
///
/// EINBAU: Script auf das Spieler-Objekt (zu Mover/Walker) legen und die Datei CMFSpeedLines.shader
/// ins Feld 'Speed Lines Shader' ziehen. Alle Zustands-Scripts (Slide, Dash ...) sind optional.
/// </summary>
[DisallowMultipleComponent]
public class CMFSpeedLines : MonoBehaviour
{
    [Header("Setup")]
    [Tooltip("Die Datei CMFSpeedLines.shader hier hineinziehen (so ist sie auch im Build enthalten)")]
    [SerializeField] private Shader speedLinesShader;
    [Tooltip("Sortierung des Overlay-Canvas. Negativ = hinter deinem HUD")]
    [SerializeField] private int sortingOrder = -10;
    [Tooltip("An/Aus für alle Speed Lines")]
    [SerializeField] private bool linesEnabled = true;

    [Header("Stärke nach Geschwindigkeit")]
    [Tooltip("Ab dieser Geschwindigkeit (m/s) erscheinen die Linien")]
    [SerializeField] private float minSpeed = 10f;
    [Tooltip("Bei dieser Geschwindigkeit (m/s) ist die maximale Stärke erreicht")]
    [SerializeField] private float maxSpeed = 30f;
    [Tooltip("Kurve: Geschwindigkeit (0 = Min, 1 = Max) -> Stärke (0-1)")]
    [SerializeField] private AnimationCurve speedCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Maximale Stärke durch Geschwindigkeit")]
    [Range(0f, 1f)][SerializeField] private float maxIntensity = 0.8f;
    [Tooltip("An: nur horizontale Geschwindigkeit zählt (Fallen löst dann keine Linien aus)")]
    [SerializeField] private bool ignoreVerticalSpeed = false;
    [Tooltip("Glättung der gemessenen Geschwindigkeit (höher = direkter)")]
    [SerializeField] private float velocitySmoothing = 10f;

    [Header("Mindest-Stärke pro Movement (0 = nur Geschwindigkeit)")]
    [Range(0f, 1f)][SerializeField] private float sprintMin = 0f;
    [Range(0f, 1f)][SerializeField] private float slideMin = 0.4f;
    [Range(0f, 1f)][SerializeField] private float wallRunMin = 0.3f;
    [Range(0f, 1f)][SerializeField] private float climbMin = 0f;
    [Range(0f, 1f)][SerializeField] private float grappleMin = 0.35f;
    [Range(0f, 1f)][SerializeField] private float swingMin = 0.3f;

    [Header("Dash-Burst")]
    [Range(0f, 1f)][SerializeField] private float dashBurst = 1f;
    [Tooltip("So lange (s) klingt der Dash-Burst aus")]
    [SerializeField] private float dashBurstDuration = 0.35f;

    [Header("Übergänge")]
    [Tooltip("Wie schnell die Linien einblenden (höher = schneller)")]
    [SerializeField] private float fadeInSpeed = 8f;
    [Tooltip("Wie schnell die Linien ausblenden (kleiner = weicher)")]
    [SerializeField] private float fadeOutSpeed = 3f;

    [Header("Aussehen")]
    [SerializeField] private Color lineColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Wie groß die freie Mitte ist (0 = Linien bis zur Mitte, 1 = nur ganz außen)")]
    [Range(0f, 1.5f)][SerializeField] private float innerRadius = 0.45f;
    [Tooltip("Wie weich die Linien nach innen auslaufen")]
    [Range(0.01f, 1f)][SerializeField] private float radialSoftness = 0.35f;
    [Range(10f, 300f)][SerializeField] private float lineCount = 90f;
    [Range(0.05f, 1f)][SerializeField] private float lineThickness = 0.45f;
    [Range(0f, 1f)][SerializeField] private float lineSoftness = 0.5f;
    [Tooltip("Anteil der Linien, die gleichzeitig sichtbar sind")]
    [Range(0f, 1f)][SerializeField] private float lineDensity = 0.45f;
    [Tooltip("Wie oft sich das Linienmuster ändert (flackert)")]
    [SerializeField] private float flickerSpeed = 14f;
    [SerializeField] private float scrollSpeed = 4f;
    [Tooltip("Wie stark die Linien nach außen 'rauschen' (0 = gleichmäßig)")]
    [Range(0f, 1f)][SerializeField] private float streakAmount = 0.5f;

    // ------------------------------------------------------------------ Intern
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
    private static readonly int SoftnessId = Shader.PropertyToID("_Softness");
    private static readonly int LineCountId = Shader.PropertyToID("_LineCount");
    private static readonly int LineThicknessId = Shader.PropertyToID("_LineThickness");
    private static readonly int LineSoftnessId = Shader.PropertyToID("_LineSoftness");
    private static readonly int LineDensityId = Shader.PropertyToID("_LineDensity");
    private static readonly int FlickerSpeedId = Shader.PropertyToID("_FlickerSpeed");
    private static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
    private static readonly int StreakAmountId = Shader.PropertyToID("_StreakAmount");

    private Transform tr;
    private AdvancedWalkerController walker;
    private CMFSlide slide;
    private CMFDashing dash;
    private CMFGrappling grapple;
    private CMFSwinging swing;
    private CMFClimbing climb;
    private CMFWallRun wallRun;
    private CMFPlatformRider rider;

    private GameObject canvasObject;
    private RawImage image;
    private Material material;

    private Vector3 lastPosition;
    private Vector3 rawVelocity;
    private Vector3 smoothVelocity;
    private float rawSpeed;

    private float intensity;
    private float dashPulse;
    private bool prevDashing;

    private void Awake()
    {
        tr = transform;
        walker = GetComponent<AdvancedWalkerController>();
        slide = GetComponent<CMFSlide>();
        dash = GetComponent<CMFDashing>();
        grapple = GetComponent<CMFGrappling>();
        swing = GetComponent<CMFSwinging>();
        climb = GetComponent<CMFClimbing>();
        wallRun = GetComponent<CMFWallRun>();
        rider = GetComponent<CMFPlatformRider>();

        lastPosition = tr.position;

        if (speedLinesShader == null) speedLinesShader = Shader.Find("CMF/UI Speed Lines");
        if (speedLinesShader == null)
        {
            Debug.LogError("CMFSpeedLines: Shader nicht gefunden. Die Datei CMFSpeedLines.shader ins Feld 'Speed Lines Shader' ziehen.", this);
            enabled = false;
            return;
        }

        BuildOverlay();
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
        if (material != null) Destroy(material);
    }

    private void BuildOverlay()
    {
        material = new Material(speedLinesShader) { name = "CMF SpeedLines (Instance)" };

        canvasObject = new GameObject("CMF SpeedLines Canvas");
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        GameObject imageObject = new GameObject("Lines");
        imageObject.transform.SetParent(canvasObject.transform, false);

        image = imageObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.material = material;
        image.color = Color.white;

        RectTransform rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        image.enabled = false;
    }

    // ------------------------------------------------------------------ Geschwindigkeit (Physik-Takt)
    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        // Relativ zur Plattform: Wer ruhig auf einer fahrenden Plattform steht, löst keine Speed Lines aus
        Vector3 v = (tr.position - lastPosition) / dt - (rider != null ? rider.PlatformVelocity : Vector3.zero);
        lastPosition = tr.position;

        if (v.magnitude > 200f) v = Vector3.zero; // Teleport/Respawn ignorieren
        rawVelocity = v;
        rawSpeed = v.magnitude;
    }

    // ------------------------------------------------------------------ Darstellung
    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        smoothVelocity = Vector3.Lerp(smoothVelocity, rawVelocity, 1f - Mathf.Exp(-velocitySmoothing * dt));

        float target = linesEnabled ? ComputeTarget(dt) : 0f;

        float rate = target > intensity ? fadeInSpeed : fadeOutSpeed;
        intensity = Mathf.Lerp(intensity, target, 1f - Mathf.Exp(-rate * dt));

        bool visible = intensity > 0.003f;
        if (image.enabled != visible) image.enabled = visible;
        if (!visible) return;

        ApplyMaterial();
    }

    private float ComputeTarget(float dt)
    {
        Vector3 v = smoothVelocity;
        if (ignoreVerticalSpeed) v = Vector3.ProjectOnPlane(v, tr.up);

        float t = Mathf.Clamp01(Mathf.InverseLerp(minSpeed, maxSpeed, v.magnitude));
        float target = speedCurve.Evaluate(t) * maxIntensity;

        // Movement-Zustände heben die Stärke auf einen Mindestwert
        bool sliding = slide != null && slide.IsSliding;
        bool dashing = dash != null && dash.IsDashing;
        bool grappleFlight = grapple != null && grapple.IsGrappling() && rawSpeed > 2f;
        bool swinging = swing != null && swing.IsSwinging;
        bool climbing = climb != null && climb.IsClimbing;
        bool wallRunning = wallRun != null && wallRun.IsWallRunning;
        bool sprinting = walker != null && walker.enabled && Input.GetKey(walker.sprintKey)
                         && Vector3.ProjectOnPlane(smoothVelocity, tr.up).magnitude > walker.movementSpeed * 1.15f;

        if (sprinting) target = Mathf.Max(target, sprintMin);
        if (sliding) target = Mathf.Max(target, slideMin);
        if (wallRunning) target = Mathf.Max(target, wallRunMin);
        if (climbing) target = Mathf.Max(target, climbMin);
        if (grappleFlight) target = Mathf.Max(target, grappleMin);
        if (swinging) target = Mathf.Max(target, swingMin);

        // Dash-Burst: beim Start voll, dann ausklingend
        if (dashing && !prevDashing) dashPulse = 1f;
        prevDashing = dashing;

        if (dashPulse > 0f)
        {
            dashPulse = Mathf.MoveTowards(dashPulse, 0f, dt / Mathf.Max(0.01f, dashBurstDuration));
            target = Mathf.Max(target, dashBurst * dashPulse * dashPulse);
        }

        return Mathf.Clamp01(target);
    }

    private void ApplyMaterial()
    {
        material.SetFloat(IntensityId, intensity);
        material.SetColor(ColorId, lineColor);
        material.SetFloat(InnerRadiusId, innerRadius);
        material.SetFloat(SoftnessId, radialSoftness);
        material.SetFloat(LineCountId, lineCount);
        material.SetFloat(LineThicknessId, lineThickness);
        material.SetFloat(LineSoftnessId, lineSoftness);
        material.SetFloat(LineDensityId, lineDensity);
        material.SetFloat(FlickerSpeedId, flickerSpeed);
        material.SetFloat(ScrollSpeedId, scrollSpeed);
        material.SetFloat(StreakAmountId, streakAmount);
    }

    /// <summary>Optional von außen: Speed Lines kurz auslösen (0-1).</summary>
    public void Pulse(float strength)
    {
        dashPulse = Mathf.Max(dashPulse, Mathf.Clamp01(strength));
    }
}