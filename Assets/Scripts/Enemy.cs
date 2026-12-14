using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Gegner-KI mit Patrouillenbewegung, Sichtfeld, Verfolgung,
/// Alarmierung anderer Gegner, Angriff auf Allies/Spieler und Respawn.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(EnemyTarget))]
public class Enemy : MonoBehaviour
{
    [Header("References")]
    public Transform player;
    public LayerMask obstacleMask;

    [Header("Movement")]
    [Min(0f)] public float speed = 3f;
    [Min(0f)] public float randomwalkRange = 10f;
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

    private Transform currentAllyTarget;

    private Collider[] cachedColliders;
    private Renderer[] cachedRenderers;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        enemyWeapon = GetComponentInChildren<EnemyWeapon>();
        enemyTarget = GetComponent<EnemyTarget>();

        cachedColliders = GetComponentsInChildren<Collider>(true);
        cachedRenderers = GetComponentsInChildren<Renderer>(true);

        health = maxHealth;
        spawnPosition = transform.position;

        agent.speed = speed;
        agent.stoppingDistance = attackRange;

        if (enemyWeapon != null)
            enemyWeapon.player = player;
    }

    private void Update()
    {
        if (isDead || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (player == null)
            return;

        UpdatePlayerAwareness();

        // Allies haben Vorrang, sofern sich einer in Reichweite und Sicht befindet.
        Ally nearestAlly = FindNearestVisibleAlly();

        if (nearestAlly != null &&
            Vector3.Distance(transform.position, nearestAlly.transform.position) <= attackRange)
        {
            AttackAlly(nearestAlly);
            return;
        }

        currentAllyTarget = null;

        float playerDistance = Vector3.Distance(transform.position, player.position);

        if (playerDistance <= attackRange && canSeePlayer)
        {
            AttackPlayer();
            return;
        }

        MoveOrPatrol();
    }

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

    private void AttackAlly(Ally ally)
    {
        if (ally == null)
            return;

        currentAllyTarget = ally.transform;

        if (enemyWeapon != null)
        {
            enemyWeapon.SetTarget(currentAllyTarget);
            enemyWeapon.Shoot();
        }

        StopAgent();
        RotateTowards(currentAllyTarget);
    }

    private void AttackPlayer()
    {
        if (enemyWeapon != null)
        {
            enemyWeapon.SetTarget(player);
            enemyWeapon.Shoot();
        }

        StrafeAroundPlayer();
    }

    private void MoveOrPatrol()
    {
        strafeTimer = 0f;
        agent.speed = speed;
        agent.stoppingDistance = attackRange;
        agent.updateRotation = true;

        if (walkToPlayer)
        {
            agent.isStopped = false;

            if (canSeePlayer || isAggro)
            {
                agent.updateRotation = false;
                agent.SetDestination(player.position);
                RotateTowards(player);
            }
            else
            {
                agent.SetDestination(lastKnownPlayerPosition);
            }

            hasRandomPoint = false;
            return;
        }

        if (!hasRandomPoint ||
            (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance))
        {
            SetRandomDestination();
        }
    }

    private void StrafeAroundPlayer()
    {
        if (player == null || !agent.isOnNavMesh)
            return;

        agent.isStopped = false;
        agent.updateRotation = false;
        agent.speed = strafeSpeed;
        agent.stoppingDistance = 0.1f;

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
            strafeTimer = 0.3f;
        }
    }

    private void SetRandomDestination()
    {
        Vector3 candidate = transform.position +
                            Random.insideUnitSphere * randomwalkRange;

        if (NavMesh.SamplePosition(
                candidate,
                out NavMeshHit hit,
                randomwalkRange,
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

    private Ally FindNearestVisibleAlly()
    {
        // Diese Suche läuft einmal pro Update. Für sehr viele Allies sollte
        // später ein zentraler Ziel-Manager oder ein Suchintervall verwendet werden.
        Ally[] allies = FindObjectsByType<Ally>(FindObjectsSortMode.None);

        Ally nearest = null;
        float closestSqrDistance = viewRange * viewRange;

        foreach (Ally ally in allies)
        {
            if (ally == null || !ally.isActiveAndEnabled)
                continue;

            Vector3 direction = ally.transform.position - (transform.position + Vector3.up);
            float sqrDistance = direction.sqrMagnitude;

            if (sqrDistance >= closestSqrDistance)
                continue;

            float distance = Mathf.Sqrt(sqrDistance);

            if (Physics.Raycast(
                    transform.position + Vector3.up,
                    direction / distance,
                    distance,
                    obstacleMask,
                    QueryTriggerInteraction.Ignore))
                continue;

            closestSqrDistance = sqrDistance;
            nearest = ally;
        }

        return nearest;
    }

    private void AlertOtherEnemies()
    {
        if (player == null)
            return;

        Enemy[] enemies = FindObjectsByType<Enemy>(FindObjectsSortMode.None);

        foreach (Enemy enemy in enemies)
        {
            if (enemy == null || enemy == this || enemy.isDead)
                continue;

            if (Vector3.Distance(transform.position, enemy.transform.position) > alertRange)
                continue;

            enemy.lastKnownPlayerPosition = player.position;
            enemy.knowsPlayerPosition = true;
            enemy.investigateTimer = enemy.investigateTime;
            enemy.walkToPlayer = true;
            enemy.hasRandomPoint = false;
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || damage <= 0f)
            return;

        health = Mathf.Max(0f, health - damage);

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

        Vector3 offset = Random.insideUnitSphere * respawnRandomRange;
        offset.y = 0f;

        Vector3 desiredSpawn = spawnPosition + offset;
        Vector3 respawnPosition = spawnPosition;

        if (NavMesh.SamplePosition(
                desiredSpawn,
                out NavMeshHit hit,
                respawnRandomRange + 2f,
                NavMesh.AllAreas))
        {
            respawnPosition = hit.position;
        }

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

        health = maxHealth;
        isDead = false;
        isAggro = false;
        walkToPlayer = false;
        canSeePlayer = false;
        knowsPlayerPosition = false;
        investigateTimer = 0f;
        hasRandomPoint = false;
        currentAllyTarget = null;

        enemyTarget.ResetTarget();

        agent.speed = speed;
        agent.stoppingDistance = attackRange;
        agent.updateRotation = true;
        agent.isStopped = false;
    }

    private void SetCollidersEnabled(bool state)
    {
        foreach (Collider col in cachedColliders)
        {
            if (col != null)
                col.enabled = state;
        }
    }

    private void SetRenderersEnabled(bool state)
    {
        foreach (Renderer rend in cachedRenderers)
        {
            if (rend != null)
                rend.enabled = state;
        }
    }

    private void StopAgent()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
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

    private bool CanSeePlayer()
    {
        if (player == null)
            return false;

        Vector3 origin = transform.position + Vector3.up;
        Vector3 direction = player.position - origin;
        float distance = direction.magnitude;

        if (distance > viewRange)
            return false;

        if (Vector3.Angle(transform.forward, direction) > viewAngle * 0.5f)
            return false;

        return !Physics.Raycast(
            origin,
            direction.normalized,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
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
