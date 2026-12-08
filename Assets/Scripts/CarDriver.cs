using System;
using System.Collections.Generic;
using UnityEngine;

// Drives a car along a list of points (a smooth curve through them), forwards or backwards,
// speeding up at the start and slowing down at the end, with the engine sound.
// Used to bring a customer's car into the garage and back to its parking spot (GarageManager / NpcCustomer).
// The wheels (children named "...Wheel...", the front ones "Front...") roll with the distance driven, and
// the front wheels steer into the turns, like CarRoute.
// The car's front is its +Z. Put this on the car's root (NpcCustomer adds it when needed).
public class CarDriver : MonoBehaviour
{
    public float speed = 3.5f;          // meters per second at full speed
    public float reverseSpeed = 1.6f;
    // Measured from the wheel model when the car starts (this is only used if it has no wheels).
    public float wheelRadius = 0.31f;
    public float maxSteerAngle = 30f;
    // How fast the car can turn (degrees a second): it slows down for tight turns so it stays on its path.
    public float maxTurnRate = 80f;
    // A car can't turn on the spot: at most this many degrees per meter driven.
    public float maxTurnPerMeter = 45f;

    public bool IsDriving { get; private set; }

    readonly List<Vector3> path = new List<Vector3>();
    float travelled, length, currentSpeed;
    bool reverse;
    Quaternion? finalRotation;
    Action whenDone;
    AudioSource engine;
    readonly List<Transform> wheels = new List<Transform>();
    // The front wheels turn left and right on these (each wheel sits in its own steering pivot).
    readonly List<Transform> steering = new List<Transform>();
    float steerAngle;

    void Awake()
    {
        FindWheels();
        if (Sfx.Lib != null && Sfx.Lib.carEngine != null)
        {
            engine = Sfx.Loop(gameObject, Sfx.Lib.carEngine, 0f);
            engine.maxDistance = 35f;
        }
    }

    // The wheels are found by name. Each front wheel is put inside a steering pivot at its center,
    // so it can turn left and right while it rolls.
    void FindWheels()
    {
        foreach (Transform child in GetComponentsInChildren<Transform>())
        {
            if (child == transform || !child.name.Contains("Wheel") || child.GetComponent<MeshFilter>() == null)
                continue;
            wheels.Add(child);
            if (wheels.Count == 1)
                wheelRadius = child.GetComponent<MeshFilter>().sharedMesh.bounds.extents.y * child.lossyScale.y;
            if (!child.name.Contains("Front"))
                continue;
            Transform pivot = new GameObject(child.name + " Steering").transform;
            pivot.SetParent(child.parent, false);
            pivot.SetPositionAndRotation(child.position, transform.rotation);
            child.SetParent(pivot, true);
            steering.Add(pivot);
        }
    }

