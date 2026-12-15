using UnityEngine;

// A nozzle head that clicks onto the tip of the water gun (for example a wide
// fan head or a soap head). While it is on the gun, the gun sprays through
// this head's particle system instead of its normal jet.
// Soap heads (the soap nozzle, the foam cannon) have a soap tank that runs out while spraying;
// hold the matching canister (SoapRefill, bought in the shop) against the head to fill it up.
// Put this on the head, next to its XR Grab Interactable.
public class SprayHead : MonoBehaviour
{
    // What comes out of this head (a child particle system at the front of the head).
    public ParticleSystem spray;

    [Header("Soap tank (0 seconds = no tank, it sprays water from the gun)")]
    // How many seconds of spraying a full tank lasts.
    public float tankSeconds = 0f;
    // The canister that fills it (SoapRefill.product), for example "Car Shampoo" or "Snow Foam".
    public string refillWith = "";

    [Header("Sound")]
    // Foam sound instead of the water sound, and how high it sounds.
    public bool foamSound;
    public float soundPitch = 1f;

    float soapLeft;

    public bool HasTank => tankSeconds > 0f;
    public bool IsEmpty => HasTank && soapLeft <= 0f;
    public float Fullness => HasTank ? soapLeft / tankSeconds : 1f;

    void Awake()
    {
        soapLeft = tankSeconds;
    }

    // Uses up soap while the gun sprays through this head.
    public void Use(float seconds)
    {
        if (HasTank)
            soapLeft = Mathf.Max(0f, soapLeft - seconds);
    }

    // Filled up from a canister.
    public void Refill()
    {
        soapLeft = tankSeconds;
    }

    // Sets how full the tank is (0..1), when a saved game is loaded.
    public void SetFullness(float fullness)
    {
        soapLeft = tankSeconds * Mathf.Clamp01(fullness);
    }
}
