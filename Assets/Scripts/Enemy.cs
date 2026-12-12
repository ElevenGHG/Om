using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class Enemy : MonoBehaviour
{
    public Transform player; // Reference to the player's transform

    public float speed = 3f; // Speed at which the enemy moves towards the player
    public float respawnTime = 5f; // Time in seconds before the enemy respawns
    public float detectionRange = 20f;
    public float attackRange = 15f;
    public float viewRange = 30f;
    public float viewAngle = 90f;
    [Header("Rotation")]
    public float rotationSpeed = 5f;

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
        float distance = Vector3.Distance(transform.position, player.position);

        canSeePlayer = CanSeePlayer();

        if (distance <= detectionRange || isAggro || canSeePlayer)
        {
            walkToPlayer = true;
        }
        else
        {
            walkToPlayer = false;
        }

        if (walkToPlayer)
        {
            agent.SetDestination(player.position);

            RotateTowardsPlayer();
        }
        else
        {
            agent.SetDestination(spawnPos);
        }

        // Schießen, wenn der Spieler in AttackRange ist
        if (distance <= attackRange && enemyWeapon != null)
        {
            enemyWeapon.Shoot();
        }
    }

    public void TakeDamage(float damage)
    {
        health -= damage;

        isAggro = true;
        walkToPlayer = true;

        if (health <= 0)
        {
            isAggro = false;

            agent.ResetPath();

            transform.position = new Vector3(1000, 1000, 1000);

            StartCoroutine(Respawn());
        }
    }

    private IEnumerator Respawn()
    {
        yield return new WaitForSeconds(respawnTime);

        transform.position = spawnPos;

        health = 100f;
        isAggro = false;
        walkToPlayer = false;

        agent.Warp(spawnPos);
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