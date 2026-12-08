using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// The free garden hose at the player's house, for rinsing before the water gun is bought.
// Grab the nozzle and press the trigger to spray water (weaker than the water gun).
// The hose comes off the reel by the wall tap and lies on the ground behind the player: it goes around
// the fence, the house and the cars instead of through them, and is pulled back in when the player
// walks back. It is "length" meters long; walking further pulls the nozzle out of the hand.
// Let go of the nozzle near the reel and it hangs back on its hook. A new day hangs it up too.
// Put this on the nozzle, next to its XR Grab Interactable and Rigidbody.
[RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
public class GardenHose : MonoBehaviour
{
    // The water jet (a child particle system at the tip, with a SprayCleaner).
    public ParticleSystem waterParticles;

    [Header("Hose")]
    // Where the hose comes off the reel, and where the nozzle hangs when nobody uses it
    // (keep the hook, reel and tap under one parent: the hose ignores everything under it).
    public Transform reelOutlet;
    public Transform hook;
    // The back of the nozzle, where the hose goes in.
    public Transform hoseEnd;
    // Optional: the short piece of hose from the tap to the reel (drawn once).
    public Transform tapSpout;
    public Transform reelInlet;
    public float length = 40f;
    public float hoseWidth = 0.028f;
    public Material hoseMaterial;
    // Let go of the nozzle this close to the hook and it hangs back up.
    public float hangDistance = 0.7f;

    XRGrabInteractable grab;
    Rigidbody body;
    LineRenderer line;
    AudioSource spraySound;
    bool hanging = true;
    bool justReleased;

    // The corners the hose goes around, on the ground (the first one is under the reel).
    readonly List<Vector3> corners = new List<Vector3>();
    // The hose between the corners, following the ground (kerbs etc.); rebuilt when the corners change.
    readonly List<Vector3> cornerPath = new List<Vector3>();
    bool cornersChanged = true;
    Vector3 lastEnd;
    readonly List<Vector3> points = new List<Vector3>();
    readonly RaycastHit[] hits = new RaycastHit[16];

    // Obstacles are checked this high above the ground (over kerbs, but not over fences or cars).
    const float ObstacleHeight = 0.3f;
    // The hose follows the ground in steps of this many meters.
    const float Step = 0.5f;

    static readonly List<GardenHose> all = new List<GardenHose>();

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
        grab.activated.AddListener(_ => StartSpray());
        grab.deactivated.AddListener(_ => StopSpray());
        grab.selectEntered.AddListener(_ => { hanging = false; justReleased = false; });
        grab.selectExited.AddListener(_ => { StopSpray(); justReleased = true; });
        if (Sfx.Lib != null)
            spraySound = Sfx.Loop(gameObject, Sfx.Lib.waterSpray, 0.55f);

        line = new GameObject("Hose").AddComponent<LineRenderer>();
        line.material = hoseMaterial;
        line.widthMultiplier = hoseWidth;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.textureMode = LineTextureMode.Tile;
        line.generateLightingData = true;
        DrawTapPiece();
    }

    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }

    void Start()
    {
        HangUp();
    }

    // A new day: every hose is wound up and its nozzle back on the hook.
    public static void HangAllUp()
    {
        foreach (GardenHose hose in all)
            hose.HangUp();
    }

    public void HangUp()
    {
        if (grab.isSelected && grab.interactionManager != null)
            grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
        StopSpray();
        hanging = true;
        justReleased = false;
        body.isKinematic = true;
        transform.SetPositionAndRotation(hook.position, hook.rotation);
        ResetCorners();
    }

    void ResetCorners()
    {
        corners.Clear();
        corners.Add(Ground(reelOutlet.position));
        lastEnd = corners[0];
        cornersChanged = true;
    }

    void LateUpdate()
    {
        // Let go: near the hook it hangs back up, anywhere else it falls.
        if (justReleased)
        {
            justReleased = false;
            if (Vector3.Distance(transform.position, hook.position) < hangDistance)
                HangUp();
            else
            {
                body.isKinematic = false;
                body.WakeUp();
            }
        }

        if (hanging)
        {
            DrawHanging();
            return;
        }

        Vector3 end = Ground(hoseEnd.position);
        UpdateCorners(end);

        // Too far: the hose is pulled tight and the nozzle slips out of the hand.
        if (grab.isSelected && Length(end) > length)
        {
            grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            ShopPopup.Show(transform.position + Vector3.up * 0.25f, "The hose doesn't reach any further", ShopPopup.Red);
        }
        Draw(end);
    }

    // Keeps the hose's corners up to date while the nozzle moves:
    // a corner is dropped once the hose can go straight past it, and added where something
    // (the fence, a wall, a car) comes between the last corner and the nozzle.
    void UpdateCorners(Vector3 end)
    {
        while (corners.Count >= 2 && Clear(corners[corners.Count - 2], end))
        {
            corners.RemoveAt(corners.Count - 1);
            cornersChanged = true;
        }
        Vector3 last = corners[corners.Count - 1];
        if (!Clear(last, end) && Vector3.Distance(lastEnd, last) > 0.1f)
        {
            corners.Add(lastEnd);
            cornersChanged = true;
        }
        lastEnd = end;
    }

    float Length(Vector3 end)
    {
        float total = 0f;
        for (int i = 1; i < corners.Count; i++)
            total += Vector3.Distance(corners[i - 1], corners[i]);
        return total + Vector3.Distance(corners[corners.Count - 1], end);
    }

    // Draws the hose: off the reel down to the ground, along the ground around the corners,
    // and up into the nozzle in a curve.
    void Draw(Vector3 end)
    {
        if (cornersChanged)
        {
            cornersChanged = false;
            cornerPath.Clear();
            for (int i = 1; i < corners.Count; i++)
                AddAlongGround(cornerPath, corners[i - 1], corners[i]);
        }
        points.Clear();
        points.Add(reelOutlet.position);
        points.Add(corners[0]);
        points.AddRange(cornerPath);
        AddAlongGround(points, corners[corners.Count - 1], end);
        AddCurve(points, end, hoseEnd.position, -hoseEnd.up);
        SetLine();
    }

    // Hanging on the hook: a short loop from the reel to the nozzle.
    void DrawHanging()
    {
        points.Clear();
        Vector3 a = reelOutlet.position;
        Vector3 b = hoseEnd.position;
        Vector3 sag = (a + b) * 0.5f + Vector3.down * 0.35f;
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;
            points.Add(Vector3.Lerp(Vector3.Lerp(a, sag, t), Vector3.Lerp(sag, b, t), t));
        }
        SetLine();
    }

    void SetLine()
    {
        line.positionCount = points.Count;
        for (int i = 0; i < points.Count; i++)
            line.SetPosition(i, points[i]);
    }

    // Points along the ground from a to b (not including a), so the hose lies over kerbs.
    void AddAlongGround(List<Vector3> into, Vector3 a, Vector3 b)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / Step));
        for (int i = 1; i <= steps; i++)
            into.Add(i == steps ? b : Ground(Vector3.Lerp(a, b, i / (float)steps)));
    }

    // From the ground up to the nozzle, leaving the nozzle along "outOfNozzle".
    static void AddCurve(List<Vector3> into, Vector3 ground, Vector3 nozzle, Vector3 outOfNozzle)
    {
        float height = Mathf.Max(0.05f, nozzle.y - ground.y);
        Vector3 p1 = ground + Vector3.up * height * 0.4f;
        Vector3 p2 = nozzle + outOfNozzle * Mathf.Min(0.3f, height * 0.5f);
        for (int i = 1; i <= 10; i++)
        {
            float t = i / 10f, u = 1f - t;
            into.Add(u * u * u * ground + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * nozzle);
        }
    }

    // The ground under a point (not the car, the player or the nozzle), with the hose lying on it.
    Vector3 Ground(Vector3 p)
    {
        Vector3 from = new Vector3(p.x, p.y + 1f, p.z);
        int count = Physics.RaycastNonAlloc(from, Vector3.down, hits, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 ground = new Vector3(p.x, 0f, p.z);
        for (int i = 0; i < count; i++)
        {
            Collider c = hits[i].collider;
            if (hits[i].distance >= best || IsMoving(c) || c.GetComponentInParent<CarToWash>() != null)
                continue;
            best = hits[i].distance;
            ground = hits[i].point;
        }
        return ground + Vector3.up * hoseWidth * 0.5f;
    }

    // True if nothing big (the fence, a wall, a car) is between two points on the ground.
    bool Clear(Vector3 a, Vector3 b)
    {
        Vector3 from = a + Vector3.up * ObstacleHeight;
        Vector3 to = b + Vector3.up * ObstacleHeight;
        Vector3 along = to - from;
        float distance = along.magnitude;
        if (distance < 0.01f)
            return true;
        int count = Physics.RaycastNonAlloc(from, along / distance, hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!IsMoving(hits[i].collider))
                return false;
        return true;
    }

    // Things the hose doesn't go around: the player, the nozzle and its reel, and loose things that can be
    // picked up or kicked.
    bool IsMoving(Collider c)
    {
        if (c.transform.IsChildOf(transform) || c.transform.IsChildOf(hook.parent) || c is CharacterController)
            return true;
        Rigidbody r = c.attachedRigidbody;
        return r != null && !r.isKinematic;
    }

    void StartSpray()
    {
        waterParticles.Play();
        if (spraySound != null)
        {
            spraySound.pitch = 1.15f;
            spraySound.Play();
        }
    }

    void StopSpray()
    {
        waterParticles.Stop();
        if (spraySound != null)
            spraySound.Stop();
    }

    // The short piece of hose from the tap to the reel.
    void DrawTapPiece()
    {
        if (tapSpout == null || reelInlet == null)
            return;
        var piece = new GameObject("Tap Hose").AddComponent<LineRenderer>();
        piece.material = hoseMaterial;
        piece.widthMultiplier = hoseWidth;
        piece.numCornerVertices = 2;
        piece.generateLightingData = true;
        Vector3 a = tapSpout.position, b = reelInlet.position;
        Vector3 sag = (a + b) * 0.5f + Vector3.down * 0.25f;
        piece.positionCount = 11;
        for (int i = 0; i <= 10; i++)
        {
            float t = i / 10f;
            piece.SetPosition(i, Vector3.Lerp(Vector3.Lerp(a, sag, t), Vector3.Lerp(sag, b, t), t));
        }
    }
}
