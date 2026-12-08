using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The garage the player can buy. Until then its door is shut with a "For sale" sign and a key on it:
// grab the key to buy it (it is a ShopItem). Buying it opens the door, turns the lights on and shows the
// workbench (with a sponge and a bucket; better tools are bought in the shop, and a saved game puts them
// on the bench). From then on, customers drive their car into the garage to have it washed
// (NpcCustomer asks for a place with TryReserve, and gets the way in / out from RouteIn / RouteOut).
// Put this on the "Garage" object and fill in the fields.
public class GarageManager : MonoBehaviour
{
    public static GarageManager Instance { get; private set; }

    [Header("Buying")]
    // The key on the door. Its ShopItem price is the garage's price.
    public ShopItem key;
    public GameObject forSaleSign;
    // The roller door. Its pivot is at its top edge: buying the garage rolls it up (squashes it to the top).
    public Transform door;
    // Bought already when the game starts (for testing).
    public bool ownedAtStart;

    [Header("Inside")]
    public Light[] lights;
    public Renderer[] lightPanels;
    public Material panelOn, panelOff;
    // The workbench and basic tools that appear in the garage once it is bought (inactive until then).
    public GameObject equipment;

    [Header("Cars")]
    // Where a customer's car stands in the garage (its front points into the garage), and where the owner waits.
    public Transform parkSpot;
    public Transform ownerSpot;
    // The street: lane to drive along towards the garage, lane to drive back on, and the driveway.
    public float laneIn = -2.6f;
    public float laneOut = 0.0f;
    public float sidewalkZ = -5.5f;
    public float sidewalkHeight = 0.2f;
    public float doorZ = -9.4f;

    public bool Owned { get; private set; }
    public int Price => key != null ? key.price : 0;

    NpcCustomer reservedBy;

    void Awake()
    {
        Instance = this;
        SetLights(false);
        if (equipment != null)
            equipment.SetActive(false);
        if (key != null)
            key.onBought.AddListener(Unlock);
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void Unlock()
    {
        Unlock(false);
    }

    // quiet = loading a saved game: no sounds or message, the door is simply open already.
    public void Unlock(bool quiet)
    {
        if (Owned)
            return;
        Owned = true;
        if (forSaleSign != null)
            forSaleSign.SetActive(false);
        SetLights(true);
        if (equipment != null)
            equipment.SetActive(true);
        if (quiet)
        {
            if (door != null)
                door.gameObject.SetActive(false);
            if (key != null)
                key.gameObject.SetActive(false);
            return;
        }
        if (Sfx.Lib != null)
        {
            Sfx.PlayAtPlayer(Sfx.Lib.unlock, 0.9f);
            if (door != null)
                Sfx.Play(Sfx.Lib.garageDoor, door.position, 1f);
        }
        if (door != null)
            StartCoroutine(OpenDoor());
        if (key != null)
            StartCoroutine(PocketKey());
        Camera head = Camera.main;
        if (head != null)
            ShopPopup.Show(head.transform.position + head.transform.forward * 1.2f,
                "Garage unlocked!\n<size=70%>Customers now bring their cars here\nfor detailing: up to double pay</size>", ShopPopup.Green);
    }

    IEnumerator OpenDoor()
    {
        Vector3 size = door.localScale;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 2.4f)
        {
            door.localScale = new Vector3(size.x, size.y * Mathf.Lerp(1f, 0.03f, Mathf.SmoothStep(0f, 1f, t)), size.z);
            yield return null;
        }
        door.gameObject.SetActive(false);
    }

