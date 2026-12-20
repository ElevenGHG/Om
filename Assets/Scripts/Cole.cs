using TMPro;
using System.Collections;
using UnityEngine;

public class CoalPickup : MonoBehaviour
{
    HealthBar HB;


    private Coroutine waitCoroutine;
    public float CoolDownCole = 5f;
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Inventory inventory = other.GetComponent<Inventory>();

            if (inventory != null && waitCoroutine == null)
            {
                waitCoroutine = StartCoroutine(Wait(inventory));
            }
        }
    }

   

    IEnumerator Wait(Inventory inventory)
    {

        yield return new WaitForSeconds(CoolDownCole);

     

        inventory.AddCoal(1);
       

        Destroy(gameObject);
    }

     

    private Collider MiningRange;

    void Start()
    {
        MiningRange = GetComponentInChildren<Collider>();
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
}
