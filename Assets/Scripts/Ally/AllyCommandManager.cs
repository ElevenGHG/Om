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

    // Spieler-Objekt. Wird beim Zielen ignoriert, damit der Strahl nicht am eigenen Körper endet.
    private Transform playerOwner;

    private void Start()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;

        if (playerCamera != null)
            playerOwner = ShotUtility.ResolveOwner<PlayerLife>(playerCamera);
    }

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

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        // Spieler und Allies werden ignoriert: Ein Ally vor dem Fadenkreuz
        // soll den Befehl nicht blockieren.
        if (!ShotUtility.Raycast(
                ray.origin,
                ray.direction,
                commandRange,
                playerOwner,
                Shooter.Player,
                out RaycastHit hit,
                enemyLayer))
        {
            Debug.Log("Q: Kein Gegner im Fadenkreuz getroffen.");
            return;
        }

        EnemyTarget enemy = hit.collider.GetComponentInParent<EnemyTarget>();

        if (enemy == null || enemy.IsDead)
        {
            Debug.Log("Q: Kein gültiger Gegner getroffen.");
            return;
        }

        int assigned = 0;
        var allies = Ally.ActiveAllies;

        for (int i = 0; i < allies.Count; i++)
        {
            allies[i].SetCommandTarget(enemy);
            assigned++;
        }

        Debug.Log($"Angriffsziel: {enemy.name} | Ally-Befehle verteilt: {assigned}");
    }
}