using UnityEngine;

// The working day. The car wash is open from openHour to closeHour (game time, see GameClock).
// After closing, customers stop asking for washes. When the last job is finished (or at the latest
// lateHours after closing) the day ends: the menu shows a summary of the day, and sleeping starts
// the next morning: the player is back at the start, rested, every customer's car is dirty again,
// and the game is saved.
// Put this on the "Game Menu" object (next to GameMenu).
public class DayCycle : MonoBehaviour
{
    public static DayCycle Instance { get; private set; }

    public float openHour = 8f;
    public float closeHour = 20f;
    // A job still going at closing time can be finished, but at most this many hours after closing.
    public float lateHours = 1f;

    // Where things loaded from a saved game are laid out: rows along its right, the next row along its forward,
    // 25 cm apart (the first item stands on the spot).
    public Transform storageSpot;
    public int storageColumns = 6;
    public int storageRows = 2;
    // Once the player owns the garage, the things go on its workbench instead.
    public Transform garageStorageSpot;
    public int garageStorageColumns = 13;

    // True while customers can ask for a wash.
    public bool TakingJobs => clock == null || clock.HourOfDay < closeHour;

    // A short note for the watch near closing time (null the rest of the day).
    public string StatusLine
    {
        get
        {
            if (clock == null)
                return null;
            float hour = clock.HourOfDay;
            if (hour >= closeHour)
                return "Closed! Finish your last car";
            if (hour >= closeHour - 1f)
                return "Closing at " + Mathf.FloorToInt(closeHour) + ":00";
            return null;
        }
    }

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
        float hour = clock.HourOfDay;
        if (hour < closeHour)
            return;
        if (hour >= closeHour + lateHours || !AnyJobGoing())
            EndDay();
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

    void EndDay()
    {
        ending = true;
        int cars = Progression.CarsWashed - carsAtDayStart;
        int earned = stats != null ? stats.EarnedToday : 0;
        int spent = stats != null ? stats.SpentToday : 0;
        int money = stats != null ? stats.money : 0;
        if (Sfx.Lib != null)
            Sfx.PlayAtPlayer(Sfx.Lib.jobAccepted, 0.8f);
        if (GameMenu.Instance != null)
            GameMenu.Instance.ShowDaySummary(clock.Day, cars, earned, spent, money);
        else
            StartNextDay();
    }

    // Sleep: the next morning starts, and the game is saved.
    public void StartNextDay()
    {
        if (clock != null)
            clock.SetTotalMinutes(clock.Day * 24f * 60f + openHour * 60f);
        if (stats != null)
            stats.energy = 100f;
        foreach (NpcCustomer customer in customers)
            if (customer != null)
                customer.NewDay();
        if (GarageManager.Instance != null)
            GarageManager.Instance.ReleaseAll();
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
