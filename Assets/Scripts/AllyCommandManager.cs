using UnityEngine;

/// <summary>
/// Verteilt den Angriffsbefehl auf alle aktiven Allies.
/// Q weist das im Fadenkreuz getroffene EnemyTarget als Ziel zu.
/// </summary>
public class AllyCommandManager : MonoBehaviour
{
    [Header("References")]
    public Camera playerCamera;

    [Header("Settings")]
    [Min(0f)] public float commandRange = 150f;
    public LayerMask enemyLayer = ~0;

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Q))
            IssueAttackCommand();
    }

    private void IssueAttackCommand()
    {
        if (playerCamera == null)
        {
            Debug.LogError("AllyCommandManager: Player Camera fehlt!", this);
            return;
        }

        Ray ray = playerCamera.ViewportPointToRay(
            new Vector3(0.5f, 0.5f, 0f));

        if (!Physics.Raycast(
                ray,
                out RaycastHit hit,
                commandRange,
                enemyLayer,
                QueryTriggerInteraction.Ignore))
        {
            Debug.Log("Q: Kein Gegner im Fadenkreuz getroffen.");
            return;
        }

        EnemyTarget enemy = hit.collider.GetComponentInParent<EnemyTarget>();

        if (enemy == null || enemy.isDead)
        {
            Debug.Log("Q: Kein gültiger Gegner getroffen.");
            return;
        }

        int assigned = 0;
        Ally[] allies = FindObjectsByType<Ally>(FindObjectsSortMode.None);

        foreach (Ally ally in allies)
        {
            if (ally == null || !ally.isActiveAndEnabled)
                continue;

            ally.SetCommandTarget(enemy.transform);
            assigned++;
        }

        Debug.Log($"Angriffsziel: {enemy.name} | Ally-Befehle verteilt: {assigned}");
    }
}
