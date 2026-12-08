using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(NpcWalker), typeof(Animator))]
public class NpcStreetLife : MonoBehaviour
{
    public Vector2 walkDuration = new Vector2(10f, 22f);
    public Vector2 restDuration = new Vector2(2f, 4f);
    public bool IsResting { get; private set; }

    NpcWalker walker;
    Animator animator;
    readonly List<Transform> bones = new List<Transform>();
    readonly List<Quaternion> restRotations = new List<Quaternion>();
    Transform hips;
    Transform head;
    Vector3 restHipsPosition;
    float nextChange;
    float restStarted;
    float blend;
    bool UsesRoutePauses => walker.route != null && walker.route.retrace;

    void Awake()
    {
        walker = GetComponent<NpcWalker>();
        animator = GetComponent<Animator>();
        if (!animator.isHuman)
        {
            enabled = false;
            return;
        }
        NpcStandingPose.RelaxArms(animator);
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            Transform bone = animator.GetBoneTransform((HumanBodyBones)i);
            if (bone == null) continue;
            bones.Add(bone);
            restRotations.Add(bone.localRotation);
        }
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (hips != null) restHipsPosition = hips.localPosition;
    }

    void Start() { nextChange = Time.time + Random.Range(walkDuration.x, walkDuration.y); }

    void Update()
    {
        if (UsesRoutePauses || Time.time < nextChange) return;
        IsResting = !IsResting;
        if (IsResting)
        {
            walker.StandStill();
            restStarted = Time.time;
            nextChange = Time.time + Random.Range(restDuration.x, restDuration.y);
        }
        else
        {
            walker.FollowRoute();
            nextChange = Time.time + Random.Range(walkDuration.x, walkDuration.y);
        }
    }

    void LateUpdate()
    {
        if (UsesRoutePauses)
        {
            bool pausing = walker.IsPausingOnRoute;
            if (pausing && !IsResting)
                restStarted = Time.time;
            IsResting = pausing;
        }

        animator.speed = walker.WalkAnimationSpeed;
        blend = Mathf.MoveTowards(blend, IsResting || !walker.IsMoving ? 1f : 0f, Time.deltaTime * 7f);
        if (blend <= 0f) return;
        float glance = Mathf.Sin((Time.time - restStarted) * 1.3f) * 18f;
        for (int i = 0; i < bones.Count; i++)
        {
            Transform bone = bones[i];
            Quaternion idle = restRotations[i];
            if (bone == head) idle = NpcStandingPose.Glance(bone, idle, transform.up, glance);
            bone.localRotation = Quaternion.Slerp(bone.localRotation, idle, blend);
        }
        if (hips != null)
            hips.localPosition = Vector3.Lerp(hips.localPosition, restHipsPosition, blend);
    }

    void OnDisable()
    {
        if (IsResting && walker != null) walker.FollowRoute();
        IsResting = false;
    }
}
