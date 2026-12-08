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
        float cadence = Mathf.Clamp(walker.MoveSpeed / 1.2f, 0.35f, 1.25f);
        animator.speed = Mathf.MoveTowards(animator.speed, cadence, Time.deltaTime * 3f);
        standingBlend = Mathf.MoveTowards(standingBlend, walker.IsMoving ? 0f : 1f, Time.deltaTime * 5f);
        if (standingBlend == 0f)
            return;

        foreach (var (bone, rotation) in standingPose)
            bone.localRotation = Quaternion.Slerp(bone.localRotation, rotation, standingBlend);

        if (hips != null)
            hips.localPosition = Vector3.Lerp(hips.localPosition, standingHipsPosition, standingBlend);

        if (head != null)
        {
            float glance = Mathf.Sin(Time.time * 0.9f + motionPhase * Mathf.PI * 2f) * 9f;
            head.rotation = Quaternion.AngleAxis(glance * standingBlend, transform.up) * head.rotation;
        }
    }
}
