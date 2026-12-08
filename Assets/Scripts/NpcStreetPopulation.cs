using UnityEngine;

public class NpcStreetPopulation : MonoBehaviour
{
    public NpcWalker template;
    [Min(1)] public int count = 3;
    public Transform seatedSpot;
    public NpcRoute yardRoute;
    [Min(0.1f)] public float yardWalkSpeed = 0.8f;

    [System.Serializable]
    struct Outfit
    {
        public Material hoodie;
        public Material trousers;
        public Material cap;
    }

    [SerializeField] Outfit[] outfits = System.Array.Empty<Outfit>();

    void Start()
    {
        if (template == null || template.route == null || template.route.Count < 2)
        {
            Debug.LogWarning("Street population needs a walker with a route.", this);
            return;
        }

        NpcRoute route = template.route;
        float length = 0f;
        for (int i = 0; i < route.Count; i++)
            length += SegmentLength(route, i);
        if (length < 0.01f)
            return;

        int total = Mathf.Max(1, count);
        int walkers = total - (seatedSpot != null ? 1 : 0);
        bool hasYardWalker = walkers > 1 && yardRoute != null && yardRoute.Count >= 2;
        int streetWalkers = walkers - (hasYardWalker ? 1 : 0);
        float offset = Random.Range(0f, length);
        for (int i = 0; i < total; i++)
        {
            if (seatedSpot != null && i == total - 1)
            {
                NpcWalker neighbour = i == 0 ? template : Instantiate(template, seatedSpot.position, seatedSpot.rotation, transform);
                neighbour.name = "Seated Neighbour";
                neighbour.enabled = false;
                var life = neighbour.GetComponent<NpcStreetLife>();
                if (life != null) life.enabled = false;
                neighbour.gameObject.AddComponent<NpcSeatedIdle>().seat = seatedSpot;
                if (i != 0) Dress(neighbour, i);
                continue;
            }

            if (hasYardWalker && i == streetWalkers)
            {
                Vector3 entrance = yardRoute.GetPoint(0);
                SpawnWalker(i, yardRoute, entrance, yardRoute.GetPoint(1) - entrance);
                continue;
            }

            if (streetWalkers == 1)
            {
                SpawnWalker(i, route, template.transform.position, template.transform.forward);
                continue;
            }

            // Randomize within separate stretches so pedestrians do not spawn together.
            float distance = Mathf.Repeat(offset + (i + Random.Range(0.2f, 0.8f)) * length / streetWalkers, length);
            int segment = 0;
            while (segment < route.Count - 1 && distance >= SegmentLength(route, segment))
            {
                distance -= SegmentLength(route, segment);
                segment++;
            }

            Vector3 a = route.GetPoint(segment);
            Vector3 b = route.GetPoint((segment + 1) % route.Count);
            float segmentLength = SegmentLength(route, segment);
            Vector3 position = Vector3.Lerp(a, b, segmentLength > 0f ? distance / segmentLength : 0f);
            SpawnWalker(i, route, position, b - a);
        }
        // Clones inherit the template's default outfit before it receives its own colors.
        Dress(template, 0);
    }

    void SpawnWalker(int index, NpcRoute route, Vector3 position, Vector3 forward)
    {
        forward.y = 0f;
        Quaternion rotation = forward.sqrMagnitude > 0f ? Quaternion.LookRotation(forward) : Quaternion.identity;

        NpcWalker walker = index == 0 ? template : Instantiate(template, position, rotation, transform);
        walker.transform.SetPositionAndRotation(position, rotation);
        walker.route = route;
        if (route == yardRoute)
        {
            walker.name = "Yard Neighbour";
            walker.walkSpeed = yardWalkSpeed;
            walker.turnSpeed = 125f;
        }
        walker.FollowRoute();
        Animator animator = walker.GetComponent<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.Play(0, 0, Random.value);
        if (index != 0) Dress(walker, index);
    }

    void Dress(NpcWalker walker, int index)
    {
        if (outfits.Length == 0) return;
        Outfit outfit = outfits[index % outfits.Length];
        foreach (var renderer in walker.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Material material = renderer.name switch
            {
                "Shirt" => outfit.hoodie,
                "Pants" => outfit.trousers,
                "Hair" => outfit.cap,
                _ => null
            };
            if (material != null) renderer.sharedMaterial = material;
        }
    }

    static float SegmentLength(NpcRoute route, int index)
    {
        Vector3 delta = route.GetPoint((index + 1) % route.Count) - route.GetPoint(index);
        delta.y = 0f;
        return delta.magnitude;
    }
}
