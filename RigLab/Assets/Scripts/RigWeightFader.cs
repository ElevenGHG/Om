using UnityEngine;
using UnityEngine.Animations.Rigging;

public class RigWeightFader : MonoBehaviour
{
    [SerializeField] Rig rig;
    [SerializeField] KeyCode toggleKey = KeyCode.F;
    [SerializeField] float fadeSeconds = 0.5f;

    float target = 1f;

    void Update()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            target = target > 0.5f ? 0f : 1f;
        }
        rig.weight = Mathf.MoveTowards(rig.weight, target, Time.deltaTime / fadeSeconds);
    }
}