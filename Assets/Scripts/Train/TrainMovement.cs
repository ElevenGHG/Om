
using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 2f;
    public float boostSpeed = 10f;

    public TrainInventory inventory;

    private TriggerArea triggerArea;
    private Rigidbody trainRb;

    void Start()
    {
        triggerArea = GetComponentInChildren<TriggerArea>();
        trainRb = GetComponent<Rigidbody>();
        inventory = GetComponent<TrainInventory>();
    }

    void Update()
    {
        if (inventory != null && Input.GetKeyDown(KeyCode.F))
        {
            inventory.StartBoost();
        }
    }

    void FixedUpdate()
    {
        if (inventory == null)
            return;

        if (inventory.coal <= 0 && !inventory.BoostMode)
            return;

        float currentSpeed = inventory.BoostMode ? boostSpeed : speed;

        Vector3 movement = transform.forward * currentSpeed * Time.fixedDeltaTime;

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
