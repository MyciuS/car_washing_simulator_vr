using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// An NPC who walks around town and owns a car that is parked somewhere (CarToWash).
// Walk up to them and look at them: they offer you money to wash their car. Press the talk
// button (A on the right controller, E on the keyboard) to say yes. They then walk to their car
// and wait next to it. Once the car is clean enough (and rinsed), they pay you straight away
// (as long as you are still near the car or them), and go back to their walk. Wash it quickly (within bonusTimeMinutes of game
// time) and they pay a bonus on top.
// Once the player owns the garage (GarageManager), the NPC drives the car into the garage instead, waits there,
// pays a bit more, and drives it back home afterwards (one car in the garage at a time).
// Once the car is clean the owner doesn't pay straight away: polish it (towel, Shine Wax) for a tip,
// or press the talk button to get paid now (a fully polished car is paid for by itself).
// Every day each customer is a bit different (see NewJob): how dirty the car is, and what kind of
// customer they are (in a hurry, picky, loves a shiny car). Later days pay more, but the cars are
// muddier more often and have to be cleaner.
// Put this on the NPC, next to NpcWalker.
[RequireComponent(typeof(NpcWalker))]
public class NpcCustomer : MonoBehaviour
{
    // The car this NPC owns.
    public CarToWash car;

    // How much the NPC pays for the wash, on day 1 for a normally dirty car (see NewJob).
    public int price = 40;

    // How clean the car has to be before the NPC pays on day 1 (0.85 = 85%).
    [Range(0f, 1f)]
    public float cleanEnough = 0.85f;

    [Header("Speed bonus")]
    // Wash the car within this many game minutes after saying yes and the NPC pays extra
    // (300 game minutes = 5 real minutes, see GameClock).
    public float bonusTimeMinutes = 300f;
    // The extra money, as a share of the price (0.5 = half the price on top).
    [Range(0f, 1f)]
    public float bonusShare = 0.5f;

    [Header("Shine tip")]
    // The most the owner tips for a polished car, as a share of the price (a car lover tips double).
    public float tipShare = 0.4f;
    // How much of the car has to be polished for the full tip (0.5 = half of it).
    public float fullShine = 0.6f;

    [Header("Harder days")]
    // Every day after the first: the price goes up by this share (up to double),
    public float pricePerDay = 0.1f;
    // and the car has to be this much cleaner (up to 92%). Really muddy cars get more common too.
    // (The time for the speed bonus stays the same, except for customers in a hurry.)
    public float cleanerPerDay = 0.01f;

    // Where the money goes. Found automatically if left empty.
    public PlayerStats playerStats;

    // The button that says yes. If it has no bindings, A on the right controller and E on the keyboard are used.
    public InputActionProperty talkButton;

    // The text above the NPC's head.
    public TextMeshPro speechBubble;

    // How close the player has to be to talk (meters).
    public float talkDistance = 2.5f;

    enum State { Walking, Offering, GoingToCar, DrivingToGarage, WaitingByCar, Clean, Paid, DrivingHome }

    // What kind of customer they are today.
    public enum Kind { Regular, InAHurry, Picky, CarLover }

    State state = State.Walking;
    NpcWalker walker;
    Transform playerHead;
    // After the player walks away from an offer, the NPC doesn't ask again until this time.
    float dontAskUntil;
    float paidTime;
    float nextCleanCheck;
    float cleanliness;
    bool carWashed;
    // When the player said yes, in game minutes.
    float jobStartMinutes;
    // This job is done in the player's garage: the car is driven there and back.
    bool useGarage;
    bool inGarage;
    Vector3 homePosition;
    Quaternion homeRotation;
    CarDriver driver;

    // Today's job (see NewJob).
    public Kind Today { get; private set; }
    // How dirty the car is today compared to usual (0.7 / 1 / 1.35).
    float dirtLevel = 1f;
    int jobPrice;
    float jobCleanEnough;
    float jobBonusMinutes;
    float jobBonusShare;
    // When the car was clean enough (game minutes; the bonus counts up to then), -1 = not yet.
    float cleanAtMinutes = -1f;
    float shine;
    // The talk button was pressed to accept the job; the same press must not also say "pay me now".
    float acceptedTime;

