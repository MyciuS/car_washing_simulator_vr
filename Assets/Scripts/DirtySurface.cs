using System.Collections.Generic;
using UnityEngine;

// A painted surface covered in dirt that can be cleaned: one side of the test car,
// or a whole car model. Works on any mesh whose UVs don't overlap. The dirt has two layers:
//   - loose mud: comes off with water
//   - grime: stubborn film that water alone can't remove
// Soap can be sprayed on top. Once it has soaked long enough, the dirt under it
// is "loosened" and water removes it (grime too) much faster (see CleaningTool).
// Thick soap slowly runs down the car and drips off the bottom edges onto the ground (WetGround).
// The paint comes from the object's material (Base Map texture and Base Color).
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
public class DirtySurface : MonoBehaviour
{
    // How detailed the dirt is: pixels per meter of surface.
    public float pixelsPerMeter = 80f;

    // Optional: where the car starts dirty, painted by an artist (white = muddy).
    // Leave empty for random road dirt (more mud low on the car).
    public Texture2D dirtMask;

    // How dirty this car starts (1 = normal, 0.4 = only a bit dusty, 1.4 = caked in mud).
    [Range(0.2f, 1.5f)]
    public float dirtiness = 1f;
    // Each time the game starts the car is randomly up to this much cleaner or dirtier,
    // so it doesn't look exactly the same every time.
    [Range(0f, 0.5f)]
    public float randomDirtiness = 0.15f;

    [Header("Dirt colors")]
    public Color lightMudColor = new Color(0.55f, 0.45f, 0.32f);
    public Color darkMudColor = new Color(0.28f, 0.21f, 0.14f);
    public Color grimeColor = new Color(0.36f, 0.34f, 0.3f);
    // How strongly the grime covers the paint (0 = invisible, 1 = fully).
    public float grimeStrength = 0.6f;

    [Header("Foam")]
    public Color foamColor = new Color(0.95f, 0.96f, 0.98f);
    // Foam slowly turns this color while it soaks. Fully this color = ready to rinse.
    public Color soakedFoamColor = new Color(0.78f, 0.65f, 0.48f);
    // How big one tile of the bubble pattern is on the car, in meters (smaller = smaller bubbles).
    public float bubbleTileSize = 0.15f;
    // How wet and shiny the foam looks (0 = matte, 1 = mirror).
    public float foamSmoothness = 0.6f;

    [Header("Water and shine")]
    // How shiny clean paint is before and after it is polished with the towel (0 = matte, 1 = mirror).
    public float dullSmoothness = 0.6f;
    public float polishedSmoothness = 0.95f;
    // Wet paint looks darker and very glossy (wet mud goes darker still).
    public float wetSmoothness = 0.95f;
    public float wetDarkening = 0.4f;
    // How long water takes to dry on its own, in seconds (the towel dries it right away).
    public float dryingTime = 120f;

    [Header("Soap running down")]
    // Thick soap slowly slides down the car. This much soap always sticks where it is.
    public float soapThatSticks = 0.12f;
    // How much of the soap above that moves one pixel down per step (4 steps a second).
    public float soapRunSpeed = 0.25f;

    int width;
    int height;
    Color paintColor;
    // Paint color of every pixel (from the material's Base Map), or null for one plain color.
    Color[] paintPixels;
    // Where every pixel is on the car in the world, and whether it is on the car at all
    // (parts of a texture can be empty space between the pieces of the model).
    // Where every pixel is, in the world as the car stood when the game started (see AtStart).
    Vector3[] pixelPosition;
    // The car's world-to-local matrix at the start: lets a car that has moved since (driven into the
    // garage) still find its pixels.
    Matrix4x4 startWorldToLocal, startLocalToWorld;
    bool[] onSurface;
    // Pixels the player can reach with a tool: on the outside of the car and not underneath it.
    // Only these count towards how clean the car is (nobody can scrub the inside of a door panel).
    bool[] reachable;
    float[] looseDirt;
    float[] grime;
    float[] mudShade;
    float[] soap;
    // When soap first landed on each pixel, and when it has soaked enough (Time.time).
    float[] soapStartTime;
    float[] soapReadyTime;
    // True where soaked soap has loosened the dirt. Stays true after the soap is rinsed off.
    bool[] loosened;
    // Random value per pixel so foam edges look uneven instead of perfectly round.
    float[] foamVariation;
    // How wet the paint is (0 = dry, 1 = soaking), and how polished (0 = dull, 1 = fully shiny).
    float[] wetness;
    float[] shine;
    // How much wax is on the paint (0 = none, 1 = fully waxed). Shine Wax puts it on clean paint.
    float[] waxed;
    // For every pixel, the neighbour pixel just below it on the car, where soap runs to (-1 = none).
    int[] downhill;
    // Pixels at a bottom edge: soap that reaches them drips off onto the ground.
    bool[] dripEdge;
    float[] soapAfterRunning;
    System.Collections.Generic.List<int> soapMoved = new System.Collections.Generic.List<int>();
    float nextSoapRun;
    // False while no soap can run (none sprayed yet, or it has all settled), so the check is skipped.
    bool soapMayRun;
    // Middle of the whole car, so drips can fall a little outside the car instead of under it.
    Vector3 carCenter;
    Color32[] pixels;
    Texture2D surfaceTexture;
    // Where the foam is (0..255 per pixel). The material uses it to show the bubble pattern only there.
    byte[] foamMaskPixels;
    Texture2D foamMask;
    FoamClumps foamClumps;
    bool textureChanged;
    // Timer for refreshing the soaking foam color (twice a second is enough).
    float nextSoakRefresh;
    // Less soap than this is invisible, so it counts as no soap (no bonus, gets rinsed away).
    const float MinSoap = 0.05f;
    // All the dirt the surface started with, to work out how much of it has been cleaned off.
    float startingDirt;

