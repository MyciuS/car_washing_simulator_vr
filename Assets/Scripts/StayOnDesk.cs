using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Keeps a loaded item exactly where it was put (on top of the pile on a full desk, see SaveGame), so it
// can't roll off. The first time the player picks it up and lets go, it becomes a normal item again.
// SaveGame adds this when it needs to; it isn't put on anything by hand.
public class StayOnDesk : MonoBehaviour
{
    Rigidbody body;
    XRGrabInteractable grab;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }
        if (grab != null)
            grab.selectExited.AddListener(_ => LetGo());
    }

    // (The grab gives the item back the "kinematic" it had when it was picked up; this runs after that.)
    void LetGo()
    {
        if (body != null)
        {
            body.isKinematic = false;
            body.useGravity = true;
        }
        Destroy(this);
    }
}