    // Drive through the points (the first one should be where the car is now).
    // backwards = reverse gear (the car faces the other way). endRotation = how it should stand at the end.
    public void Drive(List<Vector3> points, bool backwards, Quaternion? endRotation, Action done)
    {
        path.Clear();
        // Sample a smooth curve through the points (centripetal Catmull-Rom: it doesn't overshoot or loop
        // where short and long steps meet), every 0.25 m or so.
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 p1 = points[i], p2 = points[i + 1];
            Vector3 p0 = i > 0 ? points[i - 1] : 2f * p1 - p2;
            Vector3 p3 = i + 2 < points.Count ? points[i + 2] : 2f * p2 - p1;
            int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.25f));
            for (int k = 0; k < steps; k++)
                path.Add(CurvePoint(p0, p1, p2, p3, k / (float)steps));
        }
        path.Add(points[points.Count - 1]);
        length = 0f;
        for (int i = 1; i < path.Count; i++)
            length += Vector3.Distance(path[i - 1], path[i]);
        travelled = 0f;
        currentSpeed = 0f;
        reverse = backwards;
        finalRotation = endRotation;
        whenDone = done;
        IsDriving = true;
    }

    // The point a fraction t of the way from p1 to p2 on a centripetal Catmull-Rom curve.
    static Vector3 CurvePoint(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t0 = 0f;
        float t1 = t0 + Mathf.Max(0.01f, Mathf.Sqrt(Vector3.Distance(p0, p1)));
        float t2 = t1 + Mathf.Max(0.01f, Mathf.Sqrt(Vector3.Distance(p1, p2)));
        float t3 = t2 + Mathf.Max(0.01f, Mathf.Sqrt(Vector3.Distance(p2, p3)));
        float u = Mathf.Lerp(t1, t2, t);
        Vector3 a1 = (t1 - u) / (t1 - t0) * p0 + (u - t0) / (t1 - t0) * p1;
        Vector3 a2 = (t2 - u) / (t2 - t1) * p1 + (u - t1) / (t2 - t1) * p2;
        Vector3 a3 = (t3 - u) / (t3 - t2) * p2 + (u - t2) / (t3 - t2) * p3;
        Vector3 b1 = (t2 - u) / (t2 - t0) * a1 + (u - t0) / (t2 - t0) * a2;
        Vector3 b2 = (t3 - u) / (t3 - t1) * a2 + (u - t1) / (t3 - t1) * a3;
        return (t2 - u) / (t2 - t1) * b1 + (u - t1) / (t2 - t1) * b2;
    }

    // Stops where it is (without calling the "done" action).
    public void Stop()
    {
        IsDriving = false;
        whenDone = null;
    }

    void Update()
    {
        if (engine != null)
        {
            float wanted = IsDriving ? 0.35f : 0f;
            engine.volume = Mathf.MoveTowards(engine.volume, wanted, Time.deltaTime * 0.5f);
            engine.pitch = Mathf.MoveTowards(engine.pitch, IsDriving ? 1.05f : 0.8f, Time.deltaTime);
            if (engine.volume > 0.01f && !engine.isPlaying)
                engine.Play();
            else if (engine.volume <= 0.01f && engine.isPlaying)
                engine.Stop();
        }
        if (IsDriving)
            Step(Time.deltaTime);
    }

    // Moves the car on along its path by one frame (Update calls it; tests can call it too).
    public void Step(float deltaTime)
    {
        if (!IsDriving)
            return;

        float top = reverse ? reverseSpeed : speed;
        // Ease in for the first 2 m and out for the last 3 m, and slow down before tight turns.
        float ease = Mathf.Clamp01(Mathf.Min((travelled + 0.4f) / 2f, (length - travelled) / 3f + 0.15f));
        float wanted = Mathf.Min(top * ease, Mathf.Max(0.6f, maxTurnRate / Mathf.Max(1f, SharpestTurnAhead(3f))));
        currentSpeed = Mathf.MoveTowards(currentSpeed, wanted, 4f * deltaTime);
        if (wanted < currentSpeed && ease < 1f)
            currentSpeed = wanted;                              // stopping at the end: follow the ease exactly
        float before = travelled;
        travelled = Mathf.Min(length, travelled + Mathf.Max(currentSpeed, 0.05f) * deltaTime);
        RollWheels(travelled - before);

        Vector3 position, direction;
        PointAt(travelled, out position, out direction);
        transform.position = position;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(reverse ? -direction : direction, Vector3.up);
            // Over the last 1.5 m, settle into the wanted end rotation.
            if (finalRotation.HasValue && length - travelled < 1.5f)
                facing = Quaternion.Slerp(finalRotation.Value, facing, (length - travelled) / 1.5f);
            float moved = travelled - before;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing,
                Mathf.Min(2f * maxTurnRate * deltaTime, maxTurnPerMeter * moved));
        }

        Steer(deltaTime);

        if (travelled >= length - 0.001f)
        {
            steerAngle = 0f;
            SetSteering();
            if (finalRotation.HasValue)
                transform.rotation = finalRotation.Value;
            IsDriving = false;
            Action done = whenDone;
            whenDone = null;
            done?.Invoke();
        }
    }

    // The wheels roll forwards (or backwards in reverse) by the distance driven.
    void RollWheels(float distance)
    {
        float degrees = distance / wheelRadius * Mathf.Rad2Deg * (reverse ? -1f : 1f);
        foreach (Transform wheel in wheels)
            if (wheel != null)
                wheel.Rotate(Vector3.right, degrees, Space.Self);
    }

    // The sharpest turn (degrees per meter) on the next stretch of the path, so the car can slow down in time.
    float SharpestTurnAhead(float distance)
    {
        float sharpest = 0f;
        PointAt(travelled, out _, out Vector3 last);
        for (float d = 0.5f; d <= distance; d += 0.5f)
        {
            PointAt(Mathf.Min(length, travelled + d), out _, out Vector3 next);
            if (last.sqrMagnitude > 0.0001f && next.sqrMagnitude > 0.0001f)
                sharpest = Mathf.Max(sharpest, Vector3.Angle(last, next) / 0.5f);
            last = next;
        }
        return sharpest;
    }

    // The front wheels point where the car is turning: the way it will face 2 m further on.
    void Steer(float deltaTime)
    {
        PointAt(Mathf.Min(length, travelled + 2f), out _, out Vector3 ahead);
        float wanted = 0f;
        if (ahead.sqrMagnitude > 0.0001f)
        {
            Vector3 facing = reverse ? -ahead : ahead;
            wanted = Vector3.SignedAngle(transform.forward, facing, Vector3.up) * 1.5f;
            // Backing up, the front swings the other way.
            if (reverse)
                wanted = -wanted;
        }
        steerAngle = Mathf.MoveTowards(steerAngle, Mathf.Clamp(wanted, -maxSteerAngle, maxSteerAngle), 60f * deltaTime);
        SetSteering();
    }

    void SetSteering()
    {
        foreach (Transform pivot in steering)
            if (pivot != null)
                pivot.localRotation = Quaternion.Euler(0f, steerAngle, 0f);
    }

    void PointAt(float distance, out Vector3 position, out Vector3 direction)
    {
        float d = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            float seg = Vector3.Distance(path[i - 1], path[i]);
            if (d + seg >= distance || i == path.Count - 1)
            {
                float t = seg > 0f ? Mathf.Clamp01((distance - d) / seg) : 1f;
                position = Vector3.Lerp(path[i - 1], path[i], t);
                direction = path[i] - path[i - 1];
                direction.y = 0f;
                return;
            }
            d += seg;
        }
        position = path[path.Count - 1];
        direction = Vector3.zero;
    }
}
