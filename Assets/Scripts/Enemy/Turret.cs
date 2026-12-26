using UnityEngine;

public class Turret : MonoBehaviour
{
    [Header("Referenzen")]
    public Transform player;          // leer lassen = Objekt mit Tag "Player"
    public Transform head;            // drehbarer Teil (Z-Achse zeigt nach vorne)
    public Transform firePoint;       // Mündung, Kind von head
    public TurretBullet bulletPrefab;

    [Header("Sichtfeld")]
    public float coneRange = 20f;
    [Range(0f, 360f)] public float coneAngle = 60f;   // gesamter Öffnungswinkel
    public float circleRadius = 6f;                   // Erkennung rundherum
    public LayerMask obstacleMask;                    // Wände (ohne Player und Turret!)
    public float aimHeight = 1f;                      // Zielpunkt über dem Spieler-Pivot

    [Header("Drehen")]
    public float trackSpeed = 120f;                   // Grad pro Sekunde
    public float idleSpeed = 40f;
    public Vector2 idleWait = new Vector2(1f, 3f);    // Pause zwischen Zufallsdrehungen

    [Header("Schiessen")]
    public float fireRate = 2f;                       // Schüsse pro Sekunde
    public float fireTolerance = 5f;                  // erst ab diesem Winkel schiessen
    public float bulletSpeed = 30f;
    public int bulletDamage = 10;
    [Range(0f, 1f)] public float accuracy = 0.7f;     // 1 = perfekt, 0 = schlecht
    public float maxSpread = 10f;                     // Streuung in Grad bei accuracy 0

    [Header("Leben")]
    public float health = 100f;

    float nextShot;
    float nextIdleTurn;
    Quaternion idleRotation;
    bool dead;

    void Start()
    {
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (head == null) head = transform;
        idleRotation = head.rotation;
    }

    void Update()
    {
        if (player != null && CanSeePlayer()) Attack();
        else Idle();
    }

    Vector3 TargetPoint => player.position + Vector3.up * aimHeight;

    bool CanSeePlayer()
    {
        Vector3 toPlayer = TargetPoint - head.position;
        float distance = toPlayer.magnitude;

        bool inCircle = distance <= circleRadius;
        bool inCone = distance <= coneRange &&
                      Vector3.Angle(head.forward, toPlayer) <= coneAngle * 0.5f;

        if (!inCircle && !inCone) return false;

        // Wand dazwischen?
        return !Physics.Linecast(head.position, TargetPoint, obstacleMask,
                                 QueryTriggerInteraction.Ignore);
    }

    void Attack()
    {
        Vector3 direction = TargetPoint - head.position;
        Quaternion look = Quaternion.LookRotation(direction);
        head.rotation = Quaternion.RotateTowards(head.rotation, look, trackSpeed * Time.deltaTime);

        // Nach dem Verlieren des Spielers erst hier weiterschauen
        idleRotation = head.rotation;
        nextIdleTurn = Time.time + idleWait.y;

        if (Quaternion.Angle(head.rotation, look) <= fireTolerance && Time.time >= nextShot)
        {
            Shoot();
            nextShot = Time.time + 1f / Mathf.Max(fireRate, 0.01f);
        }
    }

    void Idle()
    {
        if (Time.time >= nextIdleTurn)
        {
            idleRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            nextIdleTurn = Time.time + Random.Range(idleWait.x, idleWait.y);
        }
        head.rotation = Quaternion.RotateTowards(head.rotation, idleRotation, idleSpeed * Time.deltaTime);
    }

    void Shoot()
    {
        if (bulletPrefab == null || firePoint == null) return;

        Vector3 direction = (TargetPoint - firePoint.position).normalized;
        float spread = (1f - accuracy) * maxSpread;
        Vector2 offset = Random.insideUnitCircle * spread;
        Quaternion rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(offset.y, offset.x, 0f);

        TurretBullet bullet = Instantiate(bulletPrefab, firePoint.position, rotation);
        bullet.Launch(bulletSpeed, bulletDamage, transform);
    }

    public void TakeDamage(float damage)
    {
        if (dead) return;
        health -= damage;
        if (health <= 0f)
        {
            dead = true;
            Destroy(gameObject);
        }
    }

    void OnDrawGizmosSelected()
    {
        Transform h = head != null ? head : transform;

        Gizmos.color = Color.yellow;
        DrawArc(h.position, Vector3.forward, Vector3.up, circleRadius, 360f);

        Gizmos.color = Color.red;
        float half = coneAngle * 0.5f;
        DrawArc(h.position, h.forward, h.up, coneRange, coneAngle);
        DrawArc(h.position, h.forward, h.right, coneRange, coneAngle);
        foreach (Vector3 axis in new[] { h.up, -h.up, h.right, -h.right })
            Gizmos.DrawRay(h.position, Quaternion.AngleAxis(half, axis) * h.forward * coneRange);
    }

    void DrawArc(Vector3 center, Vector3 forward, Vector3 axis, float radius, float angle)
    {
        const int steps = 40;
        Vector3 last = center + Quaternion.AngleAxis(-angle * 0.5f, axis) * forward * radius;
        for (int i = 1; i <= steps; i++)
        {
            float a = -angle * 0.5f + angle * i / steps;
            Vector3 next = center + Quaternion.AngleAxis(a, axis) * forward * radius;
            Gizmos.DrawLine(last, next);
            last = next;
        }
    }
}