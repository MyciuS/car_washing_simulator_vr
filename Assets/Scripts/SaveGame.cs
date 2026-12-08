using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Saves the player's progress to a file and loads it back: money, energy, food, the day and time,
// cars washed, what was bought, the garage, and the bought things that still exist (tools, soap
// cans, sprays, snacks), with how full they are.
// Loaded things are put on the table where the game starts (DayCycle.storageSpot), or on the garage's
// workbench once the player owns the garage (DayCycle.garageStorageSpot).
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
        Progression.Restore(data.carsWashed, data.carsWashedInGarage, data.bought);
        if (data.garageOwned && GarageManager.Instance != null)
            GarageManager.Instance.Unlock(true);

        // The things the player had, laid out on the table in rows (and dropped on the ground if they don't fit).
        DayCycle days = DayCycle.Instance;
        bool inGarage = data.garageOwned && days != null && days.garageStorageSpot != null;
        Transform spot = days == null ? null : inGarage ? days.garageStorageSpot : days.storageSpot;
        int columns = days == null ? 6 : Mathf.Max(1, inGarage ? days.garageStorageColumns : days.storageColumns);
        int rows = days != null ? Mathf.Max(1, days.storageRows) : 2;
        int n = 0;
        foreach (Item saved in data.items)
        {
            ShopItem shelfItem = FindOnShelf(saved.name);
            if (shelfItem == null)
                continue;
            Vector3 place = spot != null
                ? spot.position + spot.right * (n % columns) * 0.25f + spot.forward * (n / columns) * 0.25f
                : shelfItem.transform.position + Vector3.up * 0.3f;
            GameObject copy = UnityEngine.Object.Instantiate(shelfItem.gameObject, place, shelfItem.transform.rotation);
            copy.name = shelfItem.name;
            copy.SetActive(true);
            copy.GetComponent<ShopItem>().MarkOwned();
            SetAmount(copy, saved.amount);
            // Stand it on the table (its lowest point at the spot's height).
            Bounds? size = null;
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>())
                if (!(r is ParticleSystemRenderer) && r.enabled)
                    size = size.HasValue ? Encapsulated(size.Value, r.bounds) : r.bounds;
            if (size.HasValue)
                copy.transform.position += Vector3.up * (place.y - size.Value.min.y + 0.005f);
            // No room left on the table: let it fall (instead of floating in the air).
            Rigidbody body = copy.GetComponent<Rigidbody>();
            if (body != null && n >= columns * rows)
            {
                body.isKinematic = false;
                body.useGravity = true;
            }
            n++;
        }
        DayCycle.Instance?.DayStarted();
        return true;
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
