using UnityEngine;

/// <summary>
/// Projektil mit kontinuierlicher SphereCast-Trefferprüfung.
/// Ignoriert den Besitzer (inkl. aller Child-Collider) und befreundete Ziele
/// (siehe ShotUtility.FriendlyFire).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Bullet : MonoBehaviour
{
    // Wird einmal gesucht und geteilt. Ein Prefab kann keine Szenen-Referenz speichern,
    // ohne Cache würde sonst jedes Projektil die Szene durchsuchen.
    private static Hitmarker sceneHitmarker;

    // Wiederverwendeter Puffer für die Trefferprüfung (kein Garbage pro Frame).
    private static readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    [Header("UI")]
    public Hitmarker hitmarker;

    [Header("Bullet Hole")]
    public GameObject impactPrefab;
    [Min(0f)] public float impactLifetime = 10f;

    [Header("Bullet Settings")]
    [Min(0.1f)] public float speed = 60f;
    [Min(0.1f)] public float lifeTime = 5f;
    [Min(0.001f)] public float hitRadius = 0.08f;

    private float damage;
    private Vector3 targetPoint;
    private Rigidbody rb;
    private Transform owner;
    private Shooter shooter;
    private bool initialized;
    private bool hasHit;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Die Bewegung und Trefferprüfung erfolgen manuell in FixedUpdate.
        rb.useGravity = false;
        rb.isKinematic = true;
    }

    /// <summary>
    /// Initialisiert das Projektil mit Ziel, Schaden, Besitzer und Schützentyp.
    /// </summary>
    public void Initialize(
        Vector3 target,
        float bulletDamage,
        Transform bulletOwner,
        Shooter bulletShooter)
    {
        targetPoint = target;
        damage = bulletDamage;
        owner = bulletOwner;
        shooter = bulletShooter;
        initialized = true;

        Destroy(gameObject, lifeTime);
    }

    private void FixedUpdate()
    {
        if (!initialized || hasHit)
            return;

        Vector3 position = rb.position;
        Vector3 toTarget = targetPoint - position;
        float remainingDistance = toTarget.magnitude;

        // Zielpunkt erreicht, ohne etwas zu treffen (z. B. Schuss ins Leere).
        if (remainingDistance <= hitRadius)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 direction = toTarget / remainingDistance;

        // Nie über den Zielpunkt hinausfliegen.
        float travelDistance = Mathf.Min(
            speed * Time.fixedDeltaTime,
            remainingDistance);

        if (TryFindHit(position, direction, travelDistance, out RaycastHit hit))
        {
            HandleHit(hit);
            return;
        }

        rb.MovePosition(position + direction * travelDistance);
    }

    /// <summary>
    /// Sucht den nächsten gültigen Treffer auf dem Flugweg.
    /// Besitzer und befreundete Ziele werden übersprungen.
    /// </summary>
    private bool TryFindHit(
        Vector3 origin,
        Vector3 direction,
        float distance,
        out RaycastHit result)
    {
        int count = Physics.SphereCastNonAlloc(
            origin,
            hitRadius,
            direction,
            hitBuffer,
            distance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        result = default;
        float nearestDistance = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = hitBuffer[i];

            // Günstige Prüfung zuerst, teure Komponenten-Suche zuletzt.
            if (candidate.distance >= nearestDistance)
                continue;

            Collider candidateCollider = candidate.collider;

            // Eigene Collider des Projektils ignorieren.
            if (candidateCollider.transform.IsChildOf(transform))
                continue;

            if (owner != null && candidateCollider.transform.IsChildOf(owner))
                continue;

            // Liegt der Startpunkt bereits in einem Collider (distance = 0), ist das kein echter
            // Treffer auf dem Flugweg, sondern meist ein Teil des Schützen (Waffenmodell, Körper),
            // der nicht in der Besitzer-Hierarchie liegt. Sonst bliebe das Projektil direkt an der
            // Mündung hängen. Echte Ziele zählen weiterhin, damit Schüsse auf Nahdistanz Schaden machen.
            if (candidate.distance <= 0f && !IsDamageable(candidateCollider))
                continue;

            if (ShotUtility.IsFriendly(candidateCollider, shooter))
                continue;

            nearestDistance = candidate.distance;
            result = candidate;
            found = true;
        }

        return found;
    }

    private void HandleHit(RaycastHit hit)
    {
        hasHit = true;

        if (!TryApplyDamage(hit.collider))
            SpawnImpact(hit);

        Destroy(gameObject);
    }

    /// <summary>Verursacht Schaden, falls ein Spieler, Ally oder Gegner getroffen wurde.</summary>
    private bool TryApplyDamage(Collider target)
    {
        PlayerLife playerLife = target.GetComponentInParent<PlayerLife>();

        if (playerLife != null)
        {
            playerLife.TakeDamage(damage);
            return true;
        }

        AllyLife allyLife = target.GetComponentInParent<AllyLife>();

        if (allyLife != null)
        {
            allyLife.TakeDamage(damage);
            return true;
        }

        Enemy enemy = target.GetComponentInParent<Enemy>();

        if (enemy != null)
        {
            enemy.TakeDamage(damage);

            // Der Hitmarker gehört nur zu Schüssen des Spielers selbst.
            if (shooter == Shooter.Player)
                ShowHitmarker();

            return true;
        }

        return false;
    }

    /// <summary>true, wenn der Collider zu einem Spieler, Ally oder Gegner gehört.</summary>
    private static bool IsDamageable(Collider target)
    {
        return target.GetComponentInParent<PlayerLife>() != null
            || target.GetComponentInParent<AllyLife>() != null
            || target.GetComponentInParent<Enemy>() != null;
    }

    /// <summary>Einschlag-Effekt (Einschussloch) an Wänden und anderen Objekten.</summary>
    private void SpawnImpact(RaycastHit hit)
    {
        if (impactPrefab == null)
            return;

        GameObject impact = Instantiate(
            impactPrefab,
            hit.point + hit.normal * 0.001f,
            Quaternion.LookRotation(-hit.normal));

        Destroy(impact, impactLifetime);
    }

    private void ShowHitmarker()
    {
        Hitmarker marker = hitmarker;

        if (marker == null)
        {
            if (sceneHitmarker == null)
                sceneHitmarker = FindFirstObjectByType<Hitmarker>();

            marker = sceneHitmarker;
        }

        if (marker != null)
            marker.ShowHitmarker();
    }
}