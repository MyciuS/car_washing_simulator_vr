using UnityEngine;

internal static class NpcStandingPose
{
    public static Quaternion Glance(Transform head, Quaternion restRotation, Vector3 up, float angle)
    {
        return Quaternion.AngleAxis(angle, head.parent.InverseTransformDirection(up)) * restRotation;
    }

    public static void RelaxArms(Animator animator)
    {
        RelaxArm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
        RelaxArm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
    }

    static void RelaxArm(Animator animator, HumanBodyBones upperArmId, HumanBodyBones lowerArmId)
    {
        Transform upperArm = animator.GetBoneTransform(upperArmId);
        Transform lowerArm = animator.GetBoneTransform(lowerArmId);
        if (upperArm == null || lowerArm == null)
            return;

        Transform body = animator.transform;
        Vector3 armDirection = lowerArm.position - upperArm.position;
        Vector3 outward = Vector3.ProjectOnPlane(armDirection, body.up).normalized;
        Vector3 relaxed = -body.up + outward * 0.17f + body.forward * 0.08f;
        upperArm.rotation = Quaternion.FromToRotation(armDirection, relaxed) * upperArm.rotation;
    }
}
