using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Tilemaps;

public class Enemy : MonoBehaviour
{
    public Transform player; // Reference to the player's transform

    [Header("Enemy Alert")]
    public float alertRange = 15f;

    [Header("Random Respawn")]
    public float minRespawnDelay = 3f;
    public float maxRespawnDelay = 8f;

    public float respawnRandomRange = 3f;
    public float speed = 3f; // Speed at which the enemy moves towards the player
    public float respawnTime = 5f; // Time in seconds before the enemy respawns
    public float detectionRange = 20f;
    public float attackRange = 15f;
    public float viewRange = 30f;
    public float viewAngle = 90f;
    public float randomwalkRange = 10f; // Range for random walking when the player is not detected
    private Vector3 randomPoint;
    private bool hasRandomPoint = false;
    [Header("Rotation")]
    public float rotationSpeed = 5f;
    private Vector3 lastKnownPlayerPosition;
    private bool knowsPlayerPosition = false;

    public float investigateTime = 10f;
    private float investigateTimer = 0f;

    private EnemyWeapon enemyWeapon;

    public LayerMask obstacleMask;

    private bool walkToPlayer = false;
    private bool isAggro = false;
    private bool canSeePlayer = false;

    private NavMeshAgent agent; // Reference to the NavMeshAgent component

    private Vector3 spawnPos;

    public float health = 100f;

    private void Start()
    {
        spawnPos = transform.position;

        agent = GetComponent<NavMeshAgent>();

        enemyWeapon = GetComponentInChildren<EnemyWeapon>();

        agent.speed = speed;
        agent.stoppingDistance = attackRange;
    }

    public void Update()
    {
        if (player == null || agent == null)
            return;

        float distance = Vector3.Distance(transform.position, player.position);

        canSeePlayer = CanSeePlayer();

        // Spieler selbst entdeckt
        if (canSeePlayer || distance <= detectionRange || isAggro)
        {
            walkToPlayer = true;

            // Aktuelle Position merken
            lastKnownPlayerPosition = player.position;
            knowsPlayerPosition = true;

            investigateTimer = investigateTime;
        }
        else if (knowsPlayerPosition)
        {
            // Position untersuchen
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

        if (walkToPlayer)
        {
            if (canSeePlayer || isAggro || distance <= detectionRange)
            {
                agent.SetDestination(player.position);
                RotateTowardsPlayer();
            }
            else
            {
                // Zur zuletzt bekannten Position laufen
                agent.SetDestination(lastKnownPlayerPosition);
            }

            hasRandomPoint = false;
        }
        else
        {
            if (!hasRandomPoint ||
                (!agent.pathPending &&
                agent.remainingDistance <= agent.stoppingDistance))
            {
                SetRandomDestination();
            }
        }

        if (distance <= attackRange && enemyWeapon != null && canSeePlayer)
        {
            enemyWeapon.Shoot();
        }
    }

    private void AlertOtherEnemies()
    {
        Enemy[] enemies = FindObjectsByType<Enemy>(FindObjectsSortMode.None);

        foreach (Enemy enemy in enemies)
        {
            if (enemy == this)
                continue;

            // Entfernung zwischen den Gegnern prüfen
            float distance = Vector3.Distance(
                transform.position,
                enemy.transform.position
            );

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

    private void SetRandomDestination()
    {
        Vector3 randomDirection = Random.insideUnitSphere * randomwalkRange;

        randomDirection += transform.position;

        NavMeshHit hit;

        if (NavMesh.SamplePosition(randomDirection, out hit, randomwalkRange, NavMesh.AllAreas))
        {
            randomPoint = hit.position;

            agent.SetDestination(randomPoint);

            hasRandomPoint = true;
        }
    }

    public void TakeDamage(float damage)
    {
        if (health <= 0)
            return;

        health -= damage;

        isAggro = true;
        walkToPlayer = true;

        if (health <= 0)
        {
            // Nur Gegner in der Nähe alarmieren
            AlertOtherEnemies();

            isAggro = false;

            agent.ResetPath();
            agent.enabled = false;

            gameObject.SetActive(false);

            StartCoroutine(Respawn());
        }
    }

    private IEnumerator Respawn()
    {
        float randomDelay = Random.Range(
            minRespawnDelay,
            maxRespawnDelay
        );

        yield return new WaitForSeconds(randomDelay);

        Vector3 randomOffset = Random.insideUnitSphere * respawnRandomRange;
        randomOffset.y = 0f;

        Vector3 randomSpawnPos = spawnPos + randomOffset;

        NavMeshHit hit;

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
            randomSpawnPos = spawnPos;
        }

        transform.position = randomSpawnPos;

        agent.enabled = true;
        agent.Warp(randomSpawnPos);

        health = 100f;
        isAggro = false;
        walkToPlayer = false;
        knowsPlayerPosition = false;
        hasRandomPoint = false;

        gameObject.SetActive(true);
    }

    private void RotateTowardsPlayer()
    {
        if (player == null)
            return;

        Vector3 direction = player.position - transform.position;

        // Nur horizontale Rotation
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

    private bool CanSeePlayer()
    {
        Vector3 direction = player.position - transform.position;

        float distance = direction.magnitude;

        // Entfernung überprüfen
        if (distance > viewRange)
            return false;

        // Sichtwinkel überprüfen
        float angle = Vector3.Angle(
            transform.forward,
            direction
        );

        if (angle > viewAngle / 2f)
            return false;

        // Überprüfen, ob eine Wand im Weg ist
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

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;

        // Sichtreichweite
        Gizmos.DrawWireSphere(transform.position, viewRange);

        // Linke und rechte Grenze des Sichtfelds
        Vector3 left = Quaternion.Euler(
            0, -viewAngle / 2f, 0
        ) * transform.forward;

        Vector3 right = Quaternion.Euler(
            0, viewAngle / 2f, 0
        ) * transform.forward;

        Gizmos.color = Color.red;

        Gizmos.DrawRay(transform.position, left * viewRange);
        Gizmos.DrawRay(transform.position, right * viewRange);
    }
}