using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations.Rigging;

public class MenuTest
{
    [MenuItem("Tools/Test Menu")]
    static void Test()
    {
        Debug.Log("Menu funktioniert!");
    }
}

public static class RigBotBuilder
{
    [MenuItem("Tools/Rig Bot/Build Robot")]
    static void Build()
    {
        GameObject root = new GameObject("RigBot");
        Undo.RegisterCreatedObjectUndo(root, "Build RigBot");

        Transform hips = AddBone("Hips", root.transform, new Vector3(0f, 1.028f, 0f));
        Transform torso = AddBone("Torso", hips, Vector3.zero);
        AddShape(PrimitiveType.Cube, "Chest", torso, new Vector3(0f, 0.35f, 0f), new Vector3(0.45f, 0.6f, 0.25f));
        Transform head = AddBone("Head", torso, new Vector3(0f, 0.7f, 0f));
        AddShape(PrimitiveType.Sphere, "HeadMesh", head, new Vector3(0f, 0.15f, 0f), new Vector3(0.3f, 0.3f, 0.3f));
        AddShape(PrimitiveType.Cube, "Visor", head, new Vector3(0f, 0.15f, 0.14f), new Vector3(0.2f, 0.06f, 0.1f));

        BuildArm(torso, "R", 1f);
        BuildArm(torso, "L", -1f);
        BuildLeg(hips, "R", 1f);
        BuildLeg(hips, "L", -1f);

        AddAnimator(root);
        AddBoneRenderer(root);

        Selection.activeGameObject = root;
    }

    static void BuildArm(Transform torso, string side, float sign)
    {
        Transform upper = AddBone("Arm" + side + "_Upper", torso, new Vector3(0.3f * sign, 0.6f, 0f));
        AddShape(PrimitiveType.Cube, "Mesh", upper, new Vector3(0f, -0.2f, 0f), new Vector3(0.1f, 0.4f, 0.1f));
        Transform lower = AddBone("Arm" + side + "_Lower", upper, new Vector3(0f, -0.4f, 0f));
        lower.localRotation = Quaternion.Euler(-30f, 0f, 0f);
        AddShape(PrimitiveType.Cube, "Mesh", lower, new Vector3(0f, -0.2f, 0f), new Vector3(0.09f, 0.4f, 0.09f));
        AddShape(PrimitiveType.Sphere, "Hand" + side, lower, new Vector3(0f, -0.4f, 0f), new Vector3(0.1f, 0.1f, 0.1f));
    }

    static void BuildLeg(Transform hips, string side, float sign)
    {
        Transform upper = AddBone("Leg" + side + "_Upper", hips, new Vector3(0.15f * sign, 0f, 0f));
        upper.localRotation = Quaternion.Euler(-12f, 0f, 0f);
        AddShape(PrimitiveType.Cube, "Mesh", upper, new Vector3(0f, -0.25f, 0f), new Vector3(0.14f, 0.5f, 0.14f));
        Transform lower = AddBone("Leg" + side + "_Lower", upper, new Vector3(0f, -0.5f, 0f));
        lower.localRotation = Quaternion.Euler(24f, 0f, 0f);
        AddShape(PrimitiveType.Cube, "Mesh", lower, new Vector3(0f, -0.25f, 0f), new Vector3(0.12f, 0.5f, 0.12f));
        AddShape(PrimitiveType.Cube, "Foot" + side, lower, new Vector3(0f, -0.5f, 0f), new Vector3(0.14f, 0.1f, 0.28f));
    }

    static Transform AddBone(string name, Transform parent, Vector3 localPosition)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go.transform;
    }

    static Transform AddShape(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = localScale;
        return go.transform;
    }

    static void AddAnimator(GameObject root)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Animation"))
        {
            AssetDatabase.CreateFolder("Assets", "Animation");
        }
        AnimatorController controller =
            AnimatorController.CreateAnimatorControllerAtPath("Assets/Animation/RigBot.controller");
        controller.layers[0].stateMachine.AddState("Idle");
        Animator animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
    }

    static void AddBoneRenderer(GameObject root)
    {
        List<Transform> bones = new List<Transform>();
        foreach (Transform t in root.GetComponentsInChildren<Transform>())
        {
            if (t == root.transform) continue;
            bool isShape = t.GetComponent<MeshFilter>() != null;
            bool isTip = t.name.StartsWith("Hand") || t.name.StartsWith("Foot");
            if (!isShape || isTip) bones.Add(t);
        }
        BoneRenderer boneRenderer = root.AddComponent<BoneRenderer>();
        boneRenderer.transforms = bones.ToArray();
    }
}