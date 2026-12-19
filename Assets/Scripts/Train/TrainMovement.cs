
using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 2f;

    private TriggerArea triggerArea;
    private Rigidbody trainRb;

    void Start()
    {
        triggerArea = GetComponentInChildren<TriggerArea>();
        trainRb = GetComponent<Rigidbody>();
    }

    void FixedUpdate()
    {
        Vector3 movement = Vector3.forward * speed * Time.fixedDeltaTime;

        if (trainRb != null)
        {
            trainRb.MovePosition(trainRb.position + movement);
        }
        else
        {
            transform.position += movement;
        }

        if (triggerArea == null)
            return;

        foreach (Rigidbody rb in triggerArea.rigidbodiesInTriggerArea)
        {
            if (rb != null && rb != trainRb)
            {
                rb.MovePosition(rb.position + movement);
            }
        }
    }
}
