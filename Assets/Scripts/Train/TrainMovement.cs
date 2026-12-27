
using UnityEngine;
using CMF;

public class TrainMovement : MonoBehaviour
{
    public float speed = 2f;
    public float boostSpeed = 10f;

    public TrainInventory inventory;

    private TriggerArea triggerArea;
    private Rigidbody trainRb;
    private CMFMovingPlatform CMFMovingPlatform;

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

        speed = 100;
        

    }
}

