using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Verwaltet Lebenspunkte und Tod eines Allies.
/// </summary>
[DisallowMultipleComponent]
public class AllyLife : MonoBehaviour
{
    // Verzögerung, bevor das Objekt nach dem Tod zerstört wird.
    private const float DestroyDelay = 1f;

    [Header("Health")]
    [Min(1f)] public float maxHealth = 100f;

    public float CurrentHealth { get; private set; }
    public HealthBar HealthBar;
    public bool IsDead { get; private set; }

    private Ally ally;
    private NavMeshAgent agent;
    private AllyWeapon weapon;

    private void Awake()
    {
        CurrentHealth = maxHealth;

        HealthBar.SetMaxHealth((int)maxHealth);

        HealthBar.SetVisibility(true);

        ally = GetComponent<Ally>();
        agent = GetComponent<NavMeshAgent>();
        weapon = GetComponentInChildren<AllyWeapon>();
    }

    /// <summary>Fügt dem Ally Schaden zu.</summary>
    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0f)
            return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
        HealthBar.SetHealth((int)CurrentHealth);

        if (CurrentHealth <= 0f)
            Die();
    }

    private void Die()
    {
        if (IsDead)
            return;

        IsDead = true;

        HealthBar.SetVisibility(false);

        // Deaktiviert die KI. Dadurch trägt sich der Ally auch aus Ally.ActiveAllies aus
        // und wird von Gegnern nicht mehr als Ziel gewählt.
        if (ally != null)
            ally.enabled = false;

        if (agent != null)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            agent.enabled = false;
        }

        if (weapon != null)
        {
            weapon.ClearTarget();
            weapon.enabled = false;
        }

        // Bis zur Zerstörung sollen Projektile nicht mehr an der Leiche hängen bleiben.
        DisableColliders();

        Debug.Log($"{name} ist besiegt!");
        Destroy(gameObject, DestroyDelay);
    }

    private void DisableColliders()
    {
        foreach (Collider col in GetComponentsInChildren<Collider>())
            col.enabled = false;
    }
}