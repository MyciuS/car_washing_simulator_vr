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
    // The lane back must keep the cars clear of the parked ones (they stand at about z 1.55, 1.9 m wide).
    public float laneIn = -2.6f;
    public float laneOut = -1.0f;
    // A parked car facing away from the garage turns round in the free part of the street (its own spot and the
    // kerb in front of it): a half circle of this radius around this z. With the cars 4.5 m long, the street
    // (kerbs at about z 2.6 and -4.35) is just wide enough for that.
    public float uTurnMiddle = -0.9f;
    public float uTurnRadius = 1.4f;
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
        {
            key.onBought.AddListener(Unlock);
            key.sendToDesk = false; // it goes into the pocket (PocketKey)
        }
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

    // One part of a drive: the points, and whether the car backs up along them.
    public struct Leg
    {
        public List<Vector3> points;
        public bool backwards;
    }

    // The way from a parked car into the garage: pull out of the spot (with a three-point turn in the street if
    // the car faces away from the garage: the street is too narrow to turn round in one go), along the lane,
    // a right-angle turn into the driveway, over the sidewalk and in.
    public List<Leg> RouteIn(Transform car, out Quaternion endRotation)
    {
        Vector3 p0 = car.position;
        float x = parkSpot.position.x;
        float side = Mathf.Sign(x - p0.x);                      // +1: the garage is to the east
        Vector3 heading = car.forward;
        heading.y = 0f;
        heading.Normalize();
        float y = p0.y;
        var legs = new List<Leg>();
        List<Vector3> pts;
        if (heading.x * side < 0f && TryUTurn(car, legs, out pts))
        {
            // Facing away from the garage, turned round in the street (see TryUTurn).
        }
        else if (heading.x * side < 0f)
        {
            // Facing away, and no room to turn round in one go: a three-point turn.
            // Positions along the street are measured the way the car faces.
            float hx = Mathf.Sign(heading.x);
            float middle = (laneOut + laneIn) / 2f - 0.5f;          // where the car turns, between the kerbs
            // 1. Forwards, steering out at once (the car in front may be close) until it faces across the street.
            legs.Add(new Leg { points = new List<Vector3>
            {
                p0,
                new Vector3(p0.x + hx * 2.0f, y, Mathf.Lerp(p0.z, laneOut, 0.45f)),
                new Vector3(p0.x + hx * 3.6f, y, laneOut - 0.2f),
                new Vector3(p0.x + hx * 4.3f, y, middle - 0.4f),
            } });
            // 2. Back up, turning round, until it faces the garage.
            legs.Add(new Leg { backwards = true, points = new List<Vector3>
            {
                new Vector3(p0.x + hx * 4.3f, y, middle - 0.4f),
                new Vector3(p0.x + hx * 4.6f, y, middle + 0.1f),
                new Vector3(p0.x + hx * 5.4f, y, middle + 0.3f),
            } });
            pts = new List<Vector3> { new Vector3(p0.x + hx * 5.4f, y, middle + 0.3f) };
            // 3. Forwards into the lane.
            AddS(pts, pts[0], new Vector3(p0.x + hx * 5.4f + side * 6f, y, laneIn));
        }
        else
        {
            pts = new List<Vector3> { p0 };
            AddS(pts, p0, new Vector3(p0.x + side * 6f, y, laneIn));
        }
        float turn = Mathf.Min(3f, laneIn - sidewalkZ);
        pts.Add(new Vector3(x - side * turn, y, laneIn));
        pts.Add(new Vector3(x - side * turn * (1f - Mathf.Sin(Mathf.PI / 4f)), y, laneIn - turn * (1f - Mathf.Cos(Mathf.PI / 4f))));
        pts.Add(new Vector3(x, sidewalkHeight, sidewalkZ));
        pts.Add(new Vector3(x, Mathf.Lerp(y, parkSpot.position.y, 0.5f), (sidewalkZ + doorZ) / 2f));
        pts.Add(new Vector3(x, parkSpot.position.y, doorZ));
        pts.Add(parkSpot.position);
        legs.Add(new Leg { points = pts });
        foreach (Leg leg in legs)
            RemoveDuplicates(leg.points);
        endRotation = parkSpot.rotation;
        return legs;
    }

    // Turning round in one go, for a car that faces away from the garage. The car steers out of its spot along
    // the kerb and makes a U-turn. Its own spot is free once it leaves, so the U-turn goes as far on as the free kerb
    // in front of it allows (the front swings round there); if the next car is too close, it backs up a little first.
    // Adds the backing-up leg (if any) to legs, and gives the forward points from the spot to the lane in.
    bool TryUTurn(Transform car, List<Leg> legs, out List<Vector3> pts)
    {
        pts = null;
        Vector3 p0 = car.position;
        float y = p0.y;
        float hx = Mathf.Sign(car.forward.x);
        float side = -hx;                                       // the garage is behind the car
        Bounds b = CarBounds(car);
        float front = hx > 0f ? b.max.x - p0.x : p0.x - b.min.x;
        float back = hx > 0f ? p0.x - b.min.x : b.max.x - p0.x;
        float halfWidth = b.extents.z;
        float r = uTurnRadius;
        float top = uTurnMiddle + r;
        // How far the front corner reaches out ahead of the turn's middle while the car swings round.
        float reach = Mathf.Sqrt((r + halfWidth) * (r + halfWidth) + front * front) + 0.3f;
        float freeAhead = FreeDistance(new Vector3(p0.x + hx * (front + 0.1f), p0.y, p0.z), hx, 40f, car);
        float freeBehind = FreeDistance(new Vector3(p0.x - hx * (back + 0.1f), p0.y, p0.z), -hx, 10f, car);
        const float steerOut = 4f;                              // the car needs this far to steer out to the turn
        float turnAt = Mathf.Min(front + freeAhead - reach, 8f);    // the U-turn's middle, ahead of the car
        Vector3 start = p0;
        if (turnAt < steerOut)
        {
            float backUp = steerOut - turnAt;
            if (backUp > freeBehind - 0.3f)
                return false;
            start = new Vector3(p0.x - hx * backUp, y, p0.z);
            legs.Add(new Leg { backwards = true, points = new List<Vector3> { p0, Vector3.Lerp(p0, start, 0.5f), start } });
        }
        float gx = p0.x + hx * turnAt;
        pts = new List<Vector3> { start };
        AddS(pts, start, new Vector3(gx, y, top));
        Vector3 c = new Vector3(gx, y, uTurnMiddle);
        for (int k = 1; k <= 6; k++)
        {
            float a = Mathf.PI * k / 6f;
            pts.Add(c + new Vector3(hx * Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r));
        }
        Vector3 bottom = pts[pts.Count - 1];
        AddS(pts, bottom, new Vector3(bottom.x + side * 5f, y, laneIn));
        return true;
    }

    // How far the parking strip is free (no car or post at car height) from a point along x, up to max meters.
    float FreeDistance(Vector3 from, float dirX, float max, Transform ignore)
    {
        for (float d = 0f; d < max; d += 0.25f)
            if (Blocked(new Vector3(from.x + dirX * d, from.y, from.z), new Vector3(0.12f, 0.4f, 0.9f), Quaternion.identity, ignore))
                return d;
        return max;
    }

    static Bounds CarBounds(Transform car)
    {
        var b = new Bounds(car.position, Vector3.zero);
        foreach (Collider c in car.GetComponentsInChildren<Collider>())
            b.Encapsulate(c.bounds);
        return b;
    }

    // The way back: reverse out of the garage onto the street (turning so the car's front points to where it
    // goes), then drive along the lane back to the parking spot. If there is room before the spot, the car
    // pulls straight in; if another car stands close behind it, it drives past and backs in (parallel parking).
    // car = the car that drives (so it is not counted as being in the way).
    public List<Leg> RouteOut(Transform car, Vector3 home, Quaternion homeRotation)
    {
        float x = parkSpot.position.x;
        float dir = Mathf.Sign(home.x - x);                     // which way along the street home is
        float y = home.y;
        float r = 2.4f;
        float turnStart = laneOut - r;
        var backwards = new List<Vector3>
        {
            parkSpot.position,
            new Vector3(x, parkSpot.position.y, doorZ),
            new Vector3(x, Mathf.Lerp(y, parkSpot.position.y, 0.5f), (sidewalkZ + doorZ) / 2f),
            new Vector3(x, sidewalkHeight, sidewalkZ),
            new Vector3(x, y, turnStart),
            new Vector3(x - dir * r * (1f - Mathf.Cos(Mathf.PI / 4f)), y, turnStart + r * Mathf.Sin(Mathf.PI / 4f)),
            new Vector3(x - dir * r, y, laneOut),
        };
        var legs = new List<Leg> { new Leg { points = backwards, backwards = true } };
        Vector3 inLane = new Vector3(x - dir * r, y, laneOut);
        const float parkLength = 7f;                            // the S from the lane into the spot
        var forwards = new List<Vector3> { inLane };
        if (!CarStandsAt(home - Vector3.right * dir * 3.9f, homeRotation, car))
        {
            Vector3 sStart = new Vector3(home.x - dir * parkLength, y, laneOut);
            if ((sStart.x - inLane.x) * dir > 0.5f)
                forwards.Add(sStart);
            AddS(forwards, forwards[forwards.Count - 1], home);
            legs.Add(new Leg { points = forwards });
        }
        else
        {
            Vector3 past = new Vector3(home.x + dir * parkLength, y, laneOut);
            forwards.Add(past);
            legs.Add(new Leg { points = forwards });
            var backIn = new List<Vector3> { past };
            AddS(backIn, past, home);
            legs.Add(new Leg { points = backIn, backwards = true });
        }
        foreach (Leg leg in legs)
            RemoveDuplicates(leg.points);
        return legs;
    }

    // Is there a car (anything solid at car height) in a car-sized place next to the spot?
    bool CarStandsAt(Vector3 center, Quaternion rotation, Transform ignore)
    {
        return Blocked(center, new Vector3(0.9f, 0.4f, 1.5f), rotation, ignore);
    }

    // Is anything solid at car height (0.4-1.2 m up) in this box? People and the player don't count
    // (they step aside), nor the ground and other big things.
    static bool Blocked(Vector3 center, Vector3 halfSize, Quaternion rotation, Transform ignore)
    {
        foreach (Collider c in Physics.OverlapBox(center + Vector3.up * 0.8f, halfSize, rotation, ~0, QueryTriggerInteraction.Ignore))
            if ((ignore == null || !c.transform.IsChildOf(ignore)) && c.GetComponentInParent<NpcWalker>() == null
                && c.GetComponentInParent<NpcCustomer>() == null && !(c is CharacterController) && c.bounds.size.x < 15f && c.bounds.size.z < 15f)
                return true;
        return false;
    }

    // Points along a smooth S from one place to another (straight at both ends), the last one = to.
    static void AddS(List<Vector3> pts, Vector3 from, Vector3 to)
    {
        const int steps = 6;
        for (int k = 1; k <= steps; k++)
        {
            float t = k / (float)steps;
            float s = t * t * (3f - 2f * t);
            pts.Add(new Vector3(Mathf.Lerp(from.x, to.x, t), Mathf.Lerp(from.y, to.y, s), Mathf.Lerp(from.z, to.z, s)));
        }
    }

    static void RemoveDuplicates(List<Vector3> pts)
    {
        for (int i = pts.Count - 1; i > 0; i--)
            if (Vector3.Distance(pts[i], pts[i - 1]) < 0.05f)
                pts.RemoveAt(i);
    }
}