    // The car has been washed today (the owner won't ask again until tomorrow).
    public bool WashedToday => carWashed;

    void Awake()
    {
        walker = GetComponent<NpcWalker>();
        NewJob(1);
        if (talkButton.action != null && talkButton.action.bindings.Count == 0)
        {
            talkButton.action.AddBinding("<XRController>{RightHand}/primaryButton");
            talkButton.action.AddBinding("<Keyboard>/e");
        }
    }

    void OnEnable()
    {
        talkButton.action?.Enable();
    }

    void OnDisable()
    {
        talkButton.action?.Disable();
    }

    void Start()
    {
        if (Camera.main != null)
            playerHead = Camera.main.transform;
        if (playerStats == null)
            playerStats = FindAnyObjectByType<PlayerStats>();
        Say(null);
    }

    // True while this customer has a job going (the player said yes and it is not finished yet).
    public bool IsBusy => state != State.Walking && state != State.Offering && state != State.Paid;

    void Update()
    {
        if (playerHead == null || car == null || GameMenu.IsOpen)
            return;
        bool talkPressed = talkButton.action != null && talkButton.action.WasPressedThisFrame();

        switch (state)
        {
            case State.Walking:
                // Ask the player, if they come close, the car still needs a wash and they didn't just say no.
                // (After closing time, nobody asks: see DayCycle.)
                bool open = DayCycle.Instance == null || DayCycle.Instance.TakingJobs;
                if (open && !carWashed && Time.time >= dontAskUntil && PlayerIsClose())
                {
                    state = State.Offering;
                    walker.StandStill();
                    Say(OfferText());
                }
                break;

            case State.Offering:
                walker.Face(playerHead.position);
                if (talkPressed)
                {
                    state = State.GoingToCar;
                    jobStartMinutes = GameMinutes();
                    cleanAtMinutes = -1f;
                    acceptedTime = Time.time;
                    nextCleanCheck = 0f;
                    useGarage = GarageManager.Instance != null && GarageManager.Instance.TryReserve(this);
                    walker.GoTo(car.ownerWaitSpot.position);
                    if (useGarage)
                        Say("Great! I'll drive it to your garage.\nBe quick and I'll add $" + Bonus() + "!");
                    else
                        Say("Great! It's parked over there.\nI'll wait next to it.\nBe quick and I'll add $" + Bonus() + "!");
                    if (Sfx.Lib != null)
                        Sfx.Play(Sfx.Lib.jobAccepted, transform.position + Vector3.up * 1.6f, 0.8f);
                }
                else if (PlayerDistance() > talkDistance + 1.5f)
                {
                    // The player walked away: carry on, and don't ask again straight away.
                    state = State.Walking;
                    dontAskUntil = Time.time + 20f;
                    walker.FollowRoute();
                    Say(null);
                }
                break;

            case State.GoingToCar:
                UpdateCarLabel();
                // Washed already, before the owner even got there.
                if (!useGarage && CarIsClean() && PlayerIsNearby())
                {
                    BecameClean();
                    break;
                }
                if (walker.HasArrived)
                {
                    if (useGarage)
                    {
                        DriveToGarage();
                        break;
                    }
                    state = State.WaitingByCar;
                    walker.Face(car.transform.position);
                    Say(null);
                }
                break;

            case State.DrivingToGarage:
            case State.DrivingHome:
                break;

            case State.WaitingByCar:
                UpdateCarLabel();
                if (CarIsClean() && PlayerIsNearby())
                {
                    walker.Face(playerHead.position);
                    BecameClean();
                }
                else if (PlayerDistance() <= talkDistance + 1f)
                {
                    walker.Face(playerHead.position);
                    Say(Mathf.RoundToInt(cleanliness * 100f) + "% clean.\nI'd like it at least "
                        + Mathf.RoundToInt(jobCleanEnough * 100f) + "% clean,\nand rinsed, please.");
                }
                else
                {
                    walker.Face(car.transform.position);
                    Say(null);
                }
                break;

            case State.Clean:
                // Clean enough: polish it for a tip, or get paid now. A fully polished car pays by itself.
                UpdateCarLabel();
                if (walker.HasArrived || inGarage)
                    walker.Face(playerHead.position);
                bool payNow = talkPressed && Time.time > acceptedTime + 0.5f && PlayerIsNearby();
                if (payNow || shine >= fullShine)
                {
                    Pay();
                    break;
                }
                Say("Looks great!\n<size=70%>[A] Pay me now\nor polish it for a tip: $" + Tip() + " / $" + MaxTip() + "</size>");
                break;

            case State.Paid:
                // Say thanks for a moment, then go back to walking around.
                if (Time.time > paidTime + 4f)
                {
                    Say(null);
                    if (inGarage)
                    {
                        DriveHome();
                        break;
                    }
                    state = State.Walking;
                    walker.FollowRoute();
                }
                break;
        }
    }

