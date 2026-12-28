using UnityEngine;
using UnityEngine.AI;
using System.Collections;

[RequireComponent(typeof(NavMeshAgent))]
public class EnemyMovement : MonoBehaviour
{
    public Transform player;
    public float speed = 3.5f;
    // Alles, was Boden oder Wand ist (Enemy-, Ally- und Player-Layer abwählen!)
    public LayerMask environmentMask = ~0;

    [Header("Climbing")]
    public float climbSpeed = 2f;
    public float wallCheckDistance = 1.5f;
    public float maxClimbHeight = 6f;

    [Header("Dropping")]
    public float maxDropHeight = 8f;
    public float gravity = 20f;

    [Header("Dash")]
    public float dashMinDistance = 8f;   // erst ab dieser Entfernung
    public float dashDistance = 5f;
    public float dashSpeed = 18f;
    public float dashCooldown = 4f;
    // Alles, was den Dash blockiert (Wände, andere Figuren)
    public LayerMask dashBlockMask = ~0;

    [Header("Sprung")]
    public float maxJumpDistance = 6f;
    public float maxJumpUp = 1.5f;
    public float jumpArc = 1.5f;       // Höhe des Bogens
    public float jumpDuration = 0.6f;

    [Header("Alert")]
    public float detectionRadius = 10f;
    public float loseRadius = 20f;
    public float damageAlertTime = 8f; // so lange sucht er nach Schaden auf jeden Fall

    [Header("Nahkampf")]
    public float attackRange = 2f;
    public float attackDamage = 10f;
    public float attackCooldown = 1.5f;
    public float attackWindup = 0.4f;  // Ausholzeit, in der man ausweichen kann

    [Header("Leben")]
    public float maxHealth = 100f;
    public float health;

    [Header("Allgemein")]
    public float minHeightDifference = 1f;
    public float cooldown = 0.5f;

    private NavMeshAgent agent;
    private NavMeshPath path;
    private Rigidbody body;
    private bool isTraversing;
    private float nextCheckTime;
    private float nextDashTime;
    private bool isAlerted;
    private float nextAttackTime;
    private float forcedAlertUntil;

    // Von welcher Plattform gerade gedroppt wurde (verhindert Hin und Her)
    private Collider droppedFrom;
    private float climbBackBlockedUntil;

    // Abstand zwischen Pivot und Füßen
    private float FeetOffset => agent.baseOffset * transform.localScale.y;
    private Vector3 Feet => transform.position - Vector3.up * FeetOffset;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        body = GetComponent<Rigidbody>();
        path = new NavMeshPath();
        agent.speed = speed;

