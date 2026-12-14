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

    private NavMeshAgent agent;
    private AllyWeapon allyWeapon;

    private Transform currentTarget;
    private Transform commandTarget;

    private bool moveToPlayer;
    private bool stayInPlace;
    private bool hasAttackCommand;
    private bool canSeeEnemy;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        allyWeapon = GetComponentInChildren<AllyWeapon>();

        agent.speed = speed;
        agent.stoppingDistance = stoppingDistance;
    }

    public Transform GetAimPoint()
    {
        return aimPoint != null ? aimPoint : transform;
    }

    /// <summary>Wird vom AllyCommandManager aufgerufen.</summary>
    public void SetCommandTarget(Transform target)
    {
        if (target == null)
            return;

        commandTarget = target;
        currentTarget = target;
        hasAttackCommand = true;
        moveToPlayer = false;
        stayInPlace = false;
    }

    private void Update()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        HandleInput();

        if (hasAttackCommand)
            UpdateCommandTarget();
        else
            FindEnemy();

        UpdateWeaponTarget();
        HandleTargetOrMovement();
    }

    private void HandleInput()
    {
        if (Input.GetKeyDown(KeyCode.F))
        {
            ClearAttackCommand();
            moveToPlayer = true;
            stayInPlace = false;
        }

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
        hasAttackCommand = false;
        commandTarget = null;
        currentTarget = null;
        canSeeEnemy = false;

        if (allyWeapon != null)
            allyWeapon.StopShooting();
    }

    private void UpdateCommandTarget()
    {
        if (commandTarget == null || !commandTarget.gameObject.activeInHierarchy)
        {
            ClearAttackCommand();
            return;
        }

        EnemyTarget enemy = commandTarget.GetComponent<EnemyTarget>();
        if (enemy != null && enemy.isDead)
        {
            ClearAttackCommand();
            return;
        }

        currentTarget = commandTarget;
        canSeeEnemy = HasClearShot(commandTarget);
    }

    private void UpdateWeaponTarget()
    {
        if (allyWeapon == null)
            return;

        allyWeapon.SetTarget(currentTarget);
        allyWeapon.allowShooting = false;
    }

    private void HandleTargetOrMovement()
    {
        if (currentTarget == null)
        {
            HandleNormalMovement();
            return;
        }

        float distance = Vector3.Distance(transform.position, currentTarget.position);

        if (distance <= attackRange && canSeeEnemy)
            AttackEnemy();
        else
            MoveTowardsEnemy();
    }

    private void FindEnemy()
    {
        currentTarget = null;
        canSeeEnemy = false;

        Collider[] colliders = Physics.OverlapSphere(
            transform.position,
            detectionRange,
            enemyLayer,
            QueryTriggerInteraction.Ignore);

        float closestSqrDistance = float.PositiveInfinity;

        foreach (Collider enemyCollider in colliders)
        {
            EnemyTarget targetInfo =
                enemyCollider.GetComponentInParent<EnemyTarget>();

            if (targetInfo == null || targetInfo.isDead)
                continue;

            Transform candidate = targetInfo.transform;
            float sqrDistance = (candidate.position - transform.position).sqrMagnitude;

            if (sqrDistance >= closestSqrDistance || !CanSeeEnemy(candidate))
                continue;

            closestSqrDistance = sqrDistance;
            currentTarget = candidate;
            canSeeEnemy = true;
        }
    }

    private bool CanSeeEnemy(Transform enemy)
    {
        if (enemy == null)
            return false;

        Vector3 direction = enemy.position - GetAimPoint().position;
        float distance = direction.magnitude;

        if (distance > viewRange)
            return false;

        if (Vector3.Angle(transform.forward, direction) > viewAngle * 0.5f)
            return false;

        return !Physics.Raycast(
            GetAimPoint().position,
            direction.normalized,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    private bool HasClearShot(Transform target)
    {
        if (target == null)
            return false;

        EnemyTarget targetInfo = target.GetComponent<EnemyTarget>();
        Vector3 destination = targetInfo != null
            ? targetInfo.GetAimPoint().position
            : target.position;

        Vector3 origin = GetAimPoint().position;
        Vector3 direction = destination - origin;
        float distance = direction.magnitude;

        if (distance <= 0.01f)
            return true;

        return !Physics.Raycast(
            origin,
            direction.normalized,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    private void AttackEnemy()
    {
        StopAgent();
        RotateTowards(currentTarget);

        if (allyWeapon != null)
        {
            allyWeapon.allowShooting = true;
            allyWeapon.Shoot();
        }
    }

    private void MoveTowardsEnemy()
    {
        if (currentTarget == null)
            return;

        agent.isStopped = false;
        agent.SetDestination(currentTarget.position);
        RotateTowards(currentTarget);
    }

    private void HandleNormalMovement()
    {
        if (stayInPlace)
        {
            StopAgent();
        }
        else if (moveToPlayer && player != null)
        {
            FollowPlayer();
        }
        else
        {
            StopAgent();
        }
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
        if (target == null)
            return;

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