    // The car is clean enough: the speed bonus is decided now, then the player may polish it for a tip.
    void BecameClean()
    {
        cleanAtMinutes = GameMinutes();
        state = State.Clean;
        nextCleanCheck = 0f;
        if (Sfx.Lib != null)
            Sfx.Play(Sfx.Lib.jobAccepted, transform.position + Vector3.up * 1.6f, 0.6f);
    }

    void Pay()
    {
        bool quick = BonusMinutesLeft() > 0f;
        int extra = inGarage ? GarageExtra() : 0;
        int tip = Tip();
        playerStats.AddMoney(jobPrice + (quick ? Bonus() : 0) + extra + tip);
        carWashed = true;
        car.HideLabel();
        state = State.Paid;
        paidTime = Time.time;
        Progression.CarWashed(inGarage);
        if (tip > 0)
            Progression.ShineTip();
        if (Sfx.Lib != null)
            Sfx.PlayAtPlayer(Sfx.Lib.money, 0.9f);
        string extras = (quick ? " + $" + Bonus() + " bonus" : "") + (extra > 0 ? " + $" + extra + " garage" : "")
                        + (tip > 0 ? " + $" + tip + " tip" : "");
        string thanks = tip >= MaxTip() ? "Wow, it's sparkling!" : quick ? "Wow, that was fast!" : "Looks brand new!";
        Say(thanks + "\nHere's $" + jobPrice + extras + ".\nThanks!");
    }

    // The day is over: a car that is already clean gets paid for (no more polishing).
    public void FinishForTheDay()
    {
        if (state == State.Clean)
            Pay();
    }

    // The tip for how much of the car is polished right now.
    int Tip()
    {
        return Mathf.RoundToInt(MaxTip() * Mathf.Clamp01(shine / fullShine));
    }

    int MaxTip()
    {
        return Mathf.RoundToInt(jobPrice * tipShare * (Today == Kind.CarLover ? 2f : 1f));
    }

    // Picks today's job: how dirty the car is, what kind of customer, and from that the price,
    // how clean they want it and the time for the speed bonus. Day 1 is always a plain job.
    void NewJob(int day)
    {
        int later = Mathf.Max(0, day - 1);
        Today = Kind.Regular;
        dirtLevel = 1f;
        if (day > 1)
        {
            float roll = Random.value;
            Today = roll < 0.4f ? Kind.Regular : roll < 0.6f ? Kind.InAHurry : roll < 0.8f ? Kind.Picky : Kind.CarLover;
            // Really muddy cars get more common, slightly dirty ones rarer.
            float filthy = Mathf.Min(0.5f, 0.1f + 0.05f * later);
            float light = Mathf.Max(0.1f, 0.35f - 0.05f * later);
            float dirt = Random.value;
            dirtLevel = dirt < filthy ? 1.35f : dirt < filthy + light ? 0.7f : 1f;
        }
        float pay = price * (1f + Mathf.Min(1f, pricePerDay * later));
        pay *= dirtLevel > 1.1f ? 1.3f : dirtLevel < 0.9f ? 0.85f : 1f;
        if (Today == Kind.Picky)
            pay *= 1.3f;
        jobPrice = Mathf.Max(5, Mathf.RoundToInt(pay / 5f) * 5);
        jobCleanEnough = Mathf.Min(Mathf.Max(cleanEnough, 0.92f), cleanEnough + cleanerPerDay * later);
        if (Today == Kind.Picky)
            jobCleanEnough = Mathf.Min(0.95f, jobCleanEnough + 0.05f);
        jobBonusMinutes = bonusTimeMinutes;
        jobBonusShare = bonusShare;
        // In a hurry: less time for the bonus (3 instead of 5 real minutes), but it is twice as big.
        if (Today == Kind.InAHurry)
        {
            jobBonusMinutes *= 0.6f;
            jobBonusShare = bonusShare * 2f;
        }
    }

