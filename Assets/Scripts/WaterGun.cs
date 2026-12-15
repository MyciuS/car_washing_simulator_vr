using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Sprays while the gun is held and the trigger is pressed.
// Without a head it shoots its normal water jet. If a SprayHead is clicked onto
// the tip (the head socket), it sprays through that head instead.
// Soap heads use up their soap tank while spraying; an empty one stops and says what refills it.
// Put this on the Washing gun object, next to the XR Grab Interactable.
[RequireComponent(typeof(XRGrabInteractable))]
public class WaterGun : MonoBehaviour
{
    // The normal water jet (a child particle system at the tip of the gun).
    public ParticleSystem waterParticles;

    // The socket on the tip where heads click on (XR Socket Interactor).
    public XRSocketInteractor headSocket;

    XRGrabInteractable grabInteractable;
    ParticleSystem currentSpray;
    SprayHead currentHead;
    AudioSource spraySound;

    void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();

        // "Activated" = trigger pressed while holding the gun.
        grabInteractable.activated.AddListener(StartSpray);
        // "Deactivated" = trigger released.
        grabInteractable.deactivated.AddListener(StopSpray);
        // "Select Exited" = gun let go, so stop spraying too.
        grabInteractable.selectExited.AddListener(StopSpray);

        // Putting a head on or taking it off stops the spray (press the trigger again).
        if (headSocket != null)
        {
            headSocket.selectEntered.AddListener(HeadChanged);
            headSocket.selectExited.AddListener(HeadChanged);
        }
        if (Sfx.Lib != null)
            spraySound = Sfx.Loop(gameObject, Sfx.Lib.waterSpray, 0.75f);
    }

    void StartSpray(ActivateEventArgs args)
    {
        currentHead = AttachedHead;
        if (currentHead != null && currentHead.IsEmpty)
        {
            SayEmpty();
            return;
        }
        currentSpray = GetSpray();
        currentSpray.Play();
        if (spraySound != null)
        {
            bool foam = currentHead != null && currentHead.foamSound;
            spraySound.clip = foam ? Sfx.Lib.foamSpray : Sfx.Lib.waterSpray;
            spraySound.pitch = currentHead != null ? currentHead.soundPitch : 1f;
            spraySound.Play();
        }
    }

    void StopSpray(DeactivateEventArgs args)
    {
        StopSpray();
    }

    void StopSpray(SelectExitEventArgs args)
    {
        StopSpray();
    }

    void HeadChanged(BaseInteractionEventArgs args)
    {
        StopSpray();
        if (Sfx.Lib != null && headSocket != null)
            Sfx.Play(Sfx.Lib.click, headSocket.transform.position, 0.8f);
    }

    void StopSpray()
    {
        if (currentSpray != null)
            currentSpray.Stop();
        currentSpray = null;
        if (spraySound != null)
            spraySound.Stop();
    }

    // A soap head uses up its tank while it sprays.
    void Update()
    {
        if (currentSpray == null || currentHead == null || !currentHead.HasTank)
            return;
        currentHead.Use(Time.deltaTime);
        if (currentHead.IsEmpty)
        {
            StopSpray();
            SayEmpty();
        }
    }

    void SayEmpty()
    {
        Vector3 where = headSocket != null ? headSocket.transform.position : transform.position;
        if (Sfx.Lib != null)
            Sfx.Play(Sfx.Lib.empty, where, 0.9f);
        string refill = currentHead != null && currentHead.refillWith != "" ? "\nRefill it with " + currentHead.refillWith : "";
        ShopPopup.Show(where + Vector3.up * 0.15f, "Out of soap!" + refill, ShopPopup.Red);
    }

    // True while the player holds the gun.
    public bool IsHeld => grabInteractable != null && grabInteractable.isSelected;

    // The head clicked onto the tip, or null when there is none (the normal water jet).
    public SprayHead AttachedHead => headSocket != null && headSocket.hasSelection
        ? headSocket.firstInteractableSelected.transform.GetComponent<SprayHead>()
        : null;

    // The head's spray if a head is on the tip, otherwise the normal water jet.
    ParticleSystem GetSpray()
    {
        SprayHead head = AttachedHead;
        return head != null ? head.spray : waterParticles;
    }
}
