
using UnityEngine;

public class CoalPickup : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            Inventory inventory = other.GetComponent<Inventory>();

            if (inventory != null)
            {
                inventory.AddCoal(1);
                Destroy(gameObject);
            }
        }
    }
}
  