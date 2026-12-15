using System.Collections.Generic;
using UnityEngine;

// Bends the arm so it goes from the hand back to the player's shoulder,
// instead of sticking straight out of the controller.
// Put this on the arm object (Left Controller > Left Arm), next to ControllerHand.
// The bones are found by name ("L_Forearm", "L_UpperArm", "L_Wrist"), so nothing has to be set up by hand.
//
// How it works (the way Parger et al. do it in "Human Upper-Body Inverse Kinematics for Increased
// Embodiment in Consumer-Grade Virtual Reality", VRST 2018, and its Unity version VRArmIK):
// - The hand stays on the controller, the shoulder is guessed from the head, and the elbow goes where both
//   arm bones keep their length (two-bone IK). The arm never comes apart, however the controller is turned.
// - The elbow can be anywhere on a circle around the hand-shoulder line. It is put down, a bit out and back,
//   then turned part of the way towards where the hand points (so the wrist doesn't have to bend as much),
//   smoothly, so it doesn't jump when the controller is spun.
// - The bones are built from the elbow's hinge instead of being turned the shortest way from where they
//   were (which flips over when the controller is spun). The upper arm never rolls with the hand; the
//   forearm takes part of the hand's roll (a real forearm twists along its length), only as far as a real
//   wrist turns. Things on the forearm near the wrist (the watch) turn with the hand fully.
public class ArmIK : MonoBehaviour
{
    // The player's head (Main Camera). Found automatically if left empty.
    public Transform head;

    [Header("Where the shoulder is, measured from the eyes (meters)")]
    public float shoulderWidth = 0.18f;
    public float shoulderDrop = 0.22f;
    public float shoulderBack = 0.06f;
    // Reaching further than the arm is long, the shoulder moves after the hand up to this far (meters).
    public float shoulderReach = 0.12f;

    // Elbow to shoulder (meters). The forearm length is read from the model.
    public float upperArmLength = 0.30f;

    [Header("Elbow")]
    // How much the elbows point out to the sides (0 = straight down).
    public float elbowsOut = 0.25f;
    // How much the elbow turns towards where the hand points (0 = never, 1 = all the way), and at most how far.
    [Range(0f, 1f)]
    public float elbowFollowsHand = 0.6f;
    public float maxElbowTurn = 70f;
    // Seconds the elbow takes to settle after the hand turns.
    public float elbowSmoothing = 0.08f;

    [Header("Hand roll")]
    // How far the hand can roll either way from the "handshake" pose (thumb up) before the forearm stops
    // following it (degrees). A real forearm turns about 80-90 degrees each way.
    public float maxHandRoll = 100f;
    // How much of the hand's roll the forearm takes (the rest shows at the wrist).
    [Range(0f, 1f)]
    public float forearmRoll = 0.6f;
    // How fast the forearm can follow the hand's roll (degrees per second).
    public float rollSpeed = 900f;

    // How fast the body turns to follow the head.
    public float bodyTurnSpeed = 4f;

    Transform forearm;
    Transform upperArm;
    Transform wrist;
    bool isLeft;
    float forearmLength;

    // Rest pose: the forearm's rotation (on the hand), and for both bones which local axis points along
    // the arm (towards the shoulder) and which to the back of the hand.
    Quaternion forearmRest;
    Vector3 forearmAxis;
    Vector3 forearmBack;
    Quaternion forearmFrame;
    Quaternion upperArmFrame;

    // What else hangs on the forearm (the watch), as it was put there.
    struct Attached
    {
        public Transform transform;
        public Vector3 position;
        public Quaternion rotation;
    }
    readonly List<Attached> attached = new List<Attached>();

    Vector3 bodyForward;
    float elbowTurn;
    float handRoll;
    float rollNow;
    float wristRoll;
    // Just turned on: take this frame's pose as it is, without easing into it from an old one.
    bool fresh = true;

