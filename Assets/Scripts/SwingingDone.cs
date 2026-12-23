using UnityEngine;
using CMF;

public class SwingingDone : MonoBehaviour
{
    [Header("References")]
    public LineRenderer lr;
    public Transform gunTip, cam;
    public LayerMask whatIsGrappleable; // Player-Layer NICHT auswaehlen
    public AdvancedWalkerController controller;
    public Collider playerCollider;     // Collider des Spielers
    public MovementAbilities abilities;

    [Header("Swinging")]
    public float maxSwingDistance = 25f;
    public float spring = 4.5f;
    public float damper = 7f;
    public float massScale = 4.5f;

    [Header("OdmGear (Beschleunigung in m/s^2)")]
    public float horizontalThrust = 10f;
    public float cablePullThrust = 15f;
    public float extendCableSpeed = 2f;

    [Header("Prediction")]
    public RaycastHit predictionHit;
    public float predictionSphereCastRadius = 2f;
    public Transform predictionPoint;

    [Header("Input")]
    public KeyCode swingKey = KeyCode.Mouse0;

    public bool IsSwinging { get; private set; }

    private Vector3 swingPoint;
    private Vector3 currentGrapplePosition;
    private float minRopeLength, maxRopeLength;

    // Mitte des Spielers (der CMF-Pivot liegt an den Fuessen)
    private Vector3 PlayerCenter => playerCollider.bounds.center;

    private void Update()
    {
        CheckForSwingPoints();

        if (Input.GetKeyDown(swingKey)) StartSwing();
        if (Input.GetKeyUp(swingKey)) StopSwing();
    }

    // Physik gehoert in FixedUpdate, dort laeuft auch der CMF-Controller
    private void FixedUpdate()
    {
        if (!IsSwinging) return;

        OdmGearMovement();
        ApplyRope();
    }

    private void LateUpdate()
    {
        DrawRope();
    }

    private void OnDisable()
    {
        StopSwing();
    }

    private void CheckForSwingPoints()
    {
        if (IsSwinging) return;

        // Option 1 - direkter Treffer
        bool found = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit,
            maxSwingDistance, whatIsGrappleable, QueryTriggerInteraction.Ignore);

        // Option 2 - vorhergesagter Treffer
        if (!found)
            found = Physics.SphereCast(cam.position, predictionSphereCastRadius, cam.forward, out hit,
                maxSwingDistance, whatIsGrappleable, QueryTriggerInteraction.Ignore);

        predictionHit = hit;

        predictionPoint.gameObject.SetActive(found);
        if (found) predictionPoint.position = hit.point;
    }

    private void StartSwing()
    {
        if (IsSwinging || predictionHit.collider == null) return;

        // beendet zuerst jede andere aktive Faehigkeit
        abilities.Begin(MovementAbility.Swing, StopSwing);

        IsSwinging = true;
        swingPoint = predictionHit.point;
        SetRopeLength(Vector3.Distance(PlayerCenter, swingPoint));

        lr.positionCount = 2;
        currentGrapplePosition = gunTip.position;
    }

    public void StopSwing()
    {
        if (!IsSwinging) return;

        IsSwinging = false;
        lr.positionCount = 0;
        abilities.End(MovementAbility.Swing);
    }

    private void SetRopeLength(float distance)
    {
        maxRopeLength = distance * 0.8f;
        minRopeLength = distance * 0.25f;
    }

    // Ersetzt den SpringJoint
    private void ApplyRope()
    {
        Vector3 toPoint = swingPoint - PlayerCenter;
        float distance = toPoint.magnitude;
        if (distance < 0.01f) return;

        float stretch = 0f;
        if (distance > maxRopeLength) stretch = distance - maxRopeLength;
        else if (distance < minRopeLength) stretch = distance - minRopeLength;

        if (stretch == 0f) return; // Seil ist locker

        Vector3 direction = toPoint / distance;
        float speedTowardsPoint = Vector3.Dot(controller.GetMomentum(), direction);
        float acceleration = (stretch * spring - speedTowardsPoint * damper) * massScale;

        controller.AddMomentum(direction * acceleration * Time.fixedDeltaTime);
    }

    private void OdmGearMovement()
    {
        Vector3 up = controller.transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(cam.forward, up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cam.right, up).normalized;

        Vector3 thrust = Vector3.zero;

        if (Input.GetKey(KeyCode.D)) thrust += right * horizontalThrust;
        if (Input.GetKey(KeyCode.A)) thrust -= right * horizontalThrust;
        if (Input.GetKey(KeyCode.W)) thrust += forward * horizontalThrust;

        // Seil einziehen
        if (Input.GetKey(KeyCode.Space))
        {
            Vector3 toPoint = swingPoint - PlayerCenter;
            thrust += toPoint.normalized * cablePullThrust;
            SetRopeLength(toPoint.magnitude);
        }

        // Seil verlaengern
        if (Input.GetKey(KeyCode.S))
            SetRopeLength(Vector3.Distance(PlayerCenter, swingPoint) + extendCableSpeed);

        controller.AddMomentum(thrust * Time.fixedDeltaTime);
    }

    private void DrawRope()
    {
        if (!IsSwinging) return;

        currentGrapplePosition =
            Vector3.Lerp(currentGrapplePosition, swingPoint, Time.deltaTime * 8f);

        lr.SetPosition(0, gunTip.position);
        lr.SetPosition(1, currentGrapplePosition);
    }
}