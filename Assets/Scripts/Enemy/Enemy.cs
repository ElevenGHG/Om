using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Gegner-KI mit Patrouillenbewegung, Sichtfeld, Verfolgung,
/// Alarmierung anderer Gegner, Angriff auf Allies/Spieler und Respawn.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(EnemyTarget))]
public class Enemy : MonoBehaviour
{
    private static readonly List<Enemy> activeEnemies = new List<Enemy>();

    // Augenhöhe über dem Pivot für Sichtprüfungen.
    private const float EyeHeight = 1f;

    // Zielhöhe auf den Spieler, falls kein AimPoint an der EnemyWeapon gesetzt ist.
    private const float PlayerAimHeight = 1.2f;

    // Beim Patrouillieren muss der Agent das Ziel wirklich erreichen. Mit dem Angriffsradius
    // als Stoppdistanz würde jeder Patrouillenpunkt sofort als "erreicht" gelten.
    private const float PatrolStoppingDistance = 0.5f;
    private const float InvestigateStoppingDistance = 1f;
    private const float StrafeStoppingDistance = 0.1f;

    // Wartezeit, bevor nach einem fehlgeschlagenen Strafe-Punkt ein neuer gesucht wird.
    private const float StrafeRetryDelay = 0.3f;

    // Zusätzlicher Suchradius auf dem NavMesh beim Respawn.
    private const float RespawnNavMeshPadding = 2f;

    [Header("References")]
    public Transform player;
    public LayerMask obstacleMask;
    public PlayerLife playerLife;

    [Header("Movement")]
    [Min(0f)] public float speed = 3f;
    [FormerlySerializedAs("randomwalkRange")]
    [Min(0f)] public float randomWalkRange = 10f;
    [Min(0f)] public float rotationSpeed = 5f;

    [Header("Strafing")]
    [Min(0f)] public float strafeDistance = 4f;
    [Min(0.05f)] public float strafeChangeInterval = 2f;
    [Min(0f)] public float strafeSpeed = 3f;

    [Header("Detection")]
    [Min(0f)] public float detectionRange = 20f;
    [Min(0f)] public float viewRange = 30f;
    [Range(0f, 360f)] public float viewAngle = 90f;
    [Min(0f)] public float attackRange = 15f;

    [Header("Enemy Alert")]
    [Min(0f)] public float alertRange = 15f;
    [Min(0f)] public float investigateTime = 10f;

    [Header("Health")]
    [Min(1f)] public float maxHealth = 100f;
    public HealthBar healthBar;

    [Header("Respawn")]
    [Min(0f)] public float minRespawnDelay = 3f;
    [Min(0f)] public float maxRespawnDelay = 8f;
    [Min(0f)] public float respawnRandomRange = 3f;

    private NavMeshAgent agent;
    private EnemyWeapon enemyWeapon;
    private EnemyTarget enemyTarget;

    private float health;
    private float strafeTimer;
    private float investigateTimer;

    private int strafeDirection = 1;

    private Vector3 spawnPosition;
    private Vector3 lastKnownPlayerPosition;

    private bool isDead;
    private bool canSeePlayer;
    private bool walkToPlayer;
    private bool isAggro;
    private bool knowsPlayerPosition;
    private bool hasRandomPoint;

    // true, wenn der Spieler gesehen wird, aber eine Wand/Ecke die Schusslinie blockiert.
    private bool shotBlocked;

    private Transform currentAllyTarget;

    // Collider/Renderer samt Ausgangszustand. Beim Respawn darf nur wieder aktiviert werden,
    // was vorher aktiv war (z. B. bewusst deaktivierte Trigger oder versteckte Meshes).
    private Collider[] colliders;
    private bool[] colliderInitialStates;
    private Renderer[] renderers;
    private bool[] rendererInitialStates;

    private Vector3 EyePosition => transform.position + Vector3.up * EyeHeight;

    /// <summary>Setzt die statische Liste zurück (relevant, wenn Domain Reload deaktiviert ist).</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        activeEnemies.Clear();
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        enemyWeapon = GetComponentInChildren<EnemyWeapon>();
        enemyTarget = GetComponent<EnemyTarget>();

        CacheCollidersAndRenderers();

        health = maxHealth;
        healthBar.SetMaxHealth((int)maxHealth);
        healthBar.enemyHealthBar = true;
        spawnPosition = transform.position;

        agent.speed = speed;
        agent.stoppingDistance = attackRange;

        // Fallback, falls der Spieler nicht im Inspector zugewiesen wurde (z. B. bei Prefabs).
        if (player == null)
        {
            PlayerLife playerLife = FindFirstObjectByType<PlayerLife>();

            if (playerLife != null)
                player = playerLife.transform;
        }

