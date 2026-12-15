using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Saves the player's progress to a file and loads it back: money, energy, food, the day and time,
// cars washed, what was bought, the garage, and the bought things that still exist (tools, soap
// cans, sprays, snacks), with how full they are.
// Loaded things are put on a desk: the garage's workbench (and the shelf under it) once the player owns
// the garage, otherwise the table where the game starts (see DayCycle.storageDesk). Each one goes in the
// first free spot that fits it, so nothing is dropped on the floor.
// The file is savegame.json in Application.persistentDataPath (on the Quest: the app's own folder).
public static class SaveGame
{
    [Serializable]
    public class Data
    {
        public int version = 1;
        public int money;
        public float energy = 100f;
        public float food = 100f;
        public float totalMinutes;
        public bool garageOwned;
        public int carsWashed;
        public int carsWashedInGarage;
        public int shineTips;
        public int bestStars;
        public bool won;
        public List<string> bought = new List<string>();
        public List<Item> items = new List<Item>();

        public int Day => 1 + (int)(totalMinutes / (24f * 60f));
    }

    [Serializable]
    public class Item
    {
        public string name;
        // How full it is (0..1), or how many refills a soap can has left. -1 = nothing to remember.
        public float amount = -1f;
    }

    static string FilePath => Path.Combine(Application.persistentDataPath, "savegame.json");

    public static bool Exists => File.Exists(FilePath);

    // Reads the save without loading it (for the menu: "Continue - Day 3, $240"). Null if there is none.
    public static Data Peek()
    {
        if (!Exists)
            return null;
        try
        {
            return JsonUtility.FromJson<Data>(File.ReadAllText(FilePath));
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not read the saved game: " + e.Message);
            return null;
        }
    }

    public static void Delete()
    {
        if (Exists)
            File.Delete(FilePath);
    }

    // Writes the game as it is now.
    public static void Save()
    {
        Data data = new Data();
        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats != null)
        {
            data.money = stats.money;
            data.energy = stats.energy;
            data.food = stats.food;
        }
        if (GameClock.Instance != null)
            data.totalMinutes = GameClock.Instance.TotalMinutes;
        data.garageOwned = GarageManager.Instance != null && GarageManager.Instance.Owned;
        data.carsWashed = Progression.CarsWashed;
        data.carsWashedInGarage = Progression.CarsWashedInGarage;
        data.shineTips = Progression.ShineTips;
        data.bestStars = Progression.BestStars;
        data.won = Progression.Won;
        data.bought.AddRange(Progression.BoughtNames);

        GarageManager garage = GarageManager.Instance;
        foreach (ShopItem item in UnityEngine.Object.FindObjectsByType<ShopItem>(FindObjectsInactive.Exclude))
        {
            if (!item.IsBought || (garage != null && item == garage.key))
                continue;
            data.items.Add(new Item { name = item.itemName, amount = AmountOf(item.gameObject) });
        }