        // Die Physik darf nicht gegen den Agent arbeiten
        if (body != null) body.isKinematic = true;
    }

    void OnEnable()
    {
        // Sauberer Zustand, z.B. nach einem Respawn
        isTraversing = false;
        agent.enabled = true;
        if (agent.isOnNavMesh) agent.isStopped = false;
        nextDashTime = Time.time + dashCooldown;
        health = maxHealth;
        isAlerted = false;
        forcedAlertUntil = 0f;
    }

    void Update()
    {
        if (isTraversing || player == null || !agent.isOnNavMesh)
            return;

        UpdateAlert();
        if (!isAlerted)
            return;

        Vector3 target = player.position;
        if (NavMesh.SamplePosition(player.position, out NavMeshHit navHit, 2f, NavMesh.AllAreas))
            target = navHit.position;

        agent.SetDestination(target);

        if (TryAttack())
            return;

        if (TryDash())
            return;

        if (Time.time < nextCheckTime)
            return;
        nextCheckTime = Time.time + 0.2f;

        // Gibt es einen normalen Weg (Rampe, Treppe), dann den nehmen
        if (agent.CalculatePath(target, path) && path.status == NavMeshPathStatus.PathComplete)
            return;

        float heightDifference = target.y - Feet.y;

        // Spieler höher: zuerst versuchen, direkt hier hochzuklettern
        if (heightDifference > minHeightDifference && TryClimb())
            return;

        // Lücke zur nächsten Plattform: springen
        if (IsAtPathEnd() && TryJump())
            return;

        // Spieler tiefer ODER der Weg endet hier (z.B. an der Kante): runter
        if (heightDifference < -minHeightDifference || IsAtPathEnd())
            TryDrop();
    }

    void UpdateAlert()
    {
        float distance = Vector3.Distance(transform.position, player.position);

        if (distance <= detectionRadius)
        {
            isAlerted = true;
        }
        else if (isAlerted && distance > loseRadius && Time.time > forcedAlertUntil)
        {
            isAlerted = false;
            agent.ResetPath(); // Suche abbrechen
        }
    }

    public void TakeDamage(float damage)
    {
        if (health <= 0f)
            return;

        health -= damage;
        isAlerted = true;
        forcedAlertUntil = Time.time + damageAlertTime;

        if (health <= 0f)
            Die();
    }

    void Die()
    {
        Destroy(gameObject); // hier ggf. an dein Respawn-System anpassen
    }

    bool TryJump()
    {
        Vector3 playerFlat = player.position;
        playerFlat.y = Feet.y;
        float currentDistance = Vector3.Distance(Feet, playerFlat);

        foreach (Vector3 direction in GetCheckDirections())
        {
            for (float d = agent.radius * 2f + 1f; d <= maxJumpDistance; d += 0.5f)
            {
                Vector3 probe = Feet + direction * d + Vector3.up * (maxJumpUp + 0.2f);

                if (!Physics.Raycast(probe, Vector3.down, out RaycastHit ground,
                        maxJumpUp + 1.7f, environmentMask, QueryTriggerInteraction.Ignore))
                    continue;

                if (!NavMesh.SamplePosition(ground.point, out NavMeshHit landing, 0.3f, NavMesh.AllAreas))
                    continue;

                // Kann er normal hinlaufen, ist kein Sprung nötig
                if (!NavMesh.Raycast(Feet, landing.position, out _, NavMesh.AllAreas))
                    continue;

                // Der Sprung muss ihn näher zum Spieler bringen
                Vector3 landingFlat = landing.position;
                landingFlat.y = Feet.y;
                if (Vector3.Distance(landingFlat, playerFlat) >= currentDistance - 1f)
                    continue;

                // Flugbahn frei?
                Vector3 lift = Vector3.up * (agent.radius + jumpArc);
                Vector3 path3d = landing.position - Feet;
                if (Physics.SphereCast(Feet + lift, agent.radius, path3d.normalized, out _,
                        path3d.magnitude, environmentMask, QueryTriggerInteraction.Ignore))
                    continue;

                StartCoroutine(Jump(landing.position, direction));
                return true;
            }
        }

        return false;
    }

    IEnumerator Jump(Vector3 landing, Vector3 direction)
    {
        BeginTraversal(direction);

        Vector3 start = transform.position;
        Vector3 end = landing + Vector3.up * FeetOffset;

        for (float t = 0f; t < 1f; t += Time.deltaTime / jumpDuration)
        {
            Vector3 position = Vector3.Lerp(start, end, t);
            position.y += jumpArc * 4f * t * (1f - t); // Parabel
            transform.position = position;
            yield return null;
        }

        transform.position = end;
        EndTraversal(landing);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, loseRadius);
    }

    bool IsAtPathEnd()
    {
        Vector3[] corners = path.corners;
        if (corners.Length == 0)
            return false;

        float range = agent.stoppingDistance + 0.6f;
        return Vector3.Distance(Feet, corners[corners.Length - 1]) <= range;
    }

    // Prüft zuerst Richtung Spieler, dann schräg und seitlich
    Vector3[] GetCheckDirections()
    {
        Vector3 forward = player.position - transform.position;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.1f ? forward.normalized : transform.forward;

        float[] angles = { 0f, 45f, -45f, 90f, -90f };
        Vector3[] directions = new Vector3[angles.Length];

        for (int i = 0; i < angles.Length; i++)
            directions[i] = Quaternion.Euler(0f, angles[i], 0f) * forward;

        return directions;
    }

    bool TryClimb()
    {
        foreach (Vector3 direction in GetCheckDirections())
        {
            if (!Physics.Raycast(Feet + Vector3.up * 0.5f, direction, out RaycastHit wall,
                    wallCheckDistance, environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            if (!wall.collider.CompareTag("Climbable"))
                continue;

            // Von oben nach unten die Oberkante hinter der Wand suchen
            Vector3 probe = wall.point - wall.normal * (agent.radius + 0.5f);
            probe.y = Feet.y + maxClimbHeight + 0.5f;

            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit top,
                    maxClimbHeight + 0.5f, environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            if (top.point.y - Feet.y < minHeightDifference)
                continue;

            if (!NavMesh.SamplePosition(top.point, out NavMeshHit landing, 1f, NavMesh.AllAreas))
                continue;

            if (Mathf.Abs(landing.position.y - top.point.y) > 0.3f)
                continue;

            // Nicht sofort wieder auf die Plattform, die er gerade verlassen hat
            if (top.collider == droppedFrom && Time.time < climbBackBlockedUntil)
                continue;

            StartCoroutine(Climb(landing.position, -wall.normal));
            return true;
        }

        return false;
    }

    void TryDrop()
    {
        // Weit genug raus, damit der Körper an der Kante vorbeikommt
        float distance = agent.radius * 2f + 0.5f;

        foreach (Vector3 direction in GetCheckDirections())
        {
            // Wand oder Geländer im Weg?
            if (Physics.Raycast(Feet + Vector3.up * 0.5f, direction, distance,
                    environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            Vector3 probe = Feet + direction * distance + Vector3.up * 0.2f;

            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit ground,
                    maxDropHeight + 0.2f, environmentMask, QueryTriggerInteraction.Ignore))
                continue;

            if (Feet.y - ground.point.y < minHeightDifference)
                continue; // keine Kante

            if (!NavMesh.SamplePosition(ground.point, out NavMeshHit landing, 0.8f, NavMesh.AllAreas))
                continue;

            if (Physics.Raycast(Feet + Vector3.up * 0.2f, Vector3.down, out RaycastHit current,
                    1f, environmentMask, QueryTriggerInteraction.Ignore))
            {
                droppedFrom = current.collider;
                climbBackBlockedUntil = Time.time + 4f;
            }

            StartCoroutine(Drop(landing.position, direction));
            return;
        }
    }

    bool IsPlayerInMeleeRange()
    {
        Vector3 toPlayer = player.position - transform.position;
        if (Mathf.Abs(toPlayer.y) > 1.5f)
            return false;

        toPlayer.y = 0f;
        if (toPlayer.magnitude > attackRange)
            return false;

        // Nicht durch Wände schlagen
        return !Physics.Linecast(transform.position, player.position,
            environmentMask, QueryTriggerInteraction.Ignore);
    }

    bool TryAttack()
    {
        bool inRange = IsPlayerInMeleeRange();
        agent.isStopped = inRange;

        if (!inRange)
            return false;

        agent.velocity = Vector3.zero;
        FacePlayer();

        if (Time.time >= nextAttackTime)
            StartCoroutine(Attack());

        return true;
    }

    void FacePlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(direction);
    }

    IEnumerator Attack()
    {
        isTraversing = true; // solange nichts anderes machen
        nextAttackTime = Time.time + attackCooldown;

        yield return new WaitForSeconds(attackWindup);

        // Nur treffen, wenn der Spieler noch in Reichweite ist
        if (player != null && IsPlayerInMeleeRange())
            player.SendMessage("TakeDamage", attackDamage);

        isTraversing = false;
    }

    bool TryDash()
    {
        if (Time.time < nextDashTime)
            return false;

        Vector3 toPlayer = player.position - transform.position;

        // Nur auf ungefähr gleicher Höhe und aus größerer Entfernung
        if (Mathf.Abs(toPlayer.y) > minHeightDifference)
            return false;

        toPlayer.y = 0f;
        if (toPlayer.magnitude < dashMinDistance)
            return false;

        // Gegner muss schon ungefähr zum Spieler schauen
        Vector3 direction = toPlayer.normalized;
        if (Vector3.Angle(transform.forward, direction) > 20f)
            return false;

        // Keine Kante oder Lücke auf der Strecke (NavMesh)
        if (NavMesh.Raycast(Feet, Feet + direction * dashDistance, out _, NavMesh.AllAreas))
            return false;

        // Genug Platz für den Körper
        Vector3 bottom = Feet + Vector3.up * (agent.radius + 0.1f);
        Vector3 top = Feet + Vector3.up * Mathf.Max(agent.height - agent.radius, agent.radius + 0.1f);

        if (Physics.CapsuleCast(bottom, top, agent.radius, direction, dashDistance,
                dashBlockMask, QueryTriggerInteraction.Ignore))
            return false;

        StartCoroutine(Dash(direction));
        return true;
    }

    IEnumerator Dash(Vector3 direction)
    {
        isTraversing = true;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        transform.rotation = Quaternion.LookRotation(direction);

        float moved = 0f;
        while (moved < dashDistance)
        {
            float step = Mathf.Min(dashSpeed * Time.deltaTime, dashDistance - moved);
            agent.Move(direction * step); // bleibt auf dem NavMesh
            moved += step;
            yield return null;
        }

        agent.isStopped = false;
        nextDashTime = Time.time + dashCooldown;
        isTraversing = false;
    }

    IEnumerator Climb(Vector3 landing, Vector3 direction)
    {
        BeginTraversal(direction);

        Vector3 end = landing + Vector3.up * FeetOffset;
        Vector3 above = new Vector3(transform.position.x, end.y + 0.2f, transform.position.z);

        yield return MoveTo(above, climbSpeed);                              // hoch
        yield return MoveTo(new Vector3(end.x, above.y, end.z), climbSpeed); // über die Kante
        yield return MoveTo(end, climbSpeed);                                // absetzen

        EndTraversal(landing);
    }

    IEnumerator Drop(Vector3 landing, Vector3 direction)
    {
        BeginTraversal(direction);

        Vector3 end = landing + Vector3.up * FeetOffset;

        // Erst über die Kante hinaus, dann fallen
        yield return MoveTo(new Vector3(end.x, transform.position.y, end.z), speed);

        float fallSpeed = 0f;
        while (transform.position.y > end.y)
        {
            fallSpeed += gravity * Time.deltaTime;
            transform.position = Vector3.MoveTowards(transform.position, end, fallSpeed * Time.deltaTime);
            yield return null;
        }

        EndTraversal(landing);
    }

    IEnumerator MoveTo(Vector3 target, float moveSpeed)
    {
        while ((transform.position - target).sqrMagnitude > 0.0001f)
        {
            transform.position = Vector3.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);
            yield return null;
        }
    }

    void BeginTraversal(Vector3 direction)
    {
        isTraversing = true;
        agent.enabled = false;

        direction.y = 0f;
        transform.rotation = Quaternion.LookRotation(direction);
    }

    void EndTraversal(Vector3 landing)
    {
        agent.enabled = true;
        agent.Warp(landing); // setzt den Agent sauber aufs NavMesh

        nextCheckTime = Time.time + cooldown;
        isTraversing = false;
    }
}