    // The key goes into the player's pocket a moment after buying.
    IEnumerator PocketKey()
    {
        yield return new WaitForSeconds(0.8f);
        var grab = key.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
        if (grab != null && grab.isSelected)
            grab.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)grab);
        yield return null;
        key.gameObject.SetActive(false);
    }

    void Start()
    {
        if (ownedAtStart)
            Unlock();
    }

    void SetLights(bool on)
    {
        foreach (Light l in lights)
            if (l != null)
                l.enabled = on;
        foreach (Renderer r in lightPanels)
            if (r != null && panelOn != null && panelOff != null)
                r.sharedMaterial = on ? panelOn : panelOff;
    }

    // A customer asks to use the garage. Only one car at a time.
    // Frees the garage whoever has it (a new day starts).
    public void ReleaseAll()
    {
        reservedBy = null;
    }

    // The garage is owned and nobody else's car is in it (so this customer could bring theirs).
    public bool IsFreeFor(NpcCustomer customer)
    {
        return Owned && (reservedBy == null || reservedBy == customer);
    }

    public bool TryReserve(NpcCustomer customer)
    {
        if (!Owned || (reservedBy != null && reservedBy != customer))
            return false;
        reservedBy = customer;
        return true;
    }

    public void Release(NpcCustomer customer)
    {
        if (reservedBy == customer)
            reservedBy = null;
    }

    // The way from a parked car into the garage: pull out (turning round if the car faces away),
    // along the lane, a right-angle turn into the driveway, over the sidewalk and in.
    public List<Vector3> RouteIn(Transform car, out Quaternion endRotation)
    {
        Vector3 p0 = car.position;
        float x = parkSpot.position.x;
        float side = Mathf.Sign(x - p0.x);                      // +1: the garage is to the east
        Vector3 heading = car.forward;
        heading.y = 0f;
        heading.Normalize();
        float y = p0.y;
        var pts = new List<Vector3> { p0 };
        if (heading.x * side < 0f)
        {
            // Facing away from the garage: a U-turn across the street.
            float r = Mathf.Max(1.8f, (p0.z - laneIn) / 2f);
            Vector3 c = new Vector3(p0.x + heading.x * 1.5f, y, p0.z - r);
            for (int k = 0; k <= 6; k++)
            {
                float a = Mathf.PI * k / 6f;
                pts.Add(c + new Vector3(Mathf.Sign(heading.x) * Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r));
            }
        }
        else
        {
            pts.Add(new Vector3(p0.x + side * 3f, y, Mathf.Lerp(p0.z, laneIn, 0.5f)));
        }
        float turn = Mathf.Min(3f, laneIn - sidewalkZ);
        pts.Add(new Vector3(x - side * turn, y, laneIn));
        pts.Add(new Vector3(x - side * turn * (1f - Mathf.Sin(Mathf.PI / 4f)), y, laneIn - turn * (1f - Mathf.Cos(Mathf.PI / 4f))));
        pts.Add(new Vector3(x, sidewalkHeight, sidewalkZ));
        pts.Add(new Vector3(x, Mathf.Lerp(y, parkSpot.position.y, 0.5f), (sidewalkZ + doorZ) / 2f));
        pts.Add(new Vector3(x, parkSpot.position.y, doorZ));
        pts.Add(parkSpot.position);
        RemoveDuplicates(pts);
        endRotation = parkSpot.rotation;
        return pts;
    }

    // The way back: reverse out of the garage onto the street (turning so the car's front points to where it
    // goes), then drive forwards along the lane and pull into the parking spot.
    public void RouteOut(Vector3 home, Quaternion homeRotation, out List<Vector3> backwards, out List<Vector3> forwards)
    {
        float x = parkSpot.position.x;
        float dir = Mathf.Sign(home.x - x);                     // which way along the street home is
        float y = home.y;
        float r = 2.4f;
        float turnStart = laneOut - r;
        backwards = new List<Vector3>
        {
            parkSpot.position,
            new Vector3(x, parkSpot.position.y, doorZ),
            new Vector3(x, Mathf.Lerp(y, parkSpot.position.y, 0.5f), (sidewalkZ + doorZ) / 2f),
            new Vector3(x, sidewalkHeight, sidewalkZ),
            new Vector3(x, y, turnStart),
            new Vector3(x - dir * r * (1f - Mathf.Cos(Mathf.PI / 4f)), y, turnStart + r * Mathf.Sin(Mathf.PI / 4f)),
            new Vector3(x - dir * r, y, laneOut),
        };
        forwards = new List<Vector3>
        {
            new Vector3(x - dir * r, y, laneOut),
            new Vector3(home.x - dir * 6f, y, laneOut),
            new Vector3(home.x - dir * 2.5f, y, Mathf.Lerp(laneOut, home.z, 0.7f)),
            home,
        };
        if (Mathf.Abs(home.x - x) < 9f)                        // home is close: skip the straight bit
            forwards.RemoveAt(1);
        RemoveDuplicates(backwards);
        RemoveDuplicates(forwards);
    }

    static void RemoveDuplicates(List<Vector3> pts)
    {
        for (int i = pts.Count - 1; i > 0; i--)
            if (Vector3.Distance(pts[i], pts[i - 1]) < 0.05f)
                pts.RemoveAt(i);
    }
}