        try
        {
            File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not save the game: " + e.Message);
        }
    }

    // Puts the saved game into the scene (call it right after the scene has started).
    public static bool Load()
    {
        Data data = Peek();
        if (data == null)
            return false;

        PlayerStats stats = UnityEngine.Object.FindAnyObjectByType<PlayerStats>();
        if (stats != null)
        {
            stats.money = data.money;
            stats.energy = data.energy;
            stats.food = data.food;
            stats.EarnedToday = 0;
            stats.SpentToday = 0;
        }
        if (GameClock.Instance != null)
            GameClock.Instance.SetTotalMinutes(data.totalMinutes);
        Progression.Restore(data.carsWashed, data.carsWashedInGarage, data.shineTips, data.bestStars, data.won, data.bought);
        if (data.garageOwned && GarageManager.Instance != null)
            GarageManager.Instance.Unlock(true);

        // The things the player had, put back on the desk (see PutOnDesk).
        List<Collider> desks = StorageDesks(data.garageOwned);
        Physics.SyncTransforms();

        // Biggest first, so the small things fill the gaps.
        var copies = new List<GameObject>();
        foreach (Item saved in data.items)
        {
            ShopItem shelfItem = FindOnShelf(saved.name);
            if (shelfItem == null)
                continue;
            GameObject copy = UnityEngine.Object.Instantiate(shelfItem.gameObject, HoldingPlace, shelfItem.transform.rotation);
            copy.name = shelfItem.name;
            copy.SetActive(true);
            copy.GetComponent<ShopItem>().MarkOwned();
            SetAmount(copy, saved.amount);
            copies.Add(copy);
        }
        Physics.SyncTransforms();
        copies.Sort((a, b) => Footprint(b).CompareTo(Footprint(a)));
        foreach (GameObject copy in copies)
            PlaceOnDesks(copy, desks);
        // Today's customers (how dirty their cars are, what they want) depend on the day.
        foreach (NpcCustomer customer in UnityEngine.Object.FindObjectsByType<NpcCustomer>())
            customer.NewDay();
        DayCycle.Instance?.DayStarted();
        return true;
    }

    // Where the player's things are kept: the garage workbench and the shelf under it once the garage is
    // owned, then the start table.
    static List<Collider> StorageDesks(bool garageOwned)
    {
        var desks = new List<Collider>();
        DayCycle days = DayCycle.Instance;
        if (days != null)
        {
            if (garageOwned)
            {
                desks.Add(days.garageStorageDesk);
                desks.Add(days.garageStorageShelf);
            }
            desks.Add(days.storageDesk);
        }
        desks.RemoveAll(d => d == null);
        return desks;
    }

    // A free spot on the desks, or else on top of the pile, or (everything full) the first spot.
    // False if it fits on none of them (every desk hidden, or the item wider than every desk's top).
    static bool PlaceOnDesks(GameObject item, List<Collider> desks)
    {
        return PutOnDesk(item, desks) || PileOnDesk(item, desks) || PutOnDesk(item, desks, true);
    }

    // Puts something the player just bought on their desk (see ShopItem). False if no desk can take it
    // (then the item wasn't moved).
    public static bool PutOnStorageDesk(GameObject item)
    {
        List<Collider> desks = StorageDesks(GarageManager.Instance != null && GarageManager.Instance.Owned);
        if (desks.Count == 0)
            return false;
        Physics.SyncTransforms();
        return PlaceOnDesks(item, desks);
    }

    // Far away from everything, where a loaded item waits until it gets its place.
    static readonly Vector3 HoldingPlace = new Vector3(0f, -500f, 0f);

    // The item's size: everything that can be seen or touched.
    static Bounds SizeOf(GameObject item)
    {
        Bounds? size = null;
        foreach (Renderer r in item.GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer) && r.enabled)
                size = size.HasValue ? Encapsulated(size.Value, r.bounds) : r.bounds;
        foreach (Collider c in item.GetComponentsInChildren<Collider>())
            if (!c.isTrigger && c.enabled)
                size = size.HasValue ? Encapsulated(size.Value, c.bounds) : c.bounds;
        return size ?? new Bounds(item.transform.position, Vector3.one * 0.1f);
    }

    static float Footprint(GameObject item)
    {
        Vector3 size = SizeOf(item).size;
        return size.x * size.z;
    }

    // Finds a free spot for the item on one of the desks (in order): a place on the desk's top where it
    // doesn't touch anything already there (the sponge, the bucket, the wall, things put down before it),
    // searched row by row, 4 cm at a time. Returns false if no desk has room left.
    // anywhere = the very last resort (desks and piles full): the first spot, held in place by StayOnDesk.
    static bool PutOnDesk(GameObject item, List<Collider> desks, bool anywhere = false)
    {
        Bounds size = SizeOf(item);
        Vector3 offset = size.center - item.transform.position;
        const float gap = 0.015f;
        const float step = 0.04f;
        Vector3 half = size.extents + new Vector3(gap, 0f, gap);
        foreach (Collider desk in desks)
        {
            if (!desk.gameObject.activeInHierarchy)
                continue;
            Bounds top = desk.bounds;
            float floor = top.max.y + 0.005f;
            // The desk's top must be big enough for the item at all.
            if (half.x * 2f > top.size.x || half.z * 2f > top.size.z)
                continue;
            for (float z = top.min.z + half.z; z <= top.max.z - half.z + 0.001f; z += step)
            {
                for (float x = top.min.x + half.x; x <= top.max.x - half.x + 0.001f; x += step)
                {
                    Vector3 center = new Vector3(x, floor + half.y + 0.002f, z);
                    if (!anywhere && Physics.CheckBox(center, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    // Free: stand the item here, with its lowest point on the desk.
                    item.transform.position = new Vector3(x, floor + size.extents.y, z) - offset;
                    StopMoving(item);
                    if (anywhere)
                        item.AddComponent<StayOnDesk>();
                    Physics.SyncTransforms();
                    return true;
                }
            }
        }
        return false;
    }

    // The desks are full: it goes on top of the things already there, at the lowest free spot (found by
    // lowering it from above until it touches something), and is held there until the player picks it up
    // (StayOnDesk), so it can't roll off. Piles go up to 60 cm above the desk.
    static bool PileOnDesk(GameObject item, List<Collider> desks)
    {
        Bounds size = SizeOf(item);
        Vector3 offset = size.center - item.transform.position;
        const float step = 0.05f;
        Vector3 half = size.extents + new Vector3(0.01f, 0f, 0.01f);
        float bestBottom = float.MaxValue;
        Vector3 best = Vector3.zero;
        foreach (Collider desk in desks)
        {
            if (!desk.gameObject.activeInHierarchy)
                continue;
            Bounds top = desk.bounds;
            if (half.x * 2f > top.size.x || half.z * 2f > top.size.z)
                continue;
            float startY = top.max.y + 0.7f + half.y;
            for (float z = top.min.z + half.z; z <= top.max.z - half.z + 0.001f; z += step)
            {
                for (float x = top.min.x + half.x; x <= top.max.x - half.x + 0.001f; x += step)
                {
                    Vector3 from = new Vector3(x, startY, z);
                    if (!Physics.BoxCast(from, half, Vector3.down, out RaycastHit hit, Quaternion.identity, 1.0f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        continue;
                    float bottom = startY - hit.distance - half.y;
                    // It must land on this desk or on things on it (not on something that sticks out over it).
                    if (bottom < top.max.y - 0.01f || bottom > top.max.y + 0.6f || bottom >= bestBottom)
                        continue;
                    bestBottom = bottom;
                    best = new Vector3(x, bottom, z);
                }
            }
        }
        if (bestBottom == float.MaxValue)
            return false;
        item.transform.position = new Vector3(best.x, best.y + 0.003f + size.extents.y, best.z) - offset;
        item.AddComponent<StayOnDesk>();
        Physics.SyncTransforms();
        return true;
    }

    static void StopMoving(GameObject item)
    {
        Rigidbody body = item.GetComponent<Rigidbody>();
        if (body == null || body.isKinematic)
            return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    static Bounds Encapsulated(Bounds a, Bounds b)
    {
        a.Encapsulate(b);
        return a;
    }

    // The item on the shop shelf with this name (the one still for sale), to copy.
    static ShopItem FindOnShelf(string itemName)
    {
        ShopItem found = null;
        foreach (ShopItem item in UnityEngine.Object.FindObjectsByType<ShopItem>(FindObjectsInactive.Include))
        {
            if (item.itemName != itemName || item.IsBought)
                continue;
            if (found == null || (!found.gameObject.activeInHierarchy && item.gameObject.activeInHierarchy))
                found = item;
        }
        return found;
    }

    static float AmountOf(GameObject item)
    {
        SoapRefill can = item.GetComponent<SoapRefill>();
        if (can != null)
            return can.refills;
        SprayHead head = item.GetComponent<SprayHead>();
        if (head != null && head.HasTank)
            return head.Fullness;
        SprayBottle bottle = item.GetComponent<SprayBottle>();
        if (bottle != null)
            return bottle.Fullness;
        return -1f;
    }

    static void SetAmount(GameObject item, float amount)
    {
        if (amount < 0f)
            return;
        SoapRefill can = item.GetComponent<SoapRefill>();
        if (can != null)
            can.SetRefills(Mathf.RoundToInt(amount));
        SprayHead head = item.GetComponent<SprayHead>();
        if (head != null)
            head.SetFullness(amount);
        SprayBottle bottle = item.GetComponent<SprayBottle>();
        if (bottle != null)
            bottle.SetFullness(amount);
    }
}
