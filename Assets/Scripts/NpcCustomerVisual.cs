using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public sealed class NpcCustomerVisual : MonoBehaviour
{
    readonly List<(Transform bone, Quaternion rotation)> standingPose =
        new List<(Transform, Quaternion)>();

    NpcWalker walker;
    Animator animator;
    Transform hips;
    Transform head;
    Vector3 standingHipsPosition;
    float standingBlend = 1f;
    float motionPhase;

    void Awake()
    {
        walker = GetComponentInParent<NpcWalker>();
        animator = GetComponent<Animator>();
        if (walker == null || !animator.isHuman)
        {
            enabled = false;
            return;
        }

        NpcStandingPose.RelaxArms(animator);

        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            Transform bone = animator.GetBoneTransform((HumanBodyBones)i);
            if (bone != null)
                standingPose.Add((bone, bone.localRotation));
        }

        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (hips != null)
            standingHipsPosition = hips.localPosition;
    }

    void Start()
    {
        motionPhase = Random.value;
        animator.Play(0, 0, motionPhase);
    }

    void LateUpdate()
    {
        animator.speed = walker.WalkAnimationSpeed;
        standingBlend = Mathf.MoveTowards(standingBlend, walker.IsMoving ? 0f : 1f, Time.deltaTime * 7f);
        if (standingBlend == 0f)
            return;

        float glance = Mathf.Sin(Time.time * 0.9f + motionPhase * Mathf.PI * 2f) * 9f;
        foreach (var (bone, rotation) in standingPose)
        {
            Quaternion idle = bone == head ? NpcStandingPose.Glance(bone, rotation, transform.up, glance) : rotation;
            bone.localRotation = Quaternion.Slerp(bone.localRotation, idle, standingBlend);
        }

        if (hips != null)
            hips.localPosition = Vector3.Lerp(hips.localPosition, standingHipsPosition, standingBlend);
    }
}
