using System.Collections.Generic;
using UnityEngine;

// Keeps track of how far the player has got (cars washed, what they bought, the garage) and works out
// the next goal, which the watch shows on its wallet page. The steps:
//   1. Start with only a sponge and a bucket: wash a car for someone on the street.
//   2. Buy the water gun in the shop, then the soap nozzle (and refills, sprays, snacks...).
//   3. Save up and buy the garage: customers then drive their cars to it and pay more.
//   4. Get the foam cannon and the turbo nozzle, and keep washing.
public static class Progression
{
    public static int CarsWashed { get; private set; }
    public static int CarsWashedInGarage { get; private set; }
    static readonly HashSet<string> bought = new HashSet<string>();

    // A new play session starts from zero (Unity keeps static values between Play presses in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAll()
    {
        CarsWashed = 0;
        CarsWashedInGarage = 0;
        bought.Clear();
    }

    public static IEnumerable<string> BoughtNames => bought;

    // Back to how it was in a saved game.
    public static void Restore(int carsWashed, int carsWashedInGarage, IEnumerable<string> boughtNames)
    {
        CarsWashed = carsWashed;
        CarsWashedInGarage = carsWashedInGarage;
        bought.Clear();
        foreach (string name in boughtNames)
            bought.Add(name);
    }

    public static void Bought(string itemName)
    {
        bought.Add(itemName);
    }

    public static bool HasBought(string itemName)
    {
        return bought.Contains(itemName);
    }

    public static void CarWashed(bool inGarage)
    {
        CarsWashed++;
        if (inGarage)
            CarsWashedInGarage++;
    }

    static bool GarageOwned => GarageManager.Instance != null && GarageManager.Instance.Owned;

    // The next thing to do, in a few words.
    public static string NextGoal(int money)
    {
        if (CarsWashed == 0)
            return "Wash a car for someone on the street";
        if (!HasBought("Water Gun") && !GarageOwned)
            return "Buy the Water Gun in the shop ($40)";
        if (!HasBought("Soap Nozzle") && !GarageOwned)
            return "Buy the Soap Nozzle ($25)";
        if (!GarageOwned)
        {
            int price = GarageManager.Instance != null ? GarageManager.Instance.Price : 0;
            return money >= price
                ? "Buy the garage! Grab the key on its door ($" + price + ")"
                : "Save up for the garage: $" + money + " / $" + price;
        }
        if (CarsWashedInGarage == 0)
            return "Wash a car in your garage";
        if (!HasBought("Foam Cannon"))
            return "Buy the Foam Cannon ($60)";
        if (!HasBought("Turbo Nozzle"))
            return "Buy the Turbo Nozzle ($45)";
        return "Cars washed: " + CarsWashed + ". Keep it up!";
    }
}
