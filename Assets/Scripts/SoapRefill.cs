using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// A soap canister from the shop (Car Shampoo, Snow Foam, Bucket Soap). Hold it against what it
// refills and it pours a full load in:
//   - Car Shampoo -> the soap nozzle, Snow Foam -> the foam cannon (SprayHead.refillWith),
//   - Bucket Soap -> the wash bucket (SoapBucket).
// A canister has a few refills in it; the label shows how many are left.
// Put this on the canister, next to its XR Grab Interactable.
[RequireComponent(typeof(XRGrabInteractable))]
public class SoapRefill : MonoBehaviour
{
    // What it is (must match SprayHead.refillWith), or "Bucket Soap" for the bucket.
    public string product = "Car Shampoo";
    // How many full refills the canister holds.
    public int refills = 3;
    // How close the canister has to be to the head / bucket, in meters.
    public float reach = 0.35f;
    // Text on the canister showing what is left (optional).
    public TMPro.TextMeshPro levelText;

    XRGrabInteractable grab;
    float nextRefill;
    string labelStart;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        if (levelText != null)
        {
            // A copy of a can (restocked, or loaded from a save) already has the "refills left" line: cut it off.
            labelStart = levelText.text;
            int cut = labelStart.IndexOf(LevelLine);
            if (cut >= 0)
                labelStart = labelStart.Substring(0, cut);
        }
        UpdateLabel();
    }

    const string LevelLine = "\n<size=60%>";

    // Sets how many refills are left (loading a saved game).
    public void SetRefills(int count)
    {
        refills = Mathf.Max(0, count);
        UpdateLabel();
    }

    void Update()
    {
        if (!grab.isSelected || refills <= 0 || Time.time < nextRefill)
            return;
        Vector3 spout = transform.position + transform.up * 0.3f;

        if (product == "Bucket Soap")
        {
            foreach (SoapBucket bucket in FindObjectsByType<SoapBucket>())
            {
                if (bucket.soapLeft < 0.95f && Vector3.Distance(spout, bucket.waterZone.bounds.center) < reach + 0.15f)
                {
                    bucket.Refill();
                    Poured(bucket.transform.position, "Bucket refilled");
                    return;
                }
            }
            return;
        }
        foreach (SprayHead head in FindObjectsByType<SprayHead>())
        {
            if (head.refillWith == product && head.Fullness < 0.95f && Vector3.Distance(spout, head.transform.position) < reach)
            {
                head.Refill();
                Poured(head.transform.position, head.name + " refilled");
                return;
            }
        }
    }

    void Poured(Vector3 where, string message)
    {
        refills--;
        nextRefill = Time.time + 1.5f;
        if (Sfx.Lib != null)
            Sfx.Play(Sfx.Lib.refill, where, 0.9f);
        ShopPopup.Show(where + Vector3.up * 0.2f, message + "\n" + refills + " left in the can", ShopPopup.Green);
        UpdateLabel();
    }

    void UpdateLabel()
    {
        if (levelText == null)
            return;
        levelText.text = labelStart + LevelLine + (refills > 0 ? refills + (refills == 1 ? " refill left</size>" : " refills left</size>") : "<color=#FF6060>EMPTY</color></size>");
    }
}
