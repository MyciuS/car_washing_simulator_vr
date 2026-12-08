using UnityEngine;

// The working day. The car wash is open from openHour to closeHour (game time, see GameClock).
// After closing, customers stop asking for washes. When the last job is finished (or at the latest
// lateHours after closing) the day ends: the menu shows a summary of the day, and sleeping starts
// the next morning: the player is back at the start, rested, every customer's car is dirty again,
// and the game is saved.
// The player can also go to sleep early from the pause menu (SleepNow), for example once every car is washed.
// Running out of energy makes the player pass out (PassOut): the day ends there and costs a doctor's bill.
// It also shows the "you did it" screen once the final goal is reached (see Progression).
// Put this on the "Game Menu" object (next to GameMenu).
public class DayCycle : MonoBehaviour
{
    public static DayCycle Instance { get; private set; }

    public float openHour = 8f;
    public float closeHour = 20f;
    // A job still going at closing time can be finished, but at most this many hours after closing.
    public float lateHours = 1f;
    // What passing out costs (at most what the player has).
    public int passOutBill = 30;
    // Sleeping gives a breakfast: the next morning starts with at least this much food.
    public float breakfast = 50f;

    // Where the things from a saved game are put back (the top of each desk's collider is used):
    // the table where the game starts, and once the garage is owned its workbench and the shelf under it.
    public Collider storageDesk;
    public Collider garageStorageDesk;
    public Collider garageStorageShelf;

    // True while customers can ask for a wash.
    public bool TakingJobs => clock == null || clock.HourOfDay < closeHour;

    // A short note for the watch: tired, every car done, or near closing time (null otherwise).
    public string StatusLine
    {
        get
        {
            if (stats != null && stats.Tired)
                return "You're tired! Eat or drink something";
            if (clock == null)
                return null;
            float hour = clock.HourOfDay;
            if (hour >= closeHour)
                return "Closed! Finish your last car";
            if (AllCarsDone)
                return "Every car is washed! Sleep from the menu";
            if (hour >= closeHour - 1f)
                return "Closing at " + Mathf.FloorToInt(closeHour) + ":00";
            return null;
        }
    }

    // Every customer's car has been washed today and no job is going.
    public bool AllCarsDone
    {
        get
        {
            if (customers == null || customers.Length == 0)
                return false;
            foreach (NpcCustomer customer in customers)
                if (customer != null && (!customer.WashedToday || customer.IsBusy))
                    return false;
            return true;
        }
    }

    // The player can go to sleep now (no job is going).
    public bool CanSleep => !ending && !AnyJobGoing();

    GameClock clock;
    PlayerStats stats;
    NpcCustomer[] customers;
    Transform playerRig;
    Vector3 playerStartPosition;
    Quaternion playerStartRotation;
    int carsAtDayStart;
    bool ending;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void Start()
    {
        clock = GameClock.Instance;
        stats = FindAnyObjectByType<PlayerStats>();
        customers = FindObjectsByType<NpcCustomer>(FindObjectsInactive.Include);
        var origin = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin != null)
        {
            playerRig = origin.transform;
            playerStartPosition = playerRig.position;
            playerStartRotation = playerRig.rotation;
        }
        DayStarted();
    }

    void Update()
    {
        if (clock == null || ending || GameMenu.IsOpen)
            return;
        if (!Progression.Won && stats != null && Progression.ReachedFinalGoal(stats.money) && GameMenu.Instance != null)
        {
            Progression.Won = true;
            GameMenu.Instance.ShowWin(clock.Day, Progression.CarsWashed, stats.money);
            return;
        }
        float hour = clock.HourOfDay;
        if (hour < closeHour)
            return;
        // Closed: street cars that are already clean are paid for now (no more polishing).
        foreach (NpcCustomer customer in customers)
            if (customer != null)
                customer.ClosingTime();
        if (hour >= closeHour + lateHours || !AnyJobGoing())
            EndDay();
    }

    // Go to bed early (from the pause menu). Only when no job is going.
    public void SleepNow()
    {
        if (CanSleep)
            EndDay();
    }

    // Out of energy: the day ends right here. Clean cars are still paid for, the job going is lost,
    // and the doctor sends a bill.
    public void PassOut()
    {
        if (ending)
            return;
        foreach (NpcCustomer customer in customers)
            if (customer != null)
                customer.FinishForTheDay();
        int bill = stats != null ? Mathf.Min(stats.money, passOutBill) : 0;
        if (bill > 0)
            stats.TrySpend(bill);
        EndDay("You passed out!", "Out of energy! Eat and drink during the day."
                                  + (bill > 0 ? " Doctor: <color=#FF8A80>$" + bill + "</color>" : ""));
    }

    bool AnyJobGoing()
    {
        foreach (NpcCustomer customer in customers)
            if (customer != null && customer.IsBusy)
                return true;
        return false;
    }

    // Remembers where the day's numbers start from (cars washed, money in and out).
    public void DayStarted()
    {
        carsAtDayStart = Progression.CarsWashed;
        if (stats != null)
        {
            stats.EarnedToday = 0;
            stats.SpentToday = 0;
        }
        ending = false;
    }

    void EndDay(string title = null, string note = null)
    {
        // Cars that are clean are paid for as they are.
        foreach (NpcCustomer customer in customers)
            if (customer != null)
                customer.FinishForTheDay();
        ending = true;
        int cars = Progression.CarsWashed - carsAtDayStart;
        int earned = stats != null ? stats.EarnedToday : 0;
        int spent = stats != null ? stats.SpentToday : 0;
        int money = stats != null ? stats.money : 0;
        if (Sfx.Lib != null)
            Sfx.PlayAtPlayer(Sfx.Lib.jobAccepted, 0.8f);
        if (GameMenu.Instance != null)
            GameMenu.Instance.ShowDaySummary(clock.Day, cars, earned, spent, money, title, note);
        else
            StartNextDay();
    }

    // Sleep: the next morning starts, and the game is saved.
    public void StartNextDay()
    {
        if (clock != null)
            clock.SetTotalMinutes(clock.Day * 24f * 60f + openHour * 60f);
        if (stats != null)
        {
            stats.energy = 100f;
            stats.food = Mathf.Max(stats.food, breakfast);
        }
        foreach (NpcCustomer customer in customers)
            if (customer != null)
                customer.NewDay();
        if (GarageManager.Instance != null)
            GarageManager.Instance.ReleaseAll();
        GardenHose.HangAllUp();
        if (playerRig != null)
        {
            var body = playerRig.GetComponent<CharacterController>();
            if (body != null)
                body.enabled = false;
            playerRig.SetPositionAndRotation(playerStartPosition, playerStartRotation);
            if (body != null)
                body.enabled = true;
        }
        DayStarted();
        SaveGame.Save();
    }
}