        if (enemyWeapon != null)
            enemyWeapon.player = player;
    }

    private void OnEnable()
    {
        if (!activeEnemies.Contains(this))
            activeEnemies.Add(this);
    }

    private void OnDisable()
    {
        activeEnemies.Remove(this);
    }

    private void Update()
    {
        if (isDead || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (player == null)
            return;

        UpdatePlayerAwareness();

        // Allies haben Vorrang, sofern sich einer in Reichweite und Sicht befindet
        // und die Schusslinie frei ist.
        Ally nearestAlly = FindNearestVisibleAlly();

        if (nearestAlly != null && TryAttackAlly(nearestAlly))
            return;

        currentAllyTarget = null;
        shotBlocked = false;

        float playerDistance = Vector3.Distance(transform.position, player.position);

        if (canSeePlayer && playerDistance <= attackRange)
        {
            if (HasClearShotAtPlayer())
            {
                AttackPlayer();
                return;
            }

            // Sicht auf den Spieler, aber Wand oder Ecke zwischen Mündung und Ziel:
            // nicht schießen, sondern nachrücken (siehe MoveOrPatrol).
            shotBlocked = true;
        }

        MoveOrPatrol();
    }

    // ---------------------------------------------------------------------
    // Wahrnehmung
    // ---------------------------------------------------------------------

    /// <summary>
    /// Aktualisiert, ob und wo der Gegner den Spieler wahrnimmt.
    /// Der Spieler wird gesehen, in Nahbereich "gehört" (auch durch Wände)
    /// oder ist durch einen Treffer dauerhaft bekannt (Aggro).
    /// </summary>
    private void UpdatePlayerAwareness()
    {
        float distance = Vector3.Distance(transform.position, player.position);
        canSeePlayer = CanSeePlayer();

        if (canSeePlayer || distance <= detectionRange || isAggro)
        {
            walkToPlayer = true;
            lastKnownPlayerPosition = player.position;
            knowsPlayerPosition = true;
            investigateTimer = investigateTime;
        }
        else if (knowsPlayerPosition)
        {
            // Spieler verloren: noch eine Weile zur letzten bekannten Position laufen.
            investigateTimer -= Time.deltaTime;

            if (investigateTimer <= 0f)
            {
                knowsPlayerPosition = false;
                walkToPlayer = false;
            }
        }
        else
        {
            walkToPlayer = false;
        }
    }

    private bool CanSeePlayer()
    {
        Vector3 origin = EyePosition;
        Vector3 direction = GetPlayerAimPosition() - origin;
        float distance = direction.magnitude;

        if (distance > viewRange)
            return false;

        if (distance < 0.01f)
            return true;

        if (Vector3.Angle(transform.forward, direction) > viewAngle * 0.5f)
            return false;

        return !Physics.Raycast(
            origin,
            direction / distance,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Zielpunkt auf dem Spieler. Entspricht dem Punkt, auf den die EnemyWeapon schießt,
    /// damit Sicht- und Schusslinie übereinstimmen (ein Raycast zu den Füßen würde sonst
    /// vom Boden blockiert werden).
    /// </summary>
    private Vector3 GetPlayerAimPosition()
    {
        if (enemyWeapon != null && enemyWeapon.playerAimPoint != null)
            return enemyWeapon.playerAimPoint.position;

        return player.position + Vector3.up * PlayerAimHeight;
    }

    /// <summary>Nächster Ally in Angriffsreichweite mit freier Sicht (oder null).</summary>
    private Ally FindNearestVisibleAlly()
    {
        IReadOnlyList<Ally> allies = Ally.ActiveAllies;

        Vector3 origin = EyePosition;
        float closestSqrDistance = attackRange * attackRange;
        Ally nearest = null;

        // for statt foreach, damit pro Frame kein Enumerator-Garbage entsteht.
        for (int i = 0; i < allies.Count; i++)
        {
            Ally ally = allies[i];
            Vector3 direction = ally.GetAimPoint().position - origin;
            float sqrDistance = direction.sqrMagnitude;

            if (sqrDistance >= closestSqrDistance)
                continue;

            float distance = Mathf.Sqrt(sqrDistance);

            bool blocked = distance > 0.01f && Physics.Raycast(
                origin,
                direction / distance,
                distance,
                obstacleMask,
                QueryTriggerInteraction.Ignore);

            if (blocked)
                continue;

            closestSqrDistance = sqrDistance;
            nearest = ally;
        }

        return nearest;
    }

    // ---------------------------------------------------------------------
    // Angriff
    // ---------------------------------------------------------------------

    /// <summary>Greift den Ally an, sofern die Schusslinie frei ist.</summary>
    /// <returns>false, wenn nicht geschossen wird (z. B. Wand im Weg).</returns>
    private bool TryAttackAlly(Ally ally)
    {
        if (enemyWeapon != null)
        {
            enemyWeapon.SetTarget(ally.transform);

            if (!enemyWeapon.HasClearShot())
                return false;
        }

        currentAllyTarget = ally.transform;

        StopAgent();
        RotateTowards(currentAllyTarget);

        if (enemyWeapon != null)
            enemyWeapon.TryShoot();

        return true;
    }

    /// <summary>true, wenn die Waffe vom Lauf aus freie Bahn zum Spieler hat.</summary>
    private bool HasClearShotAtPlayer()
    {
        if (enemyWeapon == null)
            return true;

        enemyWeapon.SetTarget(player);
        return enemyWeapon.HasClearShot();
    }

    private void AttackPlayer()
    {
        if (enemyWeapon != null)
        {
            enemyWeapon.SetTarget(player);
            enemyWeapon.TryShoot();
        }

        StrafeAroundPlayer();
    }

    /// <summary>Weicht beim Schießen seitlich aus und wechselt regelmäßig die Richtung.</summary>
    private void StrafeAroundPlayer()
    {
        if (!agent.isOnNavMesh)
            return;

        agent.isStopped = false;
        agent.updateRotation = false;
        agent.speed = strafeSpeed;
        agent.stoppingDistance = StrafeStoppingDistance;

        RotateTowards(player);

        strafeTimer -= Time.deltaTime;
        if (strafeTimer > 0f)
            return;

        strafeTimer = strafeChangeInterval;
        strafeDirection = Random.value > 0.5f ? 1 : -1;

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;

        if (toPlayer.sqrMagnitude < 0.001f)
            return;

        toPlayer.Normalize();

        Vector3 sideDirection = Vector3.Cross(Vector3.up, toPlayer) * strafeDirection;
        Vector3 desiredPosition = transform.position + sideDirection * strafeDistance;

        if (NavMesh.SamplePosition(
                desiredPosition,
                out NavMeshHit hit,
                strafeDistance,
                agent.areaMask))
        {
            agent.SetDestination(hit.position);
        }
        else
        {
            // Kein begehbarer Punkt: bald erneut versuchen.
            strafeTimer = StrafeRetryDelay;
        }
    }

    // ---------------------------------------------------------------------
    // Bewegung
    // ---------------------------------------------------------------------

    private void MoveOrPatrol()
    {
        strafeTimer = 0f;
        agent.speed = speed;

        if (walkToPlayer)
        {
            agent.isStopped = false;
            hasRandomPoint = false;

            if (canSeePlayer)
            {
                // Spieler im Blick: bis auf Angriffsreichweite annähern und dabei zielen.
                // Ist die Schusslinie blockiert, weiter nachrücken, bis sie frei ist.
                agent.stoppingDistance = shotBlocked ? InvestigateStoppingDistance : attackRange;
                agent.updateRotation = false;
                agent.SetDestination(player.position);
                RotateTowards(player);
            }
            else
            {
                // Spieler nicht sichtbar: zur letzten bekannten Position laufen.
                // Mit kleiner Stoppdistanz, sonst bliebe der Gegner schon weit vorher
                // (z. B. hinter einer Wand) stehen.
                agent.stoppingDistance = InvestigateStoppingDistance;
                agent.updateRotation = true;
                agent.SetDestination(lastKnownPlayerPosition);
            }

            return;
        }

        // Patrouille: zufälligen Punkt ansteuern, nach Ankunft den nächsten wählen.
        agent.stoppingDistance = PatrolStoppingDistance;
        agent.updateRotation = true;

        if (!hasRandomPoint || HasReachedDestination())
            SetRandomDestination();
    }

    private bool HasReachedDestination()
    {
        return !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance;
    }

    private void SetRandomDestination()
    {
        Vector3 candidate = transform.position +
                            Random.insideUnitSphere * randomWalkRange;

        if (NavMesh.SamplePosition(
                candidate,
                out NavMeshHit hit,
                randomWalkRange,
                agent.areaMask))
        {
            agent.isStopped = false;
            agent.SetDestination(hit.position);
            hasRandomPoint = true;
        }
        else
        {
            hasRandomPoint = false;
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
        if (target == null)
            return;

        Vector3 direction = target.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion desiredRotation = Quaternion.LookRotation(direction);

        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            desiredRotation,
            rotationSpeed * Time.deltaTime);
    }

    // ---------------------------------------------------------------------
    // Alarm, Schaden, Tod, Respawn
    // ---------------------------------------------------------------------

    /// <summary>Teilt Gegnern in Alarmreichweite die Position des Spielers mit.</summary>
    private void AlertOtherEnemies()
    {
        if (player == null)
            return;

        for (int i = 0; i < activeEnemies.Count; i++)
        {
            Enemy other = activeEnemies[i];

            if (other == this || other.isDead)
                continue;

            if (Vector3.Distance(transform.position, other.transform.position) > alertRange)
                continue;

            other.lastKnownPlayerPosition = player.position;
            other.knowsPlayerPosition = true;
            other.investigateTimer = other.investigateTime;
            other.walkToPlayer = true;
            other.hasRandomPoint = false;
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || damage <= 0f)
            return;

        health = Mathf.Max(0f, health - damage);

        healthBar.SetHealth((int)health);

        // Ein Treffer versetzt den Gegner in Alarmbereitschaft.
        isAggro = true;
        walkToPlayer = true;

        if (player != null)
        {
            lastKnownPlayerPosition = player.position;
            knowsPlayerPosition = true;
            investigateTimer = investigateTime;
        }

        if (health <= 0f)
            Die();
    }

    private void Die()
    {
        if (isDead)
            return;

        isDead = true;
        enemyTarget.MarkDead();

        playerLife.Heal(10f); // Heal the player by 10 health points when the enemy dies

        healthBar.SetVisibility(false);

        AlertOtherEnemies();

        if (enemyWeapon != null)
        {
            enemyWeapon.SetTarget(null);
            enemyWeapon.enabled = false;
        }

        StopAgent();
        agent.enabled = false;

        SetCollidersEnabled(false);
        SetRenderersEnabled(false);

        StartCoroutine(Respawn());
    }

    private IEnumerator Respawn()
    {
        float minDelay = Mathf.Min(minRespawnDelay, maxRespawnDelay);
        float maxDelay = Mathf.Max(minRespawnDelay, maxRespawnDelay);
        yield return new WaitForSeconds(Random.Range(minDelay, maxDelay));

        Vector3 respawnPosition = FindRespawnPosition();

        transform.position = respawnPosition;

        agent.enabled = true;

        if (!agent.Warp(respawnPosition))
            Debug.LogWarning($"Enemy '{name}' konnte nicht auf das NavMesh gesetzt werden.", this);

        if (enemyWeapon != null)
        {
            enemyWeapon.enabled = true;
            enemyWeapon.SetTarget(null);
            enemyWeapon.player = player;
        }

        SetCollidersEnabled(true);
        SetRenderersEnabled(true);

        healthBar.SetVisibility(true);
        healthBar.SetMaxHealth((int)maxHealth);

        health = maxHealth;
        isDead = false;
        isAggro = false;
        walkToPlayer = false;
        canSeePlayer = false;
        knowsPlayerPosition = false;
        investigateTimer = 0f;
        strafeTimer = 0f;
        hasRandomPoint = false;
        currentAllyTarget = null;

        enemyTarget.ResetTarget();

        agent.speed = speed;
        agent.stoppingDistance = attackRange;
        agent.updateRotation = true;
        agent.isStopped = false;
    }

    /// <summary>Zufälliger Punkt um den Spawn auf dem NavMesh (sonst der Spawn selbst).</summary>
    private Vector3 FindRespawnPosition()
    {
        Vector3 offset = Random.insideUnitSphere * respawnRandomRange;
        offset.y = 0f;

        if (NavMesh.SamplePosition(
                spawnPosition + offset,
                out NavMeshHit hit,
                respawnRandomRange + RespawnNavMeshPadding,
                NavMesh.AllAreas))
        {
            return hit.position;
        }

        return spawnPosition;
    }

    // ---------------------------------------------------------------------
    // Sichtbarkeit / Collider
    // ---------------------------------------------------------------------

    private void CacheCollidersAndRenderers()
    {
        colliders = GetComponentsInChildren<Collider>(true);
        colliderInitialStates = new bool[colliders.Length];

        for (int i = 0; i < colliders.Length; i++)
            colliderInitialStates[i] = colliders[i].enabled;

        renderers = GetComponentsInChildren<Renderer>(true);
        rendererInitialStates = new bool[renderers.Length];

        for (int i = 0; i < renderers.Length; i++)
            rendererInitialStates[i] = renderers[i].enabled;
    }

    /// <summary>
    /// Deaktiviert alle Collider. Beim Aktivieren werden nur die wiederhergestellt,
    /// die ursprünglich aktiv waren.
    /// </summary>
    private void SetCollidersEnabled(bool state)
    {
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = state && colliderInitialStates[i];
        }
    }

    /// <summary>
    /// Blendet alle Renderer aus. Beim Einblenden werden nur die wiederhergestellt,
    /// die ursprünglich sichtbar waren.
    /// </summary>
    private void SetRenderersEnabled(bool state)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].enabled = state && rendererInitialStates[i];
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, viewRange);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, alertRange);

        Vector3 left = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward;
        Vector3 right = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;

        Gizmos.color = Color.red;
        Gizmos.DrawRay(transform.position, left * viewRange);
        Gizmos.DrawRay(transform.position, right * viewRange);
    }
}