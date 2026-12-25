using UnityEngine;

public class Offen : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        Inventory inventory = other.GetComponent<Inventory>();
        TrainInventory trainInventory = GetComponentInParent<TrainInventory>();

        if (inventory == null || trainInventory == null)
            return;

        if (inventory.coal > 0)
        {
            inventory.MinusCoal(1);
            trainInventory.AddCoal(1);
        }
    }
}