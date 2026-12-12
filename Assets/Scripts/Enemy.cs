
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class Enemy : MonoBehaviour
{
    // =========================================================
    // REFERENCES
    // =========================================================

    [Header("References")]
    public Transform player;
    public LayerMask obstacleMask;

    private NavMeshAgent agent;
    private EnemyWeapon enemyWeapon;

    // =========================================================
    // MOVEMENT
    // =========================================================

    [Header("Movement")]
    public float speed = 3f;
    public float randomwalkRange = 10f;
    public float rotationSpeed = 5f;

    [Header("Strafing")]
    public float strafeDistance = 4f;
    public float strafeChangeInterval = 2f;
    public float strafeSpeed = 3f;

    private float strafeTimer;
    private int strafeDirection = 1;

    private Vector3 randomPoint;
    private bool hasRandomPoint = false;

    // =========================================================
    // DETECTION
    // =========================================================

    [Header("Detection")]
    public float detectionRange = 20f;
    public float viewRange = 30f;
    public float viewAngle = 90f;
    public float attackRange = 15f;

    private bool canSeePlayer = false;
    private bool walkToPlayer = false;
    private bool isAggro = false;

    // =========================================================
    // ENEMY ALERT SYSTEM
    // =========================================================

    [Header("Enemy Alert")]
    public float alertRange = 15f;
    public float investigateTime = 10f;

    private Vector3 lastKnownPlayerPosition;
    private bool knowsPlayerPosition = false;
    private float investigateTimer = 0f;

    // =========================================================
    // HEALTH
    // =========================================================

    [Header("Health")]
    public float maxHealth = 100f;

    private float health;
    private bool isDead = false;

    // =========================================================
    // RESPAWN
    // =========================================================

    [Header("Respawn")]
    public float minRespawnDelay = 3f;
    public float maxRespawnDelay = 8f;
    public float respawnRandomRange = 3f;

    private Vector3 spawnPos;
    private Coroutine respawnCoroutine;

    // =========================================================
    // INITIALIZATION
    // =========================================================

    private void Start()
    {
        // Ursprüngliche Spawnposition speichern.
        spawnPos = transform.position;

        // Komponenten suchen.
        agent = GetComponent<NavMeshAgent>();
        enemyWeapon = GetComponentInChildren<EnemyWeapon>();

        health = maxHealth;

        // NavMeshAgent konfigurieren.
        if (agent != null)
        {
            agent.speed = speed;
            agent.stoppingDistance = attackRange;
        }
    }

    // =========================================================
    // UPDATE
    // =========================================================

    private void Update()
    {
        if (isDead || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        if (player == null)
            return;

        float distance = Vector3.Distance(transform.position, player.position);

        canSeePlayer = CanSeePlayer();

        // Spieler erkennen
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

        // ANGREIFEN UND STRAFEN
        if (distance <= attackRange && canSeePlayer && enemyWeapon != null)
        {
            enemyWeapon.Shoot();
            StrafeAroundPlayer();
        }
        else
        {
            // Normale Bewegung wiederherstellen
            strafeTimer = 0f;
            agent.speed = speed;
            agent.stoppingDistance = attackRange;
            agent.updateRotation = true;

            // Spieler verfolgen oder letzte Position untersuchen
            if (walkToPlayer)
            {
                if (canSeePlayer || distance <= detectionRange || isAggro)
                {
                    agent.updateRotation = false;
                    agent.SetDestination(player.position);
                    RotateTowardsPlayer();
                }
                else
                {
                    agent.SetDestination(lastKnownPlayerPosition);
                }

                hasRandomPoint = false;
            }
            else
            {
                // Zufällig herumlaufen
                if (!hasRandomPoint ||
                    (!agent.pathPending &&
                    agent.remainingDistance <= agent.stoppingDistance))
                {
                    SetRandomDestination();
                }
            }
        }
    }

    // -----------------------------------------------------
    // Strafing
    // -----------------------------------------------------

    private void StrafeAroundPlayer()
    {
        if (player == null || agent == null || !agent.isOnNavMesh)
            return;

        // NavMeshAgent für seitliche Bewegung einstellen
        agent.updateRotation = false;
        agent.speed = strafeSpeed;

        // Kleine Stopping Distance, damit der Agent das Seitwärtsziel erreicht
        agent.stoppingDistance = 0.1f;

        // Gegner schaut zum Spieler
        RotateTowardsPlayer();

        // Timer herunterzählen
        strafeTimer -= Time.deltaTime;

        // Nur nach Ablauf des Timers ein neues Ziel berechnen
        if (strafeTimer > 0f)
            return;

        strafeTimer = strafeChangeInterval;

        // Zufällige Richtung auswählen
        strafeDirection = Random.value > 0.5f ? 1 : -1;

        // Seitliche Richtung relativ zum Spieler berechnen
        Vector3 directionToPlayer = player.position - transform.position;
        directionToPlayer.y = 0f;

        if (directionToPlayer.sqrMagnitude < 0.001f)
            return;

        directionToPlayer.Normalize();

        Vector3 sideDirection =
            Vector3.Cross(Vector3.up, directionToPlayer) * strafeDirection;

        // Neues Ziel seitlich vom Gegner berechnen
        Vector3 targetPosition =
            transform.position + sideDirection * strafeDistance;

        // Prüfen, ob das Ziel auf dem NavMesh liegt
        NavMeshHit hit;

        if (NavMesh.SamplePosition(
            targetPosition,
            out hit,
            strafeDistance,
            agent.areaMask))
        {
            // NavMeshAgent bewegt den Gegner zum neuen Ziel
            agent.SetDestination(hit.position);
        }
        else
        {
            // Falls kein NavMesh-Punkt gefunden wurde, bald erneut versuchen
            strafeTimer = 0.3f;
        }
    }

    // =========================================================
    // RANDOM WALK
    // =========================================================

    private void SetRandomDestination()
    {
        Vector3 randomDirection =
            Random.insideUnitSphere * randomwalkRange;

        randomDirection += transform.position;

        NavMeshHit hit;

        // Prüfen, ob sich in der Nähe ein gültiger NavMesh-Punkt befindet.
        if (NavMesh.SamplePosition(
            randomDirection,
            out hit,
            randomwalkRange,
            NavMesh.AllAreas))
        {
            randomPoint = hit.position;

            agent.SetDestination(randomPoint);

            hasRandomPoint = true;
        }
        else
        {
            // Falls kein Punkt gefunden wurde, später erneut versuchen.
            hasRandomPoint = false;
        }
    }

    // =========================================================
    // ENEMY ALERT SYSTEM
    // =========================================================

    private void AlertOtherEnemies()
    {
        if (player == null)
            return;

        // Alle aktiven Gegner in der Szene finden.
        Enemy[] enemies = FindObjectsByType<Enemy>(
            FindObjectsSortMode.None
        );

        foreach (Enemy enemy in enemies)
        {
            if (enemy == this || enemy.isDead)
                continue;

            // Entfernung zwischen den beiden Gegnern berechnen.
            float distance = Vector3.Distance(
                transform.position,
                enemy.transform.position
            );

            // Nur Gegner innerhalb der Alarmreichweite informieren.
            if (distance <= alertRange)
            {
                enemy.lastKnownPlayerPosition = player.position;
                enemy.knowsPlayerPosition = true;
                enemy.investigateTimer = enemy.investigateTime;

                enemy.walkToPlayer = true;
                enemy.hasRandomPoint = false;
            }
        }
    }

    // =========================================================
    // DAMAGE AND DEATH
    // =========================================================

    public void TakeDamage(float damage)
    {
        // Tote Gegner können keinen weiteren Schaden erhalten.
        if (isDead || damage <= 0f)
            return;

        health -= damage;

        // Ein angegriffener Gegner wird aggressiv.
        isAggro = true;
        walkToPlayer = true;

        if (health <= 0f)
        {
            Die();
        }
    }

    private void Die()
    {
        if (isDead)
            return;

        isDead = true;

        // Andere Gegner in der Nähe alarmieren.
        AlertOtherEnemies();

        // Bewegung stoppen.
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.enabled = false;
        }

        // Collider deaktivieren, damit der tote Gegner
        // nicht mehr getroffen oder blockiert werden kann.
        Collider[] colliders = GetComponentsInChildren<Collider>();

        foreach (Collider col in colliders)
        {
            col.enabled = false;
        }

        // Gegner unsichtbar machen.
        // GameObject bleibt aktiv, damit die Coroutine weiterläuft.
        Renderer[] renderers = GetComponentsInChildren<Renderer>();

        foreach (Renderer rend in renderers)
        {
            rend.enabled = false;
        }

        // Respawn starten.
        respawnCoroutine = StartCoroutine(Respawn());
    }

    // =========================================================
    // RESPAWN
    // =========================================================

    private IEnumerator Respawn()
    {
        // Zufällige Respawn-Verzögerung bestimmen.
        float randomDelay = Random.Range(
            minRespawnDelay,
            maxRespawnDelay
        );

        yield return new WaitForSeconds(randomDelay);

        // Zufällige Position in der Nähe des Spawnpunkts suchen.
        Vector3 randomOffset =
            Random.insideUnitSphere * respawnRandomRange;

        randomOffset.y = 0f;

        Vector3 randomSpawnPos = spawnPos + randomOffset;

        NavMeshHit hit;

        // Prüfen, ob die neue Position auf dem NavMesh liegt.
        if (NavMesh.SamplePosition(
            randomSpawnPos,
            out hit,
            respawnRandomRange + 2f,
            NavMesh.AllAreas))
        {
            randomSpawnPos = hit.position;
        }
        else
        {
            // Falls kein gültiger Punkt gefunden wurde,
            // den ursprünglichen Spawnpunkt verwenden.
            randomSpawnPos = spawnPos;
        }

        // Gegner an die neue Position setzen.
        transform.position = randomSpawnPos;

        // NavMeshAgent wieder aktivieren.
        agent.enabled = true;

        if (!agent.Warp(randomSpawnPos))
        {
            Debug.LogWarning(
                "Enemy konnte nicht auf das NavMesh gesetzt werden: " +
                gameObject.name
            );
        }

        // Collider wieder aktivieren.
        Collider[] colliders = GetComponentsInChildren<Collider>();

        foreach (Collider col in colliders)
        {
            col.enabled = true;
        }

        // Renderer wieder sichtbar machen.
        Renderer[] renderers = GetComponentsInChildren<Renderer>();

        foreach (Renderer rend in renderers)
        {
            rend.enabled = true;
        }

        // Gegnerzustand zurücksetzen.
        health = maxHealth;

        isDead = false;
        isAggro = false;
        walkToPlayer = false;
        canSeePlayer = false;

        knowsPlayerPosition = false;
        investigateTimer = 0f;

        hasRandomPoint = false;

        respawnCoroutine = null;
    }

    // =========================================================
    // ROTATION
    // =========================================================

    private void RotateTowardsPlayer()
    {
        if (player == null)
            return;

        Vector3 direction = player.position - transform.position;

        // Nur horizontale Rotation.
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction);

        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            targetRotation,
            rotationSpeed * Time.deltaTime
        );
    }

    // =========================================================
    // PLAYER VISIBILITY
    // =========================================================

    private bool CanSeePlayer()
    {
        if (player == null)
            return false;

        Vector3 direction = player.position - transform.position;

        float distance = direction.magnitude;

        // Entfernung überprüfen.
        if (distance > viewRange)
            return false;

        // Sichtwinkel überprüfen.
        float angle = Vector3.Angle(
            transform.forward,
            direction
        );

        if (angle > viewAngle / 2f)
            return false;

        // Prüfen, ob ein Hindernis zwischen Enemy und Spieler liegt.
        if (Physics.Raycast(
            transform.position + Vector3.up,
            direction.normalized,
            distance,
            obstacleMask))
        {
            return false;
        }

        return true;
    }

    // =========================================================
    // DEBUG GIZMOS
    // =========================================================

    private void OnDrawGizmosSelected()
    {
        // Sichtreichweite.
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, viewRange);

        // Alarmreichweite.
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, alertRange);

        // Grenzen des Sichtfelds.
        Vector3 left = Quaternion.Euler(
            0f,
            -viewAngle / 2f,
            0f
        ) * transform.forward;

        Vector3 right = Quaternion.Euler(
            0f,
            viewAngle / 2f,
            0f
        ) * transform.forward;

        Gizmos.color = Color.red;

        Gizmos.DrawRay(
            transform.position,
            left * viewRange
        );

        Gizmos.DrawRay(
            transform.position,
            right * viewRange
        );
    }
}
