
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

        HB.SetMaxHealth((int)miningTime);
        HB.SetVisibility(false);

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
                HB.SetVisibility(true);
                waitCoroutine = StartCoroutine(Wait(inventory));
            }
        }
    }

    private void Update()
    {
        if (mining && miningTimer > 0)
        {
            miningTimer -= Time.deltaTime;

            miningTimer = Mathf.Max(0, miningTimer);

            HB.SetHealth(Mathf.CeilToInt(miningTimer));
        }

        if (miningTimer <= 0 && mining)
        {
            mining = false;
        }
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
            miningTimer = miningTime;
            mining = false;

            HB.SetVisibility(false);

            if (waitCoroutine != null)
            {
                StopCoroutine(waitCoroutine);
                waitCoroutine = null;
            }
        }
    }
}
