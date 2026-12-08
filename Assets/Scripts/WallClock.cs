using UnityEngine;

// A clock on the wall that shows the game time (see GameClock), or the real time if there is no game clock.
// The hands turn around their local Z axis (the clock's face looks along +Z), and point up at 12:00.
// Put this on the clock and drag its two hands in.
public class WallClock : MonoBehaviour
{
    public Transform hourHand;
    public Transform minuteHand;

    void Update()
    {
        float minutes = GameClock.Instance != null
            ? GameClock.Instance.TotalMinutes % (24f * 60f)
            : (float)System.DateTime.Now.TimeOfDay.TotalMinutes;
        // Clockwise as seen from the front: a positive turn around +Z (Unity is left-handed).
        if (hourHand != null)
            hourHand.localRotation = Quaternion.Euler(0f, 0f, (minutes / 60f % 12f) * 30f);
        if (minuteHand != null)
            minuteHand.localRotation = Quaternion.Euler(0f, 0f, (minutes % 60f) * 6f);
    }
}
