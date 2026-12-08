using UnityEngine;
using UnityEngine.InputSystem;

// Holds the player's stats. Food goes down over time,
// and when food is empty, energy starts going down. Sleeping (DayCycle) gives energy back.
// Low on energy the player is tired and moves slower; at 0 they pass out and the day ends (DayCycle.PassOut).
// (Tiredness and passing out only happen in the main game, where there is a DayCycle.)
public class PlayerStats : MonoBehaviour
{
    public float energy = 100f;
    public float food = 100f;
    public int money = 0;

    // How much food is lost per game minute (see GameClock), so hunger follows the day, not real time.
    [UnityEngine.Serialization.FormerlySerializedAs("foodLossPerSecond")]
    public float foodLossPerGameMinute = 0.5f;

    // How much energy is lost per game minute when starving.
    [UnityEngine.Serialization.FormerlySerializedAs("starvingEnergyLossPerSecond")]
    public float starvingEnergyLossPerGameMinute = 1f;

    // Below this much energy the player is tired and moves at tiredSpeed (0.6 = 60% of normal speed).
    public float tiredBelow = 25f;
    public float tiredSpeed = 0.6f;

    public bool Tired => energy < tiredBelow;

    // The movement that gets slower when tired, with its normal speed.
    readonly System.Collections.Generic.Dictionary<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider, float> movers
        = new System.Collections.Generic.Dictionary<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider, float>();
    VRFallbackController keyboardMover;
    float keyboardSpeed;
    float speedNow = 1f;

    // Money earned and spent since the day started (for the end of day summary, see DayCycle).
    public int EarnedToday { get; set; }
    public int SpentToday { get; set; }

    [Header("Testing / recording")]
    // Press M on the keyboard (Game view focused) to get this much money. Not counted as earned today.
    public int cheatMoney = 100;
    InputAction cheatKey;

    void OnEnable()
    {
        cheatKey = new InputAction("Cheat Money", binding: "<Keyboard>/m");
        cheatKey.performed += _ => CheatMoney();
        cheatKey.Enable();
    }

    void OnDisable()
    {
        cheatKey?.Disable();
        cheatKey?.Dispose();
        cheatKey = null;
    }

    void CheatMoney()
    {
        money += cheatMoney;
        if (Sfx.Lib != null && Camera.main != null)
            Sfx.Play(Sfx.Lib.money, Camera.main.transform.position, 0.6f);
        Debug.Log("Cheat: +$" + cheatMoney + " (now $" + money + ")");
    }

    void Update()
    {
        // Game minutes that passed this frame (no game clock: 1 per second).
        float gameMinutes = Time.deltaTime * (GameClock.Instance != null ? GameClock.Instance.gameMinutesPerSecond : 1f);
        food -= foodLossPerGameMinute * gameMinutes;

        if (food <= 0f)
        {
            food = 0f;
            energy -= starvingEnergyLossPerGameMinute * gameMinutes;
        }

        if (energy < 0f)
        {
            energy = 0f;
        }

        if (DayCycle.Instance != null)
        {
            SetMoveSpeed(Tired ? tiredSpeed : 1f);
            if (energy <= 0f && !GameMenu.IsOpen)
                DayCycle.Instance.PassOut();
        }
    }

    // Moving speed as a share of normal (1 = normal).
    void SetMoveSpeed(float share)
    {
        if (Mathf.Approximately(share, speedNow))
            return;
        if (movers.Count == 0)
        {
            foreach (var mover in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement.ContinuousMoveProvider>(FindObjectsInactive.Include))
                movers[mover] = mover.moveSpeed;
            keyboardMover = FindAnyObjectByType<VRFallbackController>(FindObjectsInactive.Include);
            if (keyboardMover != null)
                keyboardSpeed = keyboardMover.moveSpeed;
        }
        speedNow = share;
        foreach (var pair in movers)
            if (pair.Key != null)
                pair.Key.moveSpeed = pair.Value * share;
        if (keyboardMover != null)
            keyboardMover.moveSpeed = keyboardSpeed * share;
    }

    // Call this to give the player money (for example after washing a car).
    public void AddMoney(int amount)
    {
        money += amount;
        EarnedToday += amount;
    }

    // Pays for something. Returns false (and takes nothing) if there isn't enough money.
    public bool TrySpend(int amount)
    {
        if (money < amount)
            return false;
        money -= amount;
        SpentToday += amount;
        return true;
    }

    // Call this when the player eats something.
    public void Eat(float amount)
    {
        food = Mathf.Min(food + amount, 100f);
    }

    // Call this when the player drinks coffee or an energy drink.
    public void AddEnergy(float amount)
    {
        energy = Mathf.Min(energy + amount, 100f);
    }
}