    // What the NPC says when asking for a wash.
    string OfferText()
    {
        string text = "Hi! Could you wash my car?";
        if (dirtLevel > 1.1f)
            text += "\nIt's really muddy, sorry!";
        else if (dirtLevel < 0.9f)
            text += "\nIt's only a little dusty.";
        if (Today == Kind.InAHurry)
            text += "\nI'm in a hurry: be quick for $" + Bonus() + " extra!";
        else if (Today == Kind.Picky)
            text += "\nI'm picky: " + Mathf.RoundToInt(jobCleanEnough * 100f) + "% clean, please.";
        else if (Today == Kind.CarLover)
            text += "\nPolish it and I'll tip up to $" + MaxTip() + "!";
        return text + "\nI'll pay $" + jobPrice + ".\n<size=70%>[A] Sure!</size>";
    }

    // Extra money for a wash in the garage.
    int GarageExtra()
    {
        return GarageManager.Instance != null ? Mathf.RoundToInt(jobPrice * GarageManager.Instance.garageBonus) : 0;
    }

    // The NPC gets in and drives the car into the garage, then waits next to it there.
    void DriveToGarage()
    {
        GarageManager garage = GarageManager.Instance;
        homePosition = car.transform.position;
        homeRotation = car.transform.rotation;
        driver = car.GetComponent<CarDriver>();
        if (driver == null)
            driver = car.gameObject.AddComponent<CarDriver>();
        SetVisible(false);
        walker.enabled = false;
        state = State.DrivingToGarage;
        car.ShowLabel("Driving to your garage...");
        var route = garage.RouteIn(car.transform, out Quaternion parked);
        driver.Drive(route, false, parked, () =>
        {
            inGarage = true;
            Vector3 spot = garage.ownerSpot.position;
            transform.position = spot;
            SetVisible(true);
            walker.enabled = true;
            walker.GoTo(spot);
            walker.Face(car.transform.position);
            nextCleanCheck = 0f;
            state = State.WaitingByCar;
        });
    }

    // After paying: reverse out of the garage and drive back to the parking spot, then walk on.
    void DriveHome()
    {
        GarageManager garage = GarageManager.Instance;
        SetVisible(false);
        walker.enabled = false;
        state = State.DrivingHome;
        garage.RouteOut(homePosition, homeRotation, out var backwards, out var forwards);
        driver.Drive(backwards, true, null, () => driver.Drive(forwards, false, homeRotation, () =>
        {
            inGarage = false;
            useGarage = false;
            garage.Release(this);
            transform.position = car.ownerWaitSpot.position;
            SetVisible(true);
            walker.enabled = true;
            state = State.Walking;
            walker.FollowRoute();
        }));
    }

    // A new day starts: whatever happened, the car is back in its spot and dirty again,
    // and the owner walks around and asks for a wash again.
    public void NewDay()
    {
        if (driver != null)
            driver.Stop();
        // The car left its spot (on the way to, in, or coming back from the garage).
        if (inGarage || state == State.DrivingToGarage || state == State.DrivingHome)
            car.transform.SetPositionAndRotation(homePosition, homeRotation);
        if (GarageManager.Instance != null)
            GarageManager.Instance.Release(this);
        useGarage = false;
        inGarage = false;
        carWashed = false;
        dontAskUntil = 0f;
        cleanAtMinutes = -1f;
        shine = 0f;
        NewJob(GameClock.Instance != null ? GameClock.Instance.Day : 1);
        car.MakeDirtyAgain(dirtLevel);
        if (state != State.Walking)
            transform.position = car.ownerWaitSpot.position;
        SetVisible(true);
        walker.enabled = true;
        state = State.Walking;
        walker.FollowRoute();
        Say(null);
    }

