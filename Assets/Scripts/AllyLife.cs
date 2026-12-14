using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Verwaltet Lebenspunkte und Tod eines Allies.
/// </summary>
[DisallowMultipleComponent]
public class AllyLife : MonoBehaviour
{
    [Header("Health")]
    [Min(1f)] public float maxHealth = 100f;

    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    private Ally ally;
    private NavMeshAgent agent;
    private AllyWeapon weapon;

    private void Awake()
    {
        CurrentHealth = maxHealth;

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
        Debug.Log($"{name} hat noch {CurrentHealth:0} Leben.");

        if (CurrentHealth <= 0f)
            Die();
    }

    private void Die()
    {
        if (IsDead)
            return;

        IsDead = true;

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
            weapon.StopShooting();
            weapon.enabled = false;
        }

        Debug.Log($"{name} ist besiegt!");
        Destroy(gameObject, 1f);
    }
}
