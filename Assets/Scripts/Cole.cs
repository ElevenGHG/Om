using System.Collections;
using UnityEngine;

public class CoalPickup : MonoBehaviour
{
    private Coroutine waitCoroutine;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Inventory inventory = other.GetComponent<Inventory>();

            if (inventory != null)
            {
                waitCoroutine = StartCoroutine(Wait(inventory));
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (waitCoroutine != null)
            {
                StopCoroutine(waitCoroutine);
                waitCoroutine = null;
            }
        }
    }

    IEnumerator Wait(Inventory inventory)
    {
        yield return new WaitForSeconds(10f);

        inventory.AddCoal(1);
        Destroy(gameObject);
    }
}