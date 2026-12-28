
using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 10f;
    public float boostSpeed = 100f;

    public TrainInventory inventory;

    private TriggerArea triggerArea;
    private Rigidbody trainRb;
    private CMFMovingPlatform movingPlatform;

    void Start()
    {
        triggerArea = GetComponentInChildren<TriggerArea>();
        trainRb = GetComponent<Rigidbody>();
        movingPlatform = GetComponent<CMFMovingPlatform>();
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
        if (inventory == null || movingPlatform == null)
            return;

        if (inventory.BoostMode)
        {
            movingPlatform.speed = boostSpeed;
            return;
        }

        if (inventory.coal <= 0)
        {
            movingPlatform.speed = 0f;
            return;
        }

        movingPlatform.speed = speed;
    }
}
