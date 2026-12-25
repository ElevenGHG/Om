using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 2f;
    public TrainInventory inventory;

    private TriggerArea triggerArea;
    private Rigidbody trainRb;

   void Start()
{
    triggerArea = GetComponentInChildren<TriggerArea>();
    trainRb = GetComponent<Rigidbody>();
    inventory = GetComponent<TrainInventory>();
}

    void FixedUpdate()
{
    if (inventory == null)
        return;

    if (inventory.coal <= 0)
        return;
        
        Debug.Log("Zug bewegt sich!");
        Vector3 movement = Vector3.forward * speed * Time.fixedDeltaTime;

        if (trainRb != null)
            trainRb.MovePosition(trainRb.position + movement);
        else
            transform.position += movement;

        if (triggerArea == null)
            return;

        foreach (Rigidbody rb in triggerArea.rigidbodiesInTriggerArea)
        {
            if (rb != null && rb != trainRb)
                rb.MovePosition(rb.position + movement);
        }
    }
}