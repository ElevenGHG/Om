
using UnityEngine;

[DefaultExecutionOrder(1000)]
public class WallRunCameraEffect : MonoBehaviour
{
    [Header("Camera Tilt")]
    public float wallRunTiltAngle = 12f;
    public float tiltSmoothSpeed = 5f;

    [Header("Camera Offset")]
    public float wallRunSideOffset = 1.2f;
    public float offsetSmoothSpeed = 5f;

    private Quaternion originalRotation;
    private Vector3 originalPosition;

    private float currentTilt;
    private float currentOffset;

    private bool wallRunning;
    private bool wallOnRight;

    private void Awake()
    {
        originalRotation = transform.localRotation;
        originalPosition = transform.localPosition;
    }

    public void SetWallRun(bool active, bool rightWall)
    {
        wallRunning = active;
        wallOnRight = rightWall;
    }

    private void LateUpdate()
    {
        float targetTilt = 0f;
        float targetOffset = 0f;

        if (wallRunning)
        {
            targetTilt = wallOnRight
                ? -wallRunTiltAngle
                : wallRunTiltAngle;

            // Wall on right = player on right side of screen
            // Wall on left = player on left side of screen
            targetOffset = wallOnRight
                ? -wallRunSideOffset
                : wallRunSideOffset;
        }

        currentTilt = Mathf.Lerp(
            currentTilt,
            targetTilt,
            Time.deltaTime * tiltSmoothSpeed
        );

        currentOffset = Mathf.Lerp(
            currentOffset,
            targetOffset,
            Time.deltaTime * offsetSmoothSpeed
        );

        transform.localRotation =
            originalRotation *
            Quaternion.Euler(0f, 0f, currentTilt);

        transform.localPosition =
            originalPosition +
            new Vector3(currentOffset, 0f, 0f);
    }
}