    void Awake()
    {
        foreach (Transform bone in GetComponentsInChildren<Transform>(true))
        {
            if (bone.name.EndsWith("_Forearm"))
                forearm = bone;
            else if (bone.name.EndsWith("_UpperArm"))
                upperArm = bone;
            else if (bone.name.EndsWith("_Wrist"))
                wrist = bone;
        }
        if (forearm == null || upperArm == null || wrist == null)
        {
            Debug.LogWarning("ArmIK: no *_Forearm / *_UpperArm / *_Wrist bones under " + name, this);
            enabled = false;
            return;
        }

        isLeft = forearm.name.StartsWith("L_");
        forearmLength = Vector3.Distance(forearm.position, upperArm.position);

        // In the model the arm is straight, so both bones point from the wrist to the elbow,
        // and the back of the hand (the wrist bone's up) is the back of the arm too.
        Vector3 alongArm = (upperArm.position - forearm.position).normalized;
        Vector3 back = Vector3.ProjectOnPlane(wrist.up, alongArm).normalized;
        forearmRest = forearm.localRotation;
        forearmAxis = Quaternion.Inverse(forearm.rotation) * alongArm;
        forearmBack = Quaternion.Inverse(forearm.rotation) * back;
        forearmFrame = Quaternion.Inverse(Quaternion.LookRotation(forearmBack, forearmAxis));
        Vector3 upperArmAxis = Quaternion.Inverse(upperArm.rotation) * alongArm;
        Vector3 upperArmBack = Quaternion.Inverse(upperArm.rotation) * back;
        upperArmFrame = Quaternion.Inverse(Quaternion.LookRotation(upperArmBack, upperArmAxis));

        foreach (Transform child in forearm)
        {
            if (child != upperArm)
                attached.Add(new Attached { transform = child, position = child.localPosition, rotation = child.localRotation });
        }
    }

    void OnEnable()
    {
        fresh = true;
    }

