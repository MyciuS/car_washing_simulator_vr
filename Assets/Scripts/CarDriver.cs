using System;
using System.Collections.Generic;
using UnityEngine;

// Drives a car along a list of points (a smooth curve through them), forwards or backwards,
// speeding up at the start and slowing down at the end, with the engine sound.
// Used to bring a customer's car into the garage and back to its parking spot (GarageManager / NpcCustomer).
// The car's front is its +Z. Put this on the car's root (NpcCustomer adds it when needed).
public class CarDriver : MonoBehaviour
{
    public float speed = 3.5f;          // meters per second at full speed
    public float reverseSpeed = 1.6f;

    public bool IsDriving { get; private set; }

    readonly List<Vector3> path = new List<Vector3>();
    float travelled, length;
    bool reverse;
    Quaternion? finalRotation;
    Action whenDone;
    AudioSource engine;

    void Awake()
    {
        if (Sfx.Lib != null && Sfx.Lib.carEngine != null)
        {
            engine = Sfx.Loop(gameObject, Sfx.Lib.carEngine, 0f);
            engine.maxDistance = 35f;
        }
    }

    // Drive through the points (the first one should be where the car is now).
    // backwards = reverse gear (the car faces the other way). endRotation = how it should stand at the end.
    public void Drive(List<Vector3> points, bool backwards, Quaternion? endRotation, Action done)
    {
        path.Clear();
        // Sample a smooth curve through the points (Catmull-Rom), every 0.25 m or so.
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 p0 = points[Mathf.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Mathf.Min(points.Count - 1, i + 2)];
            int steps = Mathf.Max(2, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.25f));
            for (int k = 0; k < steps; k++)
            {
                float t = k / (float)steps;
                float t2 = t * t, t3 = t2 * t;
                path.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
            }
        }
        path.Add(points[points.Count - 1]);
        length = 0f;
        for (int i = 1; i < path.Count; i++)
            length += Vector3.Distance(path[i - 1], path[i]);
        travelled = 0f;
        reverse = backwards;
        finalRotation = endRotation;
        whenDone = done;
        IsDriving = true;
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
        if (!IsDriving)
            return;

        float top = reverse ? reverseSpeed : speed;
        // Ease in for the first 2 m and out for the last 3 m.
        float ease = Mathf.Clamp01(Mathf.Min((travelled + 0.4f) / 2f, (length - travelled) / 3f + 0.15f));
        travelled = Mathf.Min(length, travelled + top * ease * Time.deltaTime);

        Vector3 position, direction;
        PointAt(travelled, out position, out direction);
        transform.position = position;
        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(reverse ? -direction : direction, Vector3.up);
            // Over the last 1.5 m, settle into the wanted end rotation.
            if (finalRotation.HasValue && length - travelled < 1.5f)
                facing = Quaternion.Slerp(finalRotation.Value, facing, (length - travelled) / 1.5f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 120f * Time.deltaTime);
        }

        if (travelled >= length - 0.001f)
        {
            if (finalRotation.HasValue)
                transform.rotation = finalRotation.Value;
            IsDriving = false;
            Action done = whenDone;
            whenDone = null;
            done?.Invoke();
        }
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
