using TMPro;
using System.Collections;
using UnityEngine;

public class CoalPickup : MonoBehaviour
{
    public HealthBar HB;

    private Collider MiningRange;

    private Coroutine waitCoroutine;

    bool mining;

    public float miningTime;
    float miningTimer;

    void Start()
    {
        MiningRange = GetComponentInChildren<Collider>();

        HB.enemyHealthBar = true;

        HB.SetMaxHealth((int)miningTime);

        mining = false;
        miningTimer = miningTime;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            mining = true;

            miningTimer = miningTime;

            Inventory inventory = other.GetComponent<Inventory>();

            if (inventory != null && waitCoroutine == null)
            {
                waitCoroutine = StartCoroutine(Wait(inventory));
            }
        }
    }

    private void Update()
    {
        if (mining && miningTimer > 0)
        {
            miningTimer -= Time.deltaTime;

            // Verhindert negative Werte
            miningTimer = Mathf.Max(0, miningTimer);

            // Healthbar kontinuierlich aktualisieren
            HB.SetHealth(Mathf.CeilToInt(miningTimer));
        }

        if (miningTimer <= 0 && mining)
        {
            mining = false;
        }

        HB.SetHealth(miningTimer);
    }


    IEnumerator Wait(Inventory inventory)
    {
        yield return new WaitForSeconds(miningTime);

        inventory.AddCoal(1);

        mining = false;

        Destroy(gameObject);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            mining = false;

            if (waitCoroutine != null)
            {
                StopCoroutine(waitCoroutine);
                waitCoroutine = null;
            }
        }
    }
}
