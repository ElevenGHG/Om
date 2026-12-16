using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 2f;
    TriggerArea triggerArea;

    void Start()
    {
        triggerArea = GetComponentInChildren<TriggerArea>();
    }

    void FixedUpdate()
    {
        Vector3 movement = Vector3.forward * speed * Time.fixedDeltaTime;

        transform.Translate(movement);

        if (triggerArea == null)
            return;

        for (int i = 0; i < triggerArea.rigidbodiesInTriggerArea.Count; i++)
        {
            Rigidbody rb = triggerArea.rigidbodiesInTriggerArea[i];

            if (rb != null)
            {
                rb.MovePosition(rb.position + movement);
            }
        }
    }
}