    // Runs after the controllers have moved this frame. (Unscaled time: the arms keep moving in the paused menu.)
    void LateUpdate()
    {
        if (head == null)
        {
            if (Camera.main == null)
                return;
            head = Camera.main.transform;
        }
        if (fresh)
            bodyForward = HeadDirection();

        // The body slowly turns to where the head is looking.
        bodyForward = Vector3.Slerp(bodyForward, HeadDirection(), bodyTurnSpeed * Time.unscaledDeltaTime).normalized;
        Vector3 bodyRight = Vector3.Cross(Vector3.up, bodyForward);
        Vector3 outward = isLeft ? -bodyRight : bodyRight;

        Vector3 wristPosition = forearm.position;
        Vector3 shoulder = head.position + Vector3.down * shoulderDrop - bodyForward * shoulderBack + outward * shoulderWidth;

        // Two-bone IK: find the elbow so the forearm and upper arm keep their lengths.
        float a = forearmLength;
        float b = upperArmLength;
        float reach = a + b - 0.001f;
        Vector3 toShoulder = shoulder - wristPosition;
        if (toShoulder.magnitude > reach)
        {
            // Reaching far: the shoulder comes forward a little, like a real one does.
            shoulder -= toShoulder.normalized * Mathf.Min(toShoulder.magnitude - reach, shoulderReach);
            toShoulder = shoulder - wristPosition;
        }
        float distance = Mathf.Clamp(toShoulder.magnitude, Mathf.Abs(a - b) + 0.01f, reach);
        // (With the hand right at the shoulder the way to it turns around at the smallest move, so close in it
        // counts more and more as being straight back.)
        Vector3 direction = (toShoulder - bodyForward * Mathf.Max(0f, 0.15f - toShoulder.magnitude)).normalized;
        // How far along the wrist-shoulder line the elbow is, and how far it sticks out.
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        float side = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));

        // Where the forearm would point (from the wrist) if the wrist were straight, and the back of the hand.
        Quaternion handFrame = forearm.parent.rotation * forearmRest;
        Vector3 straight = handFrame * forearmAxis;
        Vector3 handBack = handFrame * forearmBack;

        // Which way the elbow sticks out: down, a bit out and a bit back...
        Vector3 hint = (Vector3.down + outward * elbowsOut - bodyForward * 0.3f).normalized;
        Vector3 bendDirection = Vector3.ProjectOnPlane(hint, direction);
        // With the hand right above the shoulder (or right below it) "down" points along the arm and says
        // nothing about the elbow, so there it points out and a bit forward (hand up) or back (hand down).
        Vector3 upright = direction.y < 0f ? outward + bodyForward * 0.3f : outward * 0.3f - bodyForward;
        float useHint = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, bendDirection.magnitude));
        bendDirection = Vector3.Lerp(Vector3.ProjectOnPlane(upright, direction).normalized, bendDirection.normalized, useHint);
        if (bendDirection.sqrMagnitude < 1e-6f)
            bendDirection = Vector3.ProjectOnPlane(-bodyForward, direction);
        bendDirection.Normalize();
        // ...turned towards where the hand points, so the wrist bends less. If the hand points straight at
        // the shoulder or away from it (or right against the hint) there is no clear way to turn, so it turns
        // less, down to not at all: the elbow can't flip from one side to the other.
        Vector3 handSide = Vector3.ProjectOnPlane(straight, direction);
        float wantedTurn = 0f;
        if (handSide.sqrMagnitude > 1e-6f)
        {
            float angle = Vector3.SignedAngle(bendDirection, handSide, direction);
            float sure = Mathf.Clamp01((180f - Mathf.Abs(angle)) / 90f) * handSide.magnitude;
            wantedTurn = Mathf.Clamp(angle * elbowFollowsHand * sure, -maxElbowTurn, maxElbowTurn);
        }
        elbowTurn = elbowSmoothing > 0f && !fresh
            ? Mathf.Lerp(elbowTurn, wantedTurn, 1f - Mathf.Exp(-Time.unscaledDeltaTime / elbowSmoothing))
            : wantedTurn;
        bendDirection = Quaternion.AngleAxis(elbowTurn, direction) * bendDirection;

        Vector3 toElbow = (direction * along + bendDirection * side).normalized;
        Vector3 elbow = wristPosition + toElbow * a;
        Vector3 elbowToShoulder = (shoulder - elbow).normalized;

        // The elbow's hinge: it bends around this axis (pointing away from the body). In the "handshake" pose
        // the back of the hand faces the same way, so this is also where the back of an unrolled forearm faces.
        Vector3 hinge = (isLeft ? Vector3.Cross(direction, bendDirection) : Vector3.Cross(bendDirection, direction)).normalized;

        // How far the hand is rolled from that pose.
        Vector3 carriedBack = Quaternion.FromToRotation(straight, toElbow) * handBack;
        float roll = Vector3.SignedAngle(hinge, carriedBack, toElbow);
        float wholeRoll = roll;
        // Rolled further than a forearm turns, the forearm turns back towards the middle (the rest is the
        // wrist's), so that at 180 degrees (where the roll jumps from one side to the other) it is back in the
        // middle and nothing jumps, however many times the controller is spun.
        float limit = Mathf.Clamp(maxHandRoll, 0f, 179f);
        if (Mathf.Abs(roll) > limit)
            roll = Mathf.Sign(roll) * limit * (180f - Mathf.Abs(roll)) / (180f - limit);
        // With the wrist bent right back, which way the hand is rolled can't be told: keep what it was.
        float wristBend = Vector3.Angle(straight, toElbow);
        float trust = fresh ? 1f : Mathf.Clamp01((170f - wristBend) / 40f);
        handRoll = Mathf.Lerp(handRoll, roll, trust);
        rollNow = fresh ? handRoll : Mathf.MoveTowards(rollNow, handRoll, rollSpeed * Time.unscaledDeltaTime);
        // The wrist itself (and the watch on it) turns all the way with the hand, also past the forearm's limit.
        // (As an angle, so passing 180 degrees is no jump: -180 and 180 are the same turn.)
        wristRoll = fresh ? wholeRoll : Mathf.DeltaAngle(0f, Mathf.MoveTowardsAngle(wristRoll, Mathf.LerpAngle(wristRoll, wholeRoll, trust), rollSpeed * Time.unscaledDeltaTime));
        fresh = false;

        // The forearm points at the elbow and takes part of the roll; the upper arm points at the shoulder.
        float forearmTwist = rollNow * forearmRoll;
        Vector3 forearmBackNow = Quaternion.AngleAxis(forearmTwist, toElbow) * hinge;
        forearm.rotation = Quaternion.LookRotation(forearmBackNow, toElbow) * forearmFrame;
        // (Close to the shoulder the elbow's circle is tilted a little, see direction: keep the bone on the shoulder.)
        upperArm.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(hinge, elbowToShoulder), elbowToShoulder) * upperArmFrame;

        // The watch (and anything else on the forearm) sits by the wrist, which turns all the way with the hand.
        Quaternion wristTwist = Quaternion.AngleAxis(wristRoll - forearmTwist, forearmAxis);
        foreach (Attached thing in attached)
        {
            // (Gone, or moved somewhere else: not on this forearm any more.)
            if (thing.transform == null || thing.transform.parent != forearm)
                continue;
            thing.transform.localPosition = wristTwist * thing.position;
            thing.transform.localRotation = wristTwist * thing.rotation;
        }
    }

    // Where the head faces, flat on the ground. Still works when looking straight down or up.
    Vector3 HeadDirection()
    {
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        Vector3 up = Vector3.ProjectOnPlane(head.up, Vector3.up);
        Vector3 direction = forward + up * -head.forward.y;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }
}
