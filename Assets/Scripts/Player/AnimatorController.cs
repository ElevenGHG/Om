using UnityEngine;
using CMF;
using UnityEngine.Jobs;
using UnityEngine.Rendering;
using Unity.VectorGraphics;

public class AnimatorController : MonoBehaviour
{
    // component references
    AdvancedWalkerController controller;
    Animator animator;
    public Transform characterMeshTransform;

    // current mesh transform direction
    Vector3 currentMeshDirection;

    // Lerp value
    public float lerpValue = 20f;

    // saved velocities and speeds
    float currentTurnSpeed;
    Vector3 currentMovementVelocity;
    Vector3 currentMomentum;

    void Awake()
    {
        controller = GetComponent<AdvancedWalkerController>();
        animator = GetComponentInChildren<Animator>();

        currentMeshDirection = characterMeshTransform.forward;
    }

    void Update()
    {
        // handle grounded state
        bool _isGrounded = controller.IsGrounded();
        animator.SetBool("isGrounded", _isGrounded);

        // handle movement velocity
        Vector3 _MovementVelocity = controller.GetMovementVelocity();

        // Smooth movement velocity
        currentMovementVelocity = Vector3.Lerp(currentMovementVelocity, _MovementVelocity, Time.deltaTime * lerpValue);

        // pass total movement speed to animator
        animator.SetFloat("totalMovementSpeed", currentMovementVelocity.magnitude);

        // Calculate forward speed
        float _forwardSpeed = VectorMath.GetDotProduct(currentMovementVelocity, characterMeshTransform.forward);
        // Calculate sideward speed
        float _sidewardSpeed = VectorMath.GetDotProduct(currentMovementVelocity, characterMeshTransform.right);

        // pass forward and sideward speed to animator
        animator.SetFloat("SpeedForward", _forwardSpeed);
        animator.SetFloat("SpeedSideward", _sidewardSpeed);

        // handle vertical speed
        Vector3 _momentum = controller.GetMomentum();

        //smoth momentum
        currentMomentum = Vector3.Lerp(currentMomentum, _momentum, Time.deltaTime * lerpValue);

        // calculate vertical speed
        float _verticalSpeed = VectorMath.GetDotProduct(currentMomentum, characterMeshTransform.up);
        // pass vertical speed to animator
        animator.SetFloat("SpeedVertical", _verticalSpeed);

        // handle turn speed
        Vector3 _newMeshDirection = characterMeshTransform.forward;
        // calculate angle old and new mesh direction
        float _angle = VectorMath.GetAngle(_newMeshDirection, currentMeshDirection, characterMeshTransform.up);
        // calculate turn speed
        float _turnSpeed = 0f;
        if (Time.deltaTime != 0)
            _turnSpeed = _angle / Time.deltaTime;

        // smooth turn speed
        currentTurnSpeed = Mathf.Lerp(currentTurnSpeed, _turnSpeed, lerpValue * Time.deltaTime);

        // save new direction for next frame
        currentMeshDirection = _newMeshDirection;
        // pass turn speed to animator
        animator.SetFloat("turnSpeed", currentTurnSpeed);

    }

    void PlayLandAnimation(Vector3 _v)
    {
        animator.SetTrigger("OnLand");
    }

    private void OnEnable()
    {
        controller.OnLand += PlayLandAnimation;
    }

    private void OnDisable()
    {
        controller.OnLand -= PlayLandAnimation;
    }
}
