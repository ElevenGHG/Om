using System.Reflection;
using UnityEngine;
using CMF;

/// <summary>
/// Hocken für das CMF-Paket (Strg): Spieler wird kleiner und langsamer.
///
/// Dieses Script verwaltet außerdem die Körperhöhe (Collider, Modell, Kamera-Pivot)
/// für den Slide (CMFSlide), damit beide Scripts sich nicht in die Quere kommen.
///
/// Zusammenspiel mit CMFSlide (beide auf Strg):
/// - Sprintest du und drückst Strg  -> Slide
/// - Sonst                          -> Hocken
/// - Endet ein Slide, während Strg noch gehalten wird, gehst du nahtlos ins Hocken über.
/// </summary>
[DefaultExecutionOrder(10)] // läuft nach CMFSlide, damit dessen Input schon ausgewertet ist
[RequireComponent(typeof(Mover))]
[RequireComponent(typeof(AdvancedWalkerController))]
public class CMFCrouch : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private KeyCode crouchKey = KeyCode.LeftControl;
    [Tooltip("An: Taste wechselt zwischen Hocken und Stehen. Aus: Hocken nur solange die Taste gehalten wird.")]
    [SerializeField] private bool toggleMode = false;

    [Header("Hocken")]
    [Tooltip("Collider-Höhe beim Hocken im Verhältnis zur normalen Höhe")]
    [Range(0.3f, 1f)][SerializeField] private float crouchHeightRatio = 0.6f;
    [Tooltip("Multiplikator auf Lauf- und Sprint-Speed (Sprinten ist im Hocken nicht möglich)")]
    [Range(0.1f, 1f)][SerializeField] private float crouchSpeedMultiplier = 0.5f;

    [Header("Slide-Höhe (wird von CMFSlide benutzt)")]
    [Range(0.3f, 1f)][SerializeField] private float slideHeightRatio = 0.5f;

    [Header("Übergang & Visuals")]
    [Tooltip("Geschwindigkeit des optischen Übergangs (Verhältnis pro Sekunde)")]
    [SerializeField] private float heightTransitionSpeed = 6f;
    [Tooltip("Optisches Modell (Kind-Objekt mit Mesh/Animator, Pivot an den Füßen)")]
    [SerializeField] private Transform modelTransform;
    [Tooltip("Optional: Kamera-Pivot (Kind des Spielers), das beim Hocken/Sliden mit nach unten wandert")]
    [SerializeField] private Transform cameraPivot;
    [SerializeField, Range(0f, 1f)] private float cameraLowerFactor = 0.8f;
    [Tooltip("Layer, die das Aufstehen blockieren (Decken usw.)")]
    [SerializeField] private LayerMask headroomMask = ~0;

    [Header("Animator (optional)")]
    [SerializeField] private Animator animator;
    [SerializeField] private string crouchBoolName = "IsCrouching";

    // ------------------------------------------------------------------ Öffentlich
    public Transform ModelTransform => modelTransform;
    /// <summary>Spieler will hocken (Taste gehalten bzw. umgeschaltet).</summary>
    public bool IsCrouching => crouchIntent;
    /// <summary>Collider ist aktuell kleiner als normal (Hocken, Slide oder fehlender Platz zum Aufstehen).</summary>
    public bool IsLowered => colliderRatio < 0.999f;

    /// <summary>Wird von CMFSlide aufgerufen: Slide-Höhe an/aus.</summary>
    public void SetSlideLowered(bool lowered)
    {
        slideLowered = lowered;
    }

    // ------------------------------------------------------------------ Intern
    private Transform tr;
    private Mover mover;
    private AdvancedWalkerController walker;
    private CMFSlide slide;

    private bool crouchIntent;
    private bool toggled;
    private bool slideLowered;

    private float standHeight;
    private float colliderThickness;
    private float colliderRatio = 1f; // aktuelle Collider-Höhe (Verhältnis)
    private float visualRatio = 1f;   // aktuelle optische Höhe (Verhältnis)

    private bool speedModified;
    private float originalMovementSpeed;
    private float originalSprintSpeed;

    private Vector3 modelBaseScale = Vector3.one;
    private Vector3 cameraBaseLocalPos;

    private int crouchHash;
    private bool hasCrouchParam;

    private void Awake()
    {
        tr = transform;
        mover = GetComponent<Mover>();
        walker = GetComponent<AdvancedWalkerController>();
        slide = GetComponent<CMFSlide>(); // optional

        // Die Felder im Mover sind nicht public -> per Reflection auslesen
        standHeight = ReadMoverFloat("colliderHeight", 2f);
        colliderThickness = ReadMoverFloat("colliderThickness", 1f);

        if (modelTransform != null) modelBaseScale = modelTransform.localScale;
        if (cameraPivot != null) cameraBaseLocalPos = cameraPivot.localPosition;

        if (animator != null)
        {
            crouchHash = Animator.StringToHash(crouchBoolName);
            foreach (AnimatorControllerParameter p in animator.parameters)
                if (p.nameHash == crouchHash && p.type == AnimatorControllerParameterType.Bool)
                    hasCrouchParam = true;
        }
    }

    private void OnDisable()
    {
        RestoreSpeeds();
    }

    // ------------------------------------------------------------------ Update
    private void Update()
    {
        UpdateIntent();
        UpdateSpeedModifier();
        UpdateVisuals();
    }

    private void UpdateIntent()
    {
        bool sliding = slide != null && slide.IsSliding;
        bool slideClaimsKey = slide != null && slide.IsSlidePending; // Strg gehört gerade dem Slide

        bool previous = crouchIntent;

        if (toggleMode)
        {
            if (Input.GetKeyDown(crouchKey) && !slideClaimsKey && !sliding)
                toggled = !toggled;
            crouchIntent = toggled;
        }
        else
        {
            // Während des Slides gilt die gehaltene Taste schon als Hocken -> nahtloser Übergang danach
            crouchIntent = Input.GetKey(crouchKey) && (sliding || !slideClaimsKey);
        }

        if (hasCrouchParam && previous != crouchIntent)
            animator.SetBool(crouchHash, crouchIntent);
    }

    private void UpdateSpeedModifier()
    {
        // Solange gehockt wird oder der Collider noch klein ist (z. B. unter einer Decke), bleibt man langsam
        bool shouldModify = crouchIntent || (colliderRatio < 0.999f && !slideLowered);

        if (shouldModify && !speedModified)
        {
            originalMovementSpeed = walker.movementSpeed;
            originalSprintSpeed = walker.sprintSpeed;

            float crouchSpeed = originalMovementSpeed * crouchSpeedMultiplier;
            walker.movementSpeed = crouchSpeed;
            walker.sprintSpeed = crouchSpeed; // kein Sprint im Hocken
            speedModified = true;
        }
        else if (!shouldModify && speedModified)
        {
            RestoreSpeeds();
        }
    }

    private void RestoreSpeeds()
    {
        if (!speedModified || walker == null) return;

        walker.movementSpeed = originalMovementSpeed;
        walker.sprintSpeed = originalSprintSpeed;
        speedModified = false;
    }

    private void UpdateVisuals()
    {
        // Optik folgt weich dem Collider
        visualRatio = Mathf.MoveTowards(visualRatio, colliderRatio, heightTransitionSpeed * Time.deltaTime);

        if (modelTransform != null)
        {
            Vector3 s = modelBaseScale;
            s.y *= visualRatio;
            modelTransform.localScale = s;
        }

        if (cameraPivot != null)
        {
            float drop = (1f - visualRatio) * standHeight * cameraLowerFactor;
            cameraPivot.localPosition = cameraBaseLocalPos + Vector3.down * drop;
        }
    }

    // ------------------------------------------------------------------ FixedUpdate: Collider
    private void FixedUpdate()
    {
        float target = 1f;
        if (crouchIntent) target = Mathf.Min(target, crouchHeightRatio);
        if (slideLowered) target = Mathf.Min(target, slideHeightRatio);

        if (target < colliderRatio - 0.001f)
        {
            SetColliderRatio(target); // kleiner werden geht immer sofort
        }
        else if (target > colliderRatio + 0.001f && HasHeadroom(target))
        {
            SetColliderRatio(target); // größer werden nur, wenn Platz über dem Kopf ist
        }
    }

    private void SetColliderRatio(float ratio)
    {
        colliderRatio = ratio;
        mover.SetColliderHeight(standHeight * ratio);
    }

    private bool HasHeadroom(float targetRatio)
    {
        float radius = colliderThickness * 0.5f * 0.95f;
        float currentHeight = standHeight * colliderRatio;
        float targetHeight = standHeight * targetRatio;

        Vector3 origin = tr.position + tr.up * (currentHeight - radius);
        float distance = targetHeight - currentHeight;

        return !Physics.SphereCast(origin, radius, tr.up, out _, distance, headroomMask, QueryTriggerInteraction.Ignore);
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
    private float ReadMoverFloat(string fieldName, float fallback)
    {
        FieldInfo field = typeof(Mover).GetField(fieldName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field != null ? (float)field.GetValue(mover) : fallback;
    }
}