using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// KI-Steuerung eines Allies:
/// F = Spieler folgen, G = Position halten, Q = Angriffsziel (über AllyCommandManager).
/// Ohne Befehl sucht der Ally selbstständig sichtbare Gegner.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class Ally : MonoBehaviour
{
    private static readonly List<Ally> activeAllies = new List<Ally>();

    /// <summary>
    /// Alle aktiven Allies. Ersetzt teure FindObjectsByType-Aufrufe
    /// (z. B. in Enemy und AllyCommandManager).
    /// </summary>
    public static IReadOnlyList<Ally> ActiveAllies => activeAllies;

    private const int MaxDetectedColliders = 32;

    // Im Folgen-Modus (F) darf der Ally erst Gegner bekämpfen, wenn er nah genug am Spieler ist:
    // Abstand = stoppingDistance + diese Toleranz. Der Agent bleibt meist knapp über der
    // stoppingDistance stehen, ohne Toleranz würde er nie in den Kampfmodus wechseln.
    private const float FollowEngageTolerance = 1.5f;

    [Header("Aim Point")]
    public Transform aimPoint;

    [Header("References")]
    public Transform player;
    public LayerMask obstacleMask;
    public LayerMask enemyLayer;

    [Header("Movement")]
    [Min(0f)] public float speed = 5f;
    [Min(0f)] public float stoppingDistance = 3f;
    [Min(0f)] public float rotationSpeed = 5f;

    [Header("Detection")]
    [Min(0f)] public float detectionRange = 20f;
    [Min(0f)] public float viewRange = 30f;
    [Range(0f, 360f)] public float viewAngle = 90f;
    [Min(0f)] public float attackRange = 15f;

    // Puffer für die Gegnersuche (vermeidet pro Frame ein neues Array).
    private readonly Collider[] overlapBuffer = new Collider[MaxDetectedColliders];

    private NavMeshAgent agent;
    private AllyWeapon allyWeapon;

    // Aktuelles Ziel (Befehl oder automatisch gefunden).
    private EnemyTarget currentTarget;

    // Vom Spieler per Q zugewiesenes Ziel. Hat Vorrang vor der automatischen Suche.
    private EnemyTarget commandTarget;

    private bool moveToPlayer;
    private bool stayInPlace;
    private bool canSeeEnemy;

    /// <summary>Setzt die statische Liste zurück (relevant, wenn Domain Reload deaktiviert ist).</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        activeAllies.Clear();
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        allyWeapon = GetComponentInChildren<AllyWeapon>();

        agent.speed = speed;
        agent.stoppingDistance = stoppingDistance;

        // Fallback, falls der Spieler nicht im Inspector zugewiesen wurde (z. B. bei Prefabs).
        if (player == null)
        {
            PlayerLife playerLife = FindFirstObjectByType<PlayerLife>();

            if (playerLife != null)
                player = playerLife.transform;
        }
    }

    private void OnEnable()
    {
        if (!activeAllies.Contains(this))
            activeAllies.Add(this);
    }

    private void OnDisable()
    {
        activeAllies.Remove(this);
    }

    /// <summary>Zielpunkt für Sichtprüfungen und gegnerische Schüsse.</summary>
    public Transform GetAimPoint()
    {
        return aimPoint != null ? aimPoint : transform;
    }

    /// <summary>Wird vom AllyCommandManager aufgerufen.</summary>
    public void SetCommandTarget(EnemyTarget target)
    {
        if (target == null)
            return;

        commandTarget = target;
        currentTarget = target;
        moveToPlayer = false;
        stayInPlace = false;
    }

    private void Update()
    {
        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        HandleInput();

        // Befehle haben Vorrang: Ein Angriffsbefehl (Q) bestimmt das Ziel. Wer dem Spieler folgen
        // soll (F) und noch weit von ihm entfernt ist, lässt sich nicht von Gegnern ablenken.
        if (commandTarget != null)
            UpdateCommandTarget();
        else if (IsFollowingFromAfar())
            ClearAutoTarget();
        else
            FindEnemy();

        if (allyWeapon != null)
            allyWeapon.SetTarget(currentTarget);

        HandleTargetOrMovement();
    }

    private void HandleInput()
    {
        // F: dem Spieler folgen.
        if (Input.GetKeyDown(KeyCode.F))
        {
            ClearAttackCommand();
            moveToPlayer = true;
            stayInPlace = false;
        }

        // G: Position halten.
        if (Input.GetKeyDown(KeyCode.G))
        {
            ClearAttackCommand();
            moveToPlayer = false;
            stayInPlace = true;
            StopAgent();
        }
    }

    private void ClearAttackCommand()
    {
        commandTarget = null;
        currentTarget = null;
        canSeeEnemy = false;

        if (allyWeapon != null)
            allyWeapon.ClearTarget();
    }

    /// <summary>true, wenn der Ally dem Spieler folgen soll und noch zu weit von ihm entfernt ist.</summary>
    private bool IsFollowingFromAfar()
    {
        if (!moveToPlayer || player == null)
            return false;

        float distance = Vector3.Distance(transform.position, player.position);
        return distance > stoppingDistance + FollowEngageTolerance;
    }

    /// <summary>Verwirft das automatisch gefundene Ziel (nicht den Angriffsbefehl).</summary>
    private void ClearAutoTarget()
    {
        currentTarget = null;
        canSeeEnemy = false;
    }

    private void UpdateCommandTarget()
    {
        // Ziel zerstört, deaktiviert oder tot: Befehl beenden.
        if (!IsValidTarget(commandTarget))
        {
            ClearAttackCommand();
            return;
        }

        currentTarget = commandTarget;
        canSeeEnemy = HasLineOfSight(commandTarget);
    }

    private static bool IsValidTarget(EnemyTarget target)
    {
        return target != null
            && target.gameObject.activeInHierarchy
            && !target.IsDead;
    }

    private void HandleTargetOrMovement()
    {
        // Mit Ziel drehen wir uns selbst (RotateTowards). Würde der Agent parallel
        // rotieren, kämpfen beide um die Ausrichtung.
        agent.updateRotation = currentTarget == null;

        if (currentTarget == null)
        {
            HandleNormalMovement();
            return;
        }

        float distance = Vector3.Distance(transform.position, currentTarget.transform.position);

        // Schießen nur mit Sicht und freier Schusslinie. Die Waffe prüft zusätzlich die echten
        // Collider zwischen Mündung und Ziel, damit nicht durch Wände geschossen wird.
        if (distance <= attackRange && canSeeEnemy && HasClearShot())
        {
            AttackEnemy();
            return;
        }

        // Dauerbefehle (Halten/Folgen) gelten, solange kein Angriffsbefehl vorliegt:
        // Gegner außerhalb der Reichweite werden dann nicht verfolgt.
        if (commandTarget == null && (stayInPlace || moveToPlayer))
        {
            StopAgent();
            return;
        }

        MoveTowardsEnemy();
    }

    /// <summary>Sucht den nächsten sichtbaren Gegner in Erkennungsreichweite.</summary>
    private void FindEnemy()
    {
        currentTarget = null;
        canSeeEnemy = false;

        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            detectionRange,
            overlapBuffer,
            enemyLayer,
            QueryTriggerInteraction.Ignore);

        float closestSqrDistance = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            EnemyTarget candidate = overlapBuffer[i].GetComponentInParent<EnemyTarget>();

            if (candidate == null || candidate.IsDead)
                continue;

            float sqrDistance =
                (candidate.transform.position - transform.position).sqrMagnitude;

            // Entfernung zuerst prüfen, der Raycast der Sichtprüfung ist teurer.
            if (sqrDistance >= closestSqrDistance || !CanSeeEnemy(candidate))
                continue;

            closestSqrDistance = sqrDistance;
            currentTarget = candidate;
            canSeeEnemy = true;
        }
    }

    /// <summary>Sichtweite, Sichtwinkel und freie Sicht zum Gegner.</summary>
    private bool CanSeeEnemy(EnemyTarget enemy)
    {
        Vector3 toEnemy = enemy.GetAimPoint().position - GetAimPoint().position;

        if (toEnemy.sqrMagnitude > viewRange * viewRange)
            return false;

        if (Vector3.Angle(transform.forward, toEnemy) > viewAngle * 0.5f)
            return false;

        return HasLineOfSight(enemy);
    }

    /// <summary>
    /// Prüft, ob zwischen Ally und Gegner ein Hindernis liegt.
    /// Beide Enden verwenden den AimPoint, damit der Boden den Strahl nicht blockiert.
    /// </summary>
    private bool HasLineOfSight(EnemyTarget target)
    {
        Vector3 origin = GetAimPoint().position;
        Vector3 direction = target.GetAimPoint().position - origin;
        float distance = direction.magnitude;

        if (distance <= 0.01f)
            return true;

        return !Physics.Raycast(
            origin,
            direction / distance,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    /// <summary>true, wenn die Waffe vom Lauf aus freie Bahn zum Ziel hat (keine Wand im Weg).</summary>
    private bool HasClearShot()
    {
        return allyWeapon == null || allyWeapon.HasClearShot();
    }

    private void AttackEnemy()
    {
        StopAgent();
        RotateTowards(currentTarget.transform);

        if (allyWeapon != null)
            allyWeapon.TryShoot();
    }

    private void MoveTowardsEnemy()
    {
        agent.isStopped = false;
        agent.SetDestination(currentTarget.transform.position);
        RotateTowards(currentTarget.transform);
    }

    private void HandleNormalMovement()
    {
        if (!stayInPlace && moveToPlayer && player != null)
            FollowPlayer();
        else
            StopAgent();
    }

    private void FollowPlayer()
    {
        float distance = Vector3.Distance(transform.position, player.position);

        if (distance > stoppingDistance)
        {
            agent.isStopped = false;
            agent.SetDestination(player.position);
        }
        else
        {
            StopAgent();
        }
    }

    private void StopAgent()
    {
        if (!agent.enabled || !agent.isOnNavMesh)
            return;

        agent.isStopped = true;
        agent.ResetPath();
    }

    private void RotateTowards(Transform target)
    {
        Vector3 direction = target.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion rotation = Quaternion.LookRotation(direction);

        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            rotation,
            rotationSpeed * Time.deltaTime);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, viewRange);
    }
}