    void Start()
    {
        startWorldToLocal = transform.worldToLocalMatrix;
        startLocalToWorld = transform.localToWorldMatrix;
        Mesh mesh = GetComponent<MeshFilter>().sharedMesh;
        Material material = GetComponent<MeshRenderer>().material;
        paintColor = material.GetColor("_BaseColor");

        ChooseTextureSize(mesh);
        Texture paintTexture = material.GetTexture("_BaseMap");
        if (paintTexture != null)
            paintPixels = ReadTexture(paintTexture);
        FindPixelPositions(mesh);
        foreach (bool canReach in reachable)
            if (canReach)
                PixelCount++;
        FindDownhillPixels();
        MakeStartingDirt(dirtMask != null ? ReadTexture(dirtMask) : null);
        LetPlayerPassThrough();

        // A texture that shows paint + dirt, put on this object's material.
        surfaceTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        surfaceTexture.wrapMode = TextureWrapMode.Clamp;
        surfaceTexture.SetPixels32(pixels);
        surfaceTexture.Apply(false);
        material.SetTexture("_BaseMap", surfaceTexture);
        material.SetColor("_BaseColor", Color.white);

        // Foam mask: the material's "Detail" bubble texture and bumps only show where foam is.
        foamMask = new Texture2D(width, height, TextureFormat.Alpha8, false);
        foamMask.wrapMode = TextureWrapMode.Clamp;
        foamMask.SetPixelData(foamMaskPixels, 0);
        foamMask.Apply(false);
        material.SetTexture("_DetailMask", foamMask);
        // Repeat the bubble pattern so bubbles are about the same size everywhere.
        material.SetTextureScale("_DetailAlbedoMap",
            new Vector2(width / pixelsPerMeter / bubbleTileSize, height / pixelsPerMeter / bubbleTileSize));

        foamClumps = GetComponent<FoamClumps>();
    }

    // A new day: the car is dirty again, dry, without soap or shine (the owner drove it around).
    public void MakeDirtyAgain()
    {
        if (looseDirt == null)
            return; // not set up yet (Start has not run): it starts dirty anyway
        startingDirt = 0f;
        soapMoved.Clear();
        soapMayRun = false;
        MakeStartingDirt(dirtMask != null ? ReadTexture(dirtMask) : null);
        if (foamClumps != null)
            foamClumps.ClearAll();
        textureChanged = true;
    }

    // Picks the texture size from how many meters of the model one full texture covers,
    // across (u) and up (v). A flat 4.2 m x 0.8 m side gets 336 x 64 pixels.
    void ChooseTextureSize(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        Vector2[] uvs = mesh.uv;
        int[] triangles = mesh.triangles;
        float metersAcross = 0f, metersUp = 0f, totalArea = 0f;

        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector3 p0 = transform.TransformPoint(vertices[triangles[t]]);
            Vector3 p1 = transform.TransformPoint(vertices[triangles[t + 1]]);
            Vector3 p2 = transform.TransformPoint(vertices[triangles[t + 2]]);
            Vector2 uv1 = uvs[triangles[t + 1]] - uvs[triangles[t]];
            Vector2 uv2 = uvs[triangles[t + 2]] - uvs[triangles[t]];
            float uvArea = uv1.x * uv2.y - uv2.x * uv1.y;
            if (Mathf.Abs(uvArea) < 1e-9f)
                continue;

            // How far you move in the world when u (or v) goes from 0 to 1 on this triangle.
            Vector3 alongU = ((p1 - p0) * uv2.y - (p2 - p0) * uv1.y) / uvArea;
            Vector3 alongV = ((p2 - p0) * uv1.x - (p1 - p0) * uv2.x) / uvArea;
            float weight = Mathf.Abs(uvArea);
            metersAcross += alongU.magnitude * weight;
            metersUp += alongV.magnitude * weight;
            totalArea += weight;
        }

