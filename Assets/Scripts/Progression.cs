using System.Collections.Generic;
using UnityEngine;

// Keeps track of how far the player has got (cars washed, what they bought, the garage) and works out
// the next goal, which the watch shows on its wallet page. The steps:
//   1. Start with only a sponge and a bucket: wash a car for someone on the street.
//   2. Buy the water gun in the shop, then the soap nozzle (and refills, sprays, snacks...).
//   3. Save up and buy the garage: customers then drive their cars to it and pay more.
//   4. Get the foam cannon, polish a car for a tip, get the turbo nozzle.
//   5. Wash 10 cars, then the final goal: FinalCars cars washed and FinalMoney in the bank (see Won).
public static class Progression
{
    public static int CarsWashed { get; private set; }
    public static int CarsWashedInGarage { get; private set; }
    // How many times a customer tipped for a polished car.
    public static int ShineTips { get; private set; }
    // The final goal has been reached (the "you did it" screen has been shown; the game goes on).
    public static bool Won { get; set; }
    static readonly HashSet<string> bought = new HashSet<string>();

    public const int FinalCars = 20;
    public const int FinalMoney = 1000;

    public static bool ReachedFinalGoal(int money) => CarsWashed >= FinalCars && money >= FinalMoney;

    // A new play session starts from zero (Unity keeps static values between Play presses in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAll()
    {
        CarsWashed = 0;
        CarsWashedInGarage = 0;
        ShineTips = 0;
        Won = false;
        bought.Clear();
    }

    public static IEnumerable<string> BoughtNames => bought;

    // Back to how it was in a saved game.
    public static void Restore(int carsWashed, int carsWashedInGarage, int shineTips, bool won, IEnumerable<string> boughtNames)
    {
        CarsWashed = carsWashed;
        CarsWashedInGarage = carsWashedInGarage;
        ShineTips = shineTips;
        Won = won;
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

    public static void ShineTip()
    {
        ShineTips++;
    }

    static bool GarageOwned => GarageManager.Instance != null && GarageManager.Instance.Owned;

    // The next thing to do, in a few words.
    public static string NextGoal(int money)
    {
        if (Won)
            return "You did it! Cars washed: " + CarsWashed;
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
        if (ShineTips == 0)
            return "Polish a clean car for a tip (Microfiber Towel or Shine Wax)";
        if (!HasBought("Turbo Nozzle"))
            return "Buy the Turbo Nozzle ($45)";
        if (CarsWashed < 10)
            return "Wash 10 cars: " + CarsWashed + " / 10";
        return "Final goal: " + Mathf.Min(CarsWashed, FinalCars) + " / " + FinalCars + " cars and $"
               + Mathf.Min(money, FinalMoney) + " / $" + FinalMoney;
    }
}
