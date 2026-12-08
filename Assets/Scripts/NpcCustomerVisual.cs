using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public sealed class NpcCustomerVisual : MonoBehaviour
{
    readonly List<(Transform bone, Quaternion rotation)> standingPose =
        new List<(Transform, Quaternion)>();

    NpcWalker walker;
    Transform hips;
    Vector3 standingHipsPosition;
    float standingBlend = 1f;

    void Awake()
    {
        walker = GetComponentInParent<NpcWalker>();
        var animator = GetComponent<Animator>();
        if (walker == null || !animator.isHuman)
        {
            enabled = false;
            return;
        }

        RelaxArm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
        RelaxArm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);

        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            Transform bone = animator.GetBoneTransform((HumanBodyBones)i);
            if (bone != null)
                standingPose.Add((bone, bone.localRotation));
        }

        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips != null)
            standingHipsPosition = hips.localPosition;
    }

    void RelaxArm(Animator animator, HumanBodyBones upperArmId, HumanBodyBones lowerArmId)
    {
        Transform upperArm = animator.GetBoneTransform(upperArmId);
        Transform lowerArm = animator.GetBoneTransform(lowerArmId);
        if (upperArm == null || lowerArm == null)
            return;

        Vector3 armDirection = lowerArm.position - upperArm.position;
        Vector3 outward = Vector3.ProjectOnPlane(armDirection, transform.up).normalized;
        Vector3 relaxed = -transform.up + outward * 0.17f + transform.forward * 0.08f;
        upperArm.rotation = Quaternion.FromToRotation(armDirection, relaxed) * upperArm.rotation;
    }

    void LateUpdate()
    {
        standingBlend = Mathf.MoveTowards(standingBlend, walker.IsMoving ? 0f : 1f, Time.deltaTime * 5f);
        if (standingBlend == 0f)
            return;

        foreach (var (bone, rotation) in standingPose)
            bone.localRotation = Quaternion.Slerp(bone.localRotation, rotation, standingBlend);

        if (hips != null)
            hips.localPosition = Vector3.Lerp(hips.localPosition, standingHipsPosition, standingBlend);
    }
}