        width = Mathf.Clamp(Mathf.RoundToInt(metersAcross / totalArea * pixelsPerMeter), 8, 2048);
        height = Mathf.Clamp(Mathf.RoundToInt(metersUp / totalArea * pixelsPerMeter), 8, 2048);
    }

    // Goes over every triangle of the model and remembers, for each texture pixel,
    // where that pixel is on the car in the world.
    void FindPixelPositions(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;
        Vector2[] uvs = mesh.uv;
        int[] triangles = mesh.triangles;
        pixelPosition = new Vector3[width * height];
        onSurface = new bool[width * height];
        reachable = new bool[width * height];
        Vector2 size = new Vector2(width, height);
        Collider[] carColliders = CarRoot().GetComponentsInChildren<Collider>();
        Physics.SyncTransforms();
        List<Vector3> toolSpots = ToolSpots(carColliders);
        // Rays from inside the car have to hit its panels from behind (see CanReach).
        bool hitBackfaces = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;

        try
        {
            for (int t = 0; t < triangles.Length; t += 3)
            {
                // The triangle in texture pixels, and in the world.
                Vector2 a = Vector2.Scale(uvs[triangles[t]], size);
                Vector2 b = Vector2.Scale(uvs[triangles[t + 1]], size);
                Vector2 c = Vector2.Scale(uvs[triangles[t + 2]], size);
                Vector3 pa = transform.TransformPoint(vertices[triangles[t]]);
                Vector3 pb = transform.TransformPoint(vertices[triangles[t + 1]]);
                Vector3 pc = transform.TransformPoint(vertices[triangles[t + 2]]);
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(area) < 1e-9f)
                    continue;
                bool canReach = CanReach(pa, pb, pc, carColliders, toolSpots);

                int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
                int maxX = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
                int maxY = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        // How much of each corner this pixel is made of (all three >= 0 means inside).
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        float wb = ((p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y)) / area;
                        float wc = ((b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y)) / area;
                        float wa = 1f - wb - wc;
                        if (wa < 0f || wb < 0f || wc < 0f)
                            continue;
                        int i = y * width + x;
                        pixelPosition[i] = pa * wa + pb * wb + pc * wc;
                        onSurface[i] = true;
                        reachable[i] = canReach;
                    }
                }
            }
        }
        finally
        {
            // (Back off even if something above throws: every other raycast in the game depends on it.)
            Physics.queriesHitBackfaces = hitBackfaces;
        }

        // Grow each piece 2 pixels into the empty space around it, so no lines show along its edges.
        for (int pass = 0; pass < 2; pass++)
        {
            bool[] before = (bool[])onSurface.Clone();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (before[i])
                        continue;
                    int n = -1;
                    if (x > 0 && before[i - 1]) n = i - 1;
                    else if (x < width - 1 && before[i + 1]) n = i + 1;
                    else if (y > 0 && before[i - width]) n = i - width;
                    else if (y < height - 1 && before[i + width]) n = i + width;
                    if (n < 0)
                        continue;
                    pixelPosition[i] = pixelPosition[n];
                    onSurface[i] = true;
                    reachable[i] = reachable[n];
                }
            }
        }
    }

    // The whole car this surface belongs to: the object with CarToWash on it, or else the top object.
    // (Not always the top object: the NPC cars sit together under one "NPCs" object.)
    Transform CarRoot()
    {
        CarToWash car = GetComponentInParent<CarToWash>();
        return car != null ? car.transform : transform.root;
    }

    const string BlockerName = "Player Blocker";

    // In VR the player's body follows their head. Leaning over the car to scrub it would make the
    // body walk up the curved hood like a ramp and end up standing on the car.
    // So the player's body (its CharacterController) doesn't touch the car's own colliders. Instead
    // it bumps into an invisible box inside the car, with straight sides that are too high to
    // step onto: the player can't walk through the car, and can't climb it either.
    // Tools still touch the real car and clean it.
    void LetPlayerPassThrough()
    {
        Transform car = CarRoot();
        Collider[] carColliders = car.GetComponentsInChildren<Collider>();
        foreach (CharacterController body in FindObjectsByType<CharacterController>())
        {
            foreach (Collider carCollider in carColliders)
            {
                if (carCollider.name != BlockerName)
                    Physics.IgnoreCollision(body, carCollider);
            }
        }
        if (car.Find(BlockerName) == null)
            AddPlayerBlocker(car, carColliders);
    }

    // The invisible box: the car's size seen from above, a bit smaller so it stays inside the
    // car's body, and 0.8 m high (the player's body steps up at most 0.5 m).
    // It is on the "Ignore Raycast" layer, so water, soap and tool checks go right through it.
    static void AddPlayerBlocker(Transform car, Collider[] carColliders)
    {
        bool found = false;
        Bounds bounds = new Bounds();
        foreach (Collider c in carColliders)
        {
            if (c.isTrigger)
                continue;
            // The collider's box, turned into the car's own directions (the car can be turned any way).
            Bounds own = c is MeshCollider mc && mc.sharedMesh != null ? mc.sharedMesh.bounds
                : new Bounds(c.transform.InverseTransformPoint(c.bounds.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(i % 2 == 0 ? own.min.x : own.max.x,
                    i / 2 % 2 == 0 ? own.min.y : own.max.y, i / 4 == 0 ? own.min.z : own.max.z);
                Vector3 local = car.InverseTransformPoint(c.transform.TransformPoint(corner));
                if (found)
                    bounds.Encapsulate(local);
                else
                    bounds = new Bounds(local, Vector3.zero);
                found = true;
            }
        }
        if (!found)
            return;

        const float inset = 0.18f, bottom = 0.05f, height = 0.8f;
        GameObject blocker = new GameObject(BlockerName);
        blocker.layer = LayerMask.NameToLayer("Ignore Raycast");
        blocker.transform.SetParent(car, false);
        BoxCollider box = blocker.AddComponent<BoxCollider>();
        Vector3 scale = car.lossyScale;
        box.size = new Vector3(
            Mathf.Max(0.1f, bounds.size.x - inset * 2f / scale.x),
            height / scale.y,
            Mathf.Max(0.1f, bounds.size.z - inset * 2f / scale.z));
        box.center = new Vector3(bounds.center.x, bounds.min.y + (bottom + height / 2f) / scale.y, bounds.center.z);
    }

    static readonly RaycastHit[] reachHits = new RaycastHit[32];

    // Spots around the car where a player can stand or hold a tool: a ring just outside the car at
    // knee, waist and head height, and a few above the roof.
    List<Vector3> ToolSpots(Collider[] carColliders)
    {
        Bounds car = GetComponent<Renderer>().bounds;
        foreach (Collider c in carColliders)
            if (c.enabled && !c.isTrigger)
                car.Encapsulate(c.bounds);
        var spots = new List<Vector3>();
        float acrossX = car.extents.x + 0.8f, acrossZ = car.extents.z + 0.8f;
        foreach (float above in new[] { 0.25f, 0.9f, 1.7f })
        {
            for (int k = 0; k < 16; k++)
            {
                float angle = k * Mathf.PI / 8f;
                spots.Add(new Vector3(car.center.x + Mathf.Cos(angle) * acrossX, car.min.y + above, car.center.z + Mathf.Sin(angle) * acrossZ));
            }
        }
        Vector3 overRoof = new Vector3(car.center.x, car.max.y + 1f, car.center.z);
        spots.Add(overRoof);
        spots.Add(overRoof + Vector3.right * car.extents.x + Vector3.forward * car.extents.z);
        spots.Add(overRoof - Vector3.right * car.extents.x - Vector3.forward * car.extents.z);
        return spots;
    }

    // Can the player reach this triangle of the car with a tool? Not if it faces down (under the car),
    // not if looking straight out of it you run into the car itself (it is on the inside of the car),
    // and only if it is in sight of a spot around the car. (Looking straight out isn't enough on its own:
    // that ray can slip out through a gap, under the car or through the grille, from a place no tool gets to.)
    // Ray hits on back faces must be on (see FindPixelPositions), or a ray from inside the car would go
    // straight through its panels and windows.
    static bool CanReach(Vector3 a, Vector3 b, Vector3 c, Collider[] carColliders, List<Vector3> toolSpots)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        if (normal.y < -0.6f)
            return false;
        Vector3 start = (a + b + c) / 3f + normal * 0.01f;
        if (HitsCar(start, normal, 3f, carColliders))
            return false;
        // The spots it faces most first: those are the likeliest to be in sight, so most triangles stop early.
        int candidates = 0;
        foreach (Vector3 spot in toolSpots)
        {
            Vector3 toSpot = (spot - start).normalized;
            float facing = Vector3.Dot(toSpot, normal);
            if (facing <= 0.15f)
                continue;
            if (candidates == spotOrder.Length)
                break;
            spotOrder[candidates] = spot;
            spotFacing[candidates] = -facing;
            candidates++;
        }
        System.Array.Sort(spotFacing, spotOrder, 0, candidates);
        for (int k = 0; k < candidates; k++)
        {
            Vector3 toSpot = spotOrder[k] - start;
            float distance = toSpot.magnitude;
            if (!HitsCar(start, toSpot / distance, distance, carColliders))
                return true;
        }
        return false;
    }

    static readonly Vector3[] spotOrder = new Vector3[64];
    static readonly float[] spotFacing = new float[64];

    static bool HitsCar(Vector3 start, Vector3 direction, float distance, Collider[] carColliders)
    {
        int count = Physics.RaycastNonAlloc(start, direction, reachHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int h = 0; h < count; h++)
        {
            if (System.Array.IndexOf(carColliders, reachHits[h].collider) >= 0)
                return true;
        }
        return false;
    }

    // For every pixel, finds the neighbouring pixel that is lowest on the car: that is where soap runs to.
    // Only neighbours that are really next to it on the car count (not across a seam in the texture).
    // A pixel on a slope with nothing lower next to it is a bottom edge, where soap drips off.
    void FindDownhillPixels()
    {
        int count = width * height;
        downhill = new int[count];
        dripEdge = new bool[count];
        soapAfterRunning = new float[count];
        float pixelSize = 1f / pixelsPerMeter;
        const float steep = 0.3f; // flatter than this (about 17 degrees) and soap stays put
        Bounds car = GetComponent<Renderer>().bounds;
        foreach (Renderer r in CarRoot().GetComponentsInChildren<Renderer>())
            car.Encapsulate(r.bounds);
        carCenter = car.center;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                downhill[i] = -1;
                if (!onSurface[i])
                    continue;
                float steepest = steep;
                bool hasHigherNeighbour = false;
                for (int ny = y - 1; ny <= y + 1; ny++)
                {
                    for (int nx = x - 1; nx <= x + 1; nx++)
                    {
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height || (nx == x && ny == y))
                            continue;
                        int n = ny * width + nx;
                        if (!onSurface[n])
                            continue;
                        Vector3 step = pixelPosition[n] - pixelPosition[i];
                        float distance = step.magnitude;
                        if (distance < 1e-5f || distance > pixelSize * 3f)
                            continue;
                        float slope = -step.y / distance; // how much it goes down per meter
                        if (slope > steepest)
                        {
                            steepest = slope;
                            downhill[i] = n;
                        }
                        if (slope < -steep)
                            hasHigherNeighbour = true;
                    }
                }
                dripEdge[i] = downhill[i] < 0 && hasHigherNeighbour;
            }
        }
    }

    // Thick soap slides one pixel down the car. At a bottom edge it drips off onto the ground.
    void RunSoapDown()
    {
        if (!soapMayRun)
            return;
        System.Array.Copy(soap, soapAfterRunning, soap.Length);
        soapMoved.Clear();
        for (int i = 0; i < soap.Length; i++)
        {
            float extra = soap[i] - soapThatSticks;
            if (extra <= 0f)
                continue;
            float running = extra * soapRunSpeed;
            int below = downhill[i];
            if (below >= 0)
            {
                // Soap arriving on a clean spot keeps soaking from where it started.
                if (soapAfterRunning[below] <= 0f)
                {
                    soapStartTime[below] = soapStartTime[i];
                    soapReadyTime[below] = soapReadyTime[i];
                }
                soapAfterRunning[below] = Mathf.Min(1f, soapAfterRunning[below] + running);
                soapAfterRunning[i] -= running;
                soapMoved.Add(i);
                soapMoved.Add(below);
            }
            else if (dripEdge[i])
            {
                soapAfterRunning[i] -= running;
                soapMoved.Add(i);
                // It drips onto the floor just outside the car.
                Vector3 here = NowFromStart(pixelPosition[i]);
                Vector3 outward = here - NowFromStart(carCenter);
                outward.y = 0f;
                WetGround.Splash(here + outward.normalized * 0.12f, 0.15f, running * 0.3f, running * 0.5f);
            }
        }
        if (soapMoved.Count == 0)
        {
            soapMayRun = false; // everything has settled until more soap comes
            return;
        }

        float[] before = soap;
        soap = soapAfterRunning;
        soapAfterRunning = before;
        foreach (int i in soapMoved)
            UpdatePixel(i);
        textureChanged = true;
        if (foamClumps != null)
            foamClumps.SoapChanged();
    }

    // Reads any texture at this surface's size (works even if the texture isn't marked Read/Write).
    Color[] ReadTexture(Texture source)
    {
        RenderTexture temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(source, temporary);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = temporary;
        Texture2D copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        copy.Apply(false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(temporary);
        Color[] colors = copy.GetPixels();
        Destroy(copy);
        return colors;
    }

    // How much soap is at a point on the surface (uv = 0..1). Used by FoamClumps.
    public float GetSoap(Vector2 uv)
    {
        return soap[PixelIndex(uv)];
    }

    // The pixel at a point on the surface (uv = 0..1).
    int PixelIndex(Vector2 uv)
    {
        int x = Mathf.Clamp((int)(uv.x * width), 0, width - 1);
        int y = Mathf.Clamp((int)(uv.y * height), 0, height - 1);
        return y * width + x;
    }

    // Fills the surface with mud and grime. With a dirt mask the mud goes where the mask is white,
    // otherwise there is more mud low on the car (road dirt). Random patches on top so it
    // doesn't look like a flat color.
    void MakeStartingDirt(Color[] mask)
    {
        int count = width * height;
        looseDirt = new float[count];
        grime = new float[count];
        mudShade = new float[count];
        soap = new float[count];
        soapStartTime = new float[count];
        soapReadyTime = new float[count];
        loosened = new bool[count];
        foamVariation = new float[count];
        wetness = new float[count];
        shine = new float[count];
        waxed = new float[count];
        foamMaskPixels = new byte[count];
        pixels = new Color32[count];
        float seed = Random.value * 100f;
        float groundY = LowestPointOfCar();
        // How dirty this car is this time. A less dirty car also gets clean patches here and there
        // (the dirt is thinned out, and then a little is taken off everywhere).
        float amount = Mathf.Clamp(dirtiness + Random.Range(-randomDirtiness, randomDirtiness), 0.2f, 1.5f);
        float thinOut = Mathf.Max(0f, 1f - amount) * 0.08f;

        for (int i = 0; i < count; i++)
        {
            if (onSurface[i])
            {
                Vector3 p = pixelPosition[i];
                float patches = Noise(p * 3f, seed);                 // big mud patches
                float splashes = Noise(p * 12f, seed + 50f);         // smaller splashes
                float grain = Noise(p * 45f, seed + 90f);            // fine dried-mud grain
                float road = Mathf.Clamp01(1.1f - (p.y - groundY));  // 1 near the ground, 0 at the top

                if (mask != null)
                    looseDirt[i] = Mathf.Clamp01(mask[i].grayscale * (0.75f + (patches - 0.5f) * 0.6f) + (grain - 0.5f) * 0.2f);
                else
                    looseDirt[i] = Mathf.Clamp01(0.35f + road * 0.7f + (patches - 0.5f) * 0.8f
                                                 + Mathf.SmoothStep(0.55f, 0.8f, splashes) * 0.3f + (grain - 0.5f) * 0.2f);
                grime[i] = Mathf.Clamp01(0.35f + patches * 0.4f);
                looseDirt[i] = Mathf.Clamp01(looseDirt[i] * amount - thinOut);
                grime[i] = Mathf.Clamp01(grime[i] * amount - thinOut);
                mudShade[i] = Mathf.Clamp01(0.3f + road * 0.5f + (splashes - 0.5f) + (grain - 0.5f) * 0.4f);
                foamVariation[i] = Mathf.Clamp01(Noise(p * 20f, seed + 130f));
                if (reachable[i])
                    startingDirt += DirtAt(i);
            }
            UpdatePixel(i);
        }
    }

    // How dirty one pixel looks: mud, plus the part of the grime that shows.
    float DirtAt(int i)
    {
        return looseDirt[i] + grime[i] * grimeStrength;
    }

    // How clean this surface is: 0 = as dirty as it started, 1 = all the dirt is gone.
    // Soap still on it counts against it, so the car has to be rinsed too: thick foam counts fully,
    // a thin leftover film only a little. Only the parts a player can reach count (see reachable).
    public float GetCleanliness()
    {
        if (looseDirt == null)
            return 0f;
        float dirtLeft = 0f;
        int pixelsOnSurface = 0;
        float soapLeft = 0f;
        for (int i = 0; i < looseDirt.Length; i++)
        {
            if (!reachable[i])
                continue;
            pixelsOnSurface++;
            dirtLeft += DirtAt(i);
            if (soap[i] >= MinSoap)
                soapLeft += Mathf.Clamp01(soap[i] / FullFoam);
        }
        float dirtRemoved = startingDirt > 0f ? 1f - dirtLeft / startingDirt : 1f;
        float soapy = pixelsOnSurface > 0 ? soapLeft / pixelsOnSurface : 0f;
        return Mathf.Clamp01(dirtRemoved) * (1f - soapy);
    }

    // This much soap (or more) on a pixel counts as fully soapy for GetCleanliness.
    const float FullFoam = 0.4f;

    // What the reachable part of the surface looks like right now, each as a share from 0 to 1.
    // The tutorial uses these to see what the player has done.
    public struct Stats
    {
        public float dirtRemoved; // how much of the starting dirt is gone
        public float soapy;       // covered in soap
        public float soaked;      // soap that has soaked long enough (foam turned brown, ready to rinse)
        public float wet;         // wet paint
        public float shiny;       // polished paint
        public float waxed;       // waxed paint
    }

    public Stats GetStats()
    {
        Stats stats = new Stats();
        if (looseDirt == null)
            return stats;
        float dirtLeft = 0f;
        int count = 0, soapyPixels = 0, soakedPixels = 0, wetPixels = 0, shinyPixels = 0, waxedPixels = 0;
        for (int i = 0; i < looseDirt.Length; i++)
        {
            if (!reachable[i])
                continue;
            count++;
            dirtLeft += DirtAt(i);
            if (soap[i] >= MinSoap)
            {
                soapyPixels++;
                if (Time.time >= soapReadyTime[i])
                    soakedPixels++;
            }
            if (wetness[i] > 0.2f)
                wetPixels++;
            if (shine[i] > 0.3f)
                shinyPixels++;
            if (waxed[i] > 0.3f)
                waxedPixels++;
        }
        if (count == 0)
            return stats;
        stats.dirtRemoved = startingDirt > 0f ? Mathf.Clamp01(1f - dirtLeft / startingDirt) : 1f;
        stats.soapy = (float)soapyPixels / count;
        stats.soaked = (float)soakedPixels / count;
        stats.wet = (float)wetPixels / count;
        stats.shiny = (float)shinyPixels / count;
        stats.waxed = (float)waxedPixels / count;
        return stats;
    }

    // How many pixels of this surface the player can reach (about its area: bigger surfaces count more
    // towards how clean the whole car is; a wheel counts much less than the body).
    public int PixelCount { get; private set; }

    // The lowest point of the whole car (all its meshes), used as "the ground" for road dirt.
    float LowestPointOfCar()
    {
        float lowest = float.MaxValue;
        foreach (MeshRenderer r in CarRoot().GetComponentsInChildren<MeshRenderer>())
            lowest = Mathf.Min(lowest, r.bounds.min.y);
        return lowest;
    }

    // Smooth random value (0..1) that changes across the surface in any direction.
    float Noise(Vector3 p, float seed)
    {
        return (Mathf.PerlinNoise(p.x + seed, p.y)
              + Mathf.PerlinNoise(p.z + seed, p.y + 33f)
              + Mathf.PerlinNoise(p.x + 51f, p.z + seed)) / 3f * 1.4f - 0.2f;
    }

    // A point in today's world -> the same spot on the car as it stood at the start (where pixelPosition is).
    Vector3 AtStart(Vector3 worldPoint)
    {
        return startLocalToWorld.MultiplyPoint3x4(transform.InverseTransformPoint(worldPoint));
    }

    // The other way: a spot from the start -> where it is in the world now.
    Vector3 NowFromStart(Vector3 startPoint)
    {
        return transform.TransformPoint(startWorldToLocal.MultiplyPoint3x4(startPoint));
    }

    // Applies a tool (water, soap, sponge...) in a round spot around the point where it hit the car.
    // uv = the hit's place on the texture, point/normal = the hit in the world.
    // strength scales the tool (1 = one full hit; hand tools pass less for a short rub).
    public void Spray(Vector2 uv, Vector3 point, Vector3 normal, CleaningTool tool, float strength = 1f)
    {
        Vector3 pointAtStart = AtStart(point);
        int centerX = (int)(uv.x * width);
        int centerY = (int)(uv.y * height);
        // Look at the pixels around the hit on the texture; the real distance on the car decides.
        int reach = Mathf.CeilToInt(tool.radius * pixelsPerMeter * 1.5f);

        for (int y = -reach; y <= reach; y++)
        {
            for (int x = -reach; x <= reach; x++)
            {
                int px = centerX + x;
                int py = centerY + y;
                if (px < 0 || py < 0 || px >= width || py >= height)
                    continue;
                int i = py * width + px;
                if (!onSurface[i])
                    continue;
                float distance = Vector3.Distance(pixelPosition[i], pointAtStart) / tool.radius;
                if (distance > 1f)
                    continue;

                // Strongest in the middle of the spot, weaker at the edge.
                float amount = (1f - distance) * strength;

                // Soap that has sat long enough makes the dirt easier to wash off.
                if (soap[i] >= MinSoap && Time.time >= soapReadyTime[i])
                    loosened[i] = true;
                float looseRemoval = loosened[i] ? tool.soakedLooseDirtRemoval : tool.looseDirtRemoval;
                float grimeRemoval = loosened[i] ? tool.soakedGrimeRemoval : tool.grimeRemoval;
                looseDirt[i] = Mathf.Max(0f, looseDirt[i] - looseRemoval * amount);
                grime[i] = Mathf.Max(0f, grime[i] - grimeRemoval * amount);

                // Fresh soap starts its soak timer; water rinses soap off.
                if (tool.soapAdded > 0f)
                {
                    if (soap[i] <= 0f)
                    {
                        soapStartTime[i] = Time.time;
                        soapReadyTime[i] = Time.time + tool.soapSoakTime;
                    }
                    soap[i] = Mathf.Min(1f, soap[i] + tool.soapAdded * amount);
                    soapMayRun = true;
                }
                soap[i] = Mathf.Max(0f, soap[i] - tool.soapRinse * amount);
                if (tool.soapRinse > 0f && soap[i] < MinSoap)
                    soap[i] = 0f; // rinse away the last invisible bit too

                // Water makes the paint wet; the towel dries it and polishes clean, dry paint.
                wetness[i] = Mathf.Clamp01(wetness[i] + (tool.wetnessAdded - tool.drying) * amount);
                if (tool.polish > 0f && wetness[i] < 0.1f && IsClean(i))
                    shine[i] = Mathf.Min(1f, shine[i] + tool.polish * amount);
                if (tool.wax > 0f && IsClean(i))
                    waxed[i] = Mathf.Min(1f, waxed[i] + tool.wax * amount);

                UpdatePixel(i);
            }
        }

        textureChanged = true;

        // Tell the 3D foam mounds: new soap may add a mound, any soap change resizes them.
        if (foamClumps != null)
        {
            if (tool.soapAdded > 0f)
                foamClumps.SoapHit(uv, point, normal);
            else if (tool.soapRinse > 0f)
                foamClumps.SoapChanged();
        }
    }

    // No mud, no grime and no soap left on this pixel.
    bool IsClean(int i)
    {
        return looseDirt[i] < 0.05f && grime[i] < 0.05f && soap[i] < MinSoap;
    }

    // How far the soap at a point has soaked: 0 = just sprayed, 1 = ready to rinse.
    public float GetSoakProgress(Vector2 uv)
    {
        return SoakProgress(PixelIndex(uv));
    }

    float SoakProgress(int i)
    {
        if (soap[i] <= 0f)
            return 0f;
        float soakTime = soapReadyTime[i] - soapStartTime[i];
        if (soakTime <= 0f)
            return 1f;
        return Mathf.Clamp01((Time.time - soapStartTime[i]) / soakTime);
    }

    // Twice a second, recolor the soapy pixels so the foam slowly turns brown while it soaks,
    // and let wet paint dry a little.
    // Only pixels still soaking (or that just finished) or still wet are recolored, so the rest costs nothing.
    void Update()
    {
        if (Time.time >= nextSoapRun)
        {
            nextSoapRun = Time.time + 0.25f;
            RunSoapDown();
        }

        if (Time.time < nextSoakRefresh)
            return;
        nextSoakRefresh = Time.time + 0.5f;

        float driedPerRefresh = 0.5f / dryingTime;
        bool anySoaking = false;
        bool anyWet = false;
        for (int i = 0; i < soap.Length; i++)
        {
            bool soaking = soap[i] > 0f && Time.time - 0.5f < soapReadyTime[i];
            bool wet = wetness[i] > 0f;
            if (wet)
                wetness[i] = Mathf.Max(0f, wetness[i] - driedPerRefresh);
            if (soaking || wet)
                UpdatePixel(i);
            anySoaking |= soaking;
            anyWet |= wet;
        }
        if (anySoaking || anyWet)
            textureChanged = true;
        if (anySoaking && foamClumps != null)
            foamClumps.SoapChanged(); // the 3D mounds change color too
    }

    // Send the new pixels to the GPU once per frame, only if something was cleaned.
    void LateUpdate()
    {
        if (textureChanged)
        {
            surfaceTexture.SetPixels32(pixels);
            surfaceTexture.Apply(false);
            foamMask.SetPixelData(foamMaskPixels, 0);
            foamMask.Apply(false);
            textureChanged = false;
        }
    }

    // Works out the color of one pixel: paint, then grime, then mud, then water, then foam on top.
    // Alpha is smoothness: clean paint is shiny (more after polishing), wet paint is glossy,
    // dirt is matte, foam is wet and a bit shiny.
    void UpdatePixel(int i)
    {
        Color paint = paintPixels != null ? paintPixels[i] * paintColor : paintColor;
        Color color = Color.Lerp(paint, grimeColor, grime[i] * grimeStrength);
        Color mud = Color.Lerp(lightMudColor, darkMudColor, mudShade[i]);
        color = Color.Lerp(color, mud, looseDirt[i]);

        // How wet it looks: a quick spray already shows, and it dries off in uneven patches.
        float wet = Mathf.Clamp01(wetness[i] * 3f - foamVariation[i] * 0.4f);
        // Water soaks into mud and grime, so they go darker than wet paint does.
        float dirtCover = Mathf.Max(looseDirt[i], grime[i] * grimeStrength);
        color *= 1f - wetDarkening * wet * (1f + dirtCover * 0.6f);

        // Polished paint is shiny, and wax makes it a bit glossier too.
        float paintSmoothness = Mathf.Lerp(dullSmoothness, polishedSmoothness, Mathf.Max(shine[i], waxed[i] * 0.5f));
        float smoothness = Mathf.Lerp(paintSmoothness, 0.1f, dirtCover);
        // The film of water on top is glossy, even over mud.
        smoothness = Mathf.Lerp(smoothness, Mathf.Max(smoothness, wetSmoothness), wet);

        // Foam: uneven edges (foamVariation), thin foam still lets a little paint show through.
        float foam = Mathf.Clamp01(soap[i] * 2.5f - foamVariation[i] * 0.6f);
        // Foam turns from white to light brown while it soaks (brown = dirt loosened, ready to rinse).
        Color currentFoamColor = Color.Lerp(foamColor, soakedFoamColor, SoakProgress(i));
        color = Color.Lerp(color, currentFoamColor, foam * 0.92f);
        color.a = Mathf.Lerp(smoothness, foamSmoothness, foam);
        pixels[i] = color;
        foamMaskPixels[i] = (byte)(foam * 255f);
    }
}