    // Hides the NPC while it sits in the car (the speech bubble is handled by Say).
    void SetVisible(bool visible)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (speechBubble == null || r.gameObject != speechBubble.gameObject)
                r.enabled = visible;
    }

    // The extra money for a quick wash.
    int Bonus()
    {
        return Mathf.RoundToInt(jobPrice * jobBonusShare);
    }

    // Game minutes left to earn the bonus (0 or less = too late).
    float BonusMinutesLeft()
    {
        float until = cleanAtMinutes >= 0f ? cleanAtMinutes : GameMinutes();
        return jobBonusMinutes - (until - jobStartMinutes);
    }

    // The game time in minutes (see GameClock), or real seconds if there is no game clock.
    static float GameMinutes()
    {
        return GameClock.Instance != null ? GameClock.Instance.TotalMinutes : Time.time;
    }

    // Twice a second, check how clean the car is and show it above the car, with the time left for the bonus.
    void UpdateCarLabel()
    {
        if (Time.time < nextCleanCheck)
            return;
        nextCleanCheck = Time.time + 0.5f;
        cleanliness = car.GetCleanliness();
        float left = BonusMinutesLeft();
        string bonusLine = left > 0f
            ? (state == State.Clean
                ? "<color=#7CFC7C>Bonus +$" + Bonus() + " earned</color>"
                : "<color=#7CFC7C>Bonus +$" + Bonus() + ": " + GameClock.Duration(left) + " left</color>")
            : "<color=#BBBBBB>No bonus, too slow</color>";
        string garageLine = inGarage ? "\n<color=#7FD7FF>Garage +$" + GarageExtra() + "</color>" : "";
        if (state == State.Clean)
        {
            shine = car.GetShine();
            car.ShowLabel("<color=#7CFC7C>Clean!</color> $" + jobPrice + "\n" + bonusLine + garageLine
                          + "\n<color=#FFE082>Polished " + Mathf.RoundToInt(Mathf.Clamp01(shine / fullShine) * 100f)
                          + "%: tip $" + Tip() + "</color>\n<size=70%>[A] get paid</size>");
            return;
        }
        car.ShowLabel("Wash for $" + jobPrice + "\n" + bonusLine + garageLine + "\n" + Mathf.RoundToInt(cleanliness * 100f)
                      + "% / " + Mathf.RoundToInt(jobCleanEnough * 100f) + "% clean");
    }

    // The player is near, and the NPC is roughly in front of them (they are looking this way).
    bool PlayerIsClose()
    {
        Vector3 toNpc = transform.position - playerHead.position;
        toNpc.y = 0f;
        Vector3 looking = playerHead.forward;
        looking.y = 0f;
        return toNpc.magnitude <= talkDistance && Vector3.Dot(toNpc.normalized, looking.normalized) > 0.5f;
    }

    // Clean enough to pay, judged the same way as the label shows it ("85% clean" counts as 85%).
    bool CarIsClean()
    {
        return Mathf.RoundToInt(cleanliness * 100f) >= Mathf.RoundToInt(jobCleanEnough * 100f);
    }

    // The player is close to the owner or to the car (still standing at it after the last wipe).
    bool PlayerIsNearby()
    {
        Vector3 toCar = car.transform.position - playerHead.position;
        toCar.y = 0f;
        return PlayerDistance() <= talkDistance + 1f || toCar.magnitude <= 5f;
    }

    float PlayerDistance()
    {
        Vector3 offset = transform.position - playerHead.position;
        offset.y = 0f;
        return offset.magnitude;
    }

    // Shows text above the NPC's head (null hides it).
    void Say(string text)
    {
        if (speechBubble == null)
            return;
        speechBubble.gameObject.SetActive(text != null);
        if (text != null)
            speechBubble.text = text;
    }

    // The speech bubble always turns to face the player.
    void LateUpdate()
    {
        if (speechBubble != null && speechBubble.gameObject.activeSelf && playerHead != null)
            speechBubble.transform.rotation = Quaternion.LookRotation(speechBubble.transform.position - playerHead.position);
    }
}
