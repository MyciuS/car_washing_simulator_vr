using System.Collections.Generic;
using UnityEngine;

// Walks an NPC along a route (NpcRoute), around and around. It stays on the ground (sidewalks
// are a bit higher than the road) and waits when the player or another NPC is right in front of it,
// and walks around them if they stay there.
// Other scripts (NpcCustomer) can make it stand still, face something, or walk somewhere else.
// Put this on the NPC. Put the NPC on the "Ignore Raycast" layer, so it doesn't find itself
// when it looks for the ground.
public class NpcWalker : MonoBehaviour
{
    const float ArrivalDistance = 0.3f;
    const float ObstacleRadius = 0.24f;
    const float ObstacleLookAhead = 0.65f;

    public NpcRoute route;
    public float walkSpeed = 1.2f;
    // How fast the NPC turns, in degrees per second.
    public float turnSpeed = 300f;
    // The NPC waits if someone is closer than this in front of it (meters).
    public float personalSpace = 0.9f;

    // Every NPC, so they can keep their distance from each other.
    static readonly List<NpcWalker> allWalkers = new List<NpcWalker>();

    Transform playerHead;
    int nextPoint;
    int routeDirection = 1;
    float resumeRouteAt;
    bool standingStill;
    bool goingSomewhere;
    Vector3 destination;
    Vector3? faceTowards;
    Vector3? obstacleDetour;
    // The corners walked to since the way was last clear: not back to them (between two obstacles, each
    // one's nearest corner can lead back to the other one, and the NPC would walk to and fro for ever).
    readonly List<Vector3> previousDetours = new List<Vector3>();
    // How long someone has been in the way, and until when we are walking around them.
    float blockedTime;
    float goAroundUntil;

    // True once a GoTo walk has reached its destination.
    public bool HasArrived { get; private set; }
    public float MoveSpeed { get; private set; }
    public bool IsMoving => MoveSpeed > 0.01f;
    public float WalkAnimationSpeed => IsMoving ? Mathf.Clamp(walkSpeed / 1.2f, 0.72f, 1.25f) : 0f;
    public bool IsPausingOnRoute => !standingStill && !goingSomewhere && Time.time < resumeRouteAt;

    void OnEnable()
    {
        allWalkers.Add(this);
    }

    void OnDisable()
    {
        MoveSpeed = 0f;
        allWalkers.Remove(this);
    }

    void Start()
    {
        if (Camera.main != null)
            playerHead = Camera.main.transform;
        JoinRoute();
    }

    // Walk along the route again, starting from the closest point of it.
    public void FollowRoute()
    {
        standingStill = false;
        goingSomewhere = false;
        faceTowards = null;
        JoinRoute();
    }

    void JoinRoute()
    {
        resumeRouteAt = 0f;
        blockedTime = 0f;
        goAroundUntil = 0f;
        obstacleDetour = null;
        previousDetours.Clear();
        if (route != null && route.Count > 0)
            nextPoint = route.NextPointFrom(transform.position, transform.forward, out routeDirection);
    }

    // Walk straight to a place and stop there.
    public void GoTo(Vector3 place)
    {
        standingStill = false;
        goingSomewhere = true;
        HasArrived = false;
        destination = place;
        faceTowards = null;
        blockedTime = 0f;
        goAroundUntil = 0f;
        obstacleDetour = null;
        previousDetours.Clear();
    }

    // Stop walking and stand where it is.
    public void StandStill()
    {
        standingStill = true;
        MoveSpeed = 0f;
    }

    // While standing, turn to look at this point (null = don't turn).
    public void Face(Vector3? point)
    {
        faceTowards = point;
    }

    void Update()
    {
        MoveSpeed = 0f;
        if (standingStill || HasArrived && goingSomewhere)
        {
            if (faceTowards.HasValue)
                TurnTowards(faceTowards.Value - transform.position);
            return;
        }

        Vector3 target;
        if (goingSomewhere)
        {
            target = destination;
        }
        else
        {
            if (route == null || route.Count == 0 || Time.time < resumeRouteAt)
                return;
            target = route.GetPoint(nextPoint);
        }

        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;
        if (distance < ArrivalDistance)
        {
            if (goingSomewhere)
            {
                HasArrived = true;
                return;
            }
            AdvanceRoute();
            if (Time.time < resumeRouteAt) return;
            toTarget = route.GetPoint(nextPoint) - transform.position;
            toTarget.y = 0f;
        }

        // Someone has been in the way for a while: walk around them, a bit to the right.
        bool retracing = route != null && route.retrace && !goingSomewhere;
        float bypassAngle = retracing ? 35f : 70f;
        Vector3 heading = Time.time < goAroundUntil ? Quaternion.Euler(0f, bypassAngle, 0f) * toTarget : toTarget;
        heading = AvoidObstacles(heading);
        if (heading.sqrMagnitude < 0.0001f) return;
        TurnTowards(heading);

        bool blocked = SomeoneInTheWay(heading.normalized);
        if (blocked)
        {
            // Someone is standing where we want to stop: close enough.
            if (goingSomewhere && distance < 1.5f)
            {
                HasArrived = true;
                return;
            }
            blockedTime += Time.deltaTime;
            if (blockedTime > 1f)
            {
                goAroundUntil = Time.time + (retracing ? 0.7f : 1.2f);
                blockedTime = 0f;
            }
        }
        else
        {
            blockedTime = 0f;
        }

        // Keep a steady pace between turns and stop as soon as the route calls for a pause.
        float turnAngle = Vector3.Angle(transform.forward, heading);
        if (turnAngle < 25f && !blocked && Time.deltaTime > 0f)
        {
            Vector3 step = heading.normalized * Mathf.Min(walkSpeed * Time.deltaTime, heading.magnitude);
            transform.position = OnGround(transform.position + step);
            MoveSpeed = step.magnitude / Time.deltaTime;
        }
    }

    Vector3 AvoidObstacles(Vector3 toTarget)
    {
        Vector3 position = transform.position;
        if (obstacleDetour.HasValue)
        {
            Vector3 toDetour = obstacleDetour.Value - position;
            toDetour.y = 0f;
            if (toDetour.sqrMagnitude > 0.04f && !CastObstacle(toDetour, ObstacleLookAhead, out _))
                return toDetour;
            previousDetours.Add(obstacleDetour.Value);
            obstacleDetour = null;
        }

        if (!CastObstacle(toTarget, ObstacleLookAhead, out RaycastHit hit))
        {
            previousDetours.Clear();
            return toTarget;
        }

        // Use the nearest reachable corner, leaving enough room for the character's shoulders.
        // A corner the target can be seen from is much better: from the others, the same obstacle
        // (or the next one along a fence) is still in the way.
        Bounds bounds = hit.collider.bounds;
        bounds.Expand(2f * (ObstacleRadius + 0.23f));
        Vector3 target = position + toTarget;
        float best = float.PositiveInfinity;
        Vector3 routeAround = Vector3.zero;
        // (If the only way round is back to a corner we came from, take it after all.)
        for (int attempt = 0; attempt < 2 && float.IsPositiveInfinity(best); attempt++)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    position.y, (corner & 2) == 0 ? bounds.min.z : bounds.max.z);
                if (attempt == 0 && WalkedTo(point))
                    continue;
                Vector3 offset = point - position;
                float length = offset.magnitude;
                float cost = length + Vector3.Distance(point, target);
                if (length < 0.36f || length > 9f || cost >= best || CastObstacle(offset, length, out _))
                    continue;
                Vector3 onwards = target - point;
                // (Only the next few meters: further on, it would hit the player, other walkers or the target itself.)
                if (CastObstacleFrom(point, onwards, Mathf.Min(onwards.magnitude, 6f), out _))
                    cost += 10f;
                if (cost >= best)
                    continue;

                best = cost;
                routeAround = offset;
                obstacleDetour = point;
            }
        }
        if (previousDetours.Count > 8)
            previousDetours.RemoveAt(0);
        return routeAround;
    }

    bool WalkedTo(Vector3 point)
    {
        foreach (Vector3 corner in previousDetours)
        {
            if ((point - corner).sqrMagnitude < 0.36f)
                return true;
        }
        return false;
    }

    bool CastObstacle(Vector3 direction, float maximumDistance, out RaycastHit hit)
    {
        return CastObstacleFrom(transform.position, direction, maximumDistance, out hit);
    }

    bool CastObstacleFrom(Vector3 feet, Vector3 direction, float maximumDistance, out RaycastHit hit)
    {
        return Physics.CapsuleCast(feet + Vector3.up * 0.52f, feet + Vector3.up * 1.35f,
            ObstacleRadius, direction.normalized, out hit, Mathf.Min(maximumDistance, direction.magnitude),
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    void AdvanceRoute()
    {
        obstacleDetour = null;
        if (!route.retrace)
        {
            nextPoint = (nextPoint + 1) % route.Count;
            return;
        }

        if (route.Count < 2)
            return;

        int next = nextPoint + routeDirection;
        if (next < 0 || next >= route.Count)
        {
            routeDirection = -routeDirection;
            resumeRouteAt = Time.time + route.endpointPause;
            next = nextPoint + routeDirection;
        }
        nextPoint = next;
    }

    void TurnTowards(Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
            return;
        Quaternion wanted = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, wanted, turnSpeed * Time.deltaTime);
    }

    // Is the player or another NPC right in front of us?
    bool SomeoneInTheWay(Vector3 heading)
    {
        if (playerHead != null && IsInFront(playerHead.position, heading))
            return true;
        foreach (NpcWalker other in allWalkers)
        {
            if (other != this && IsInFront(other.transform.position, heading))
                return true;
        }
        return false;
    }

    bool IsInFront(Vector3 position, Vector3 heading)
    {
        Vector3 offset = position - transform.position;
        offset.y = 0f;
        return offset.magnitude < personalSpace && Vector3.Dot(offset.normalized, heading) > 0.5f;
    }

    // The same spot, moved up or down onto the ground (sidewalk, road, car wash floor...).
    Vector3 OnGround(Vector3 position)
    {
        if (Physics.Raycast(position + Vector3.up * 1f, Vector3.down, out RaycastHit hit, 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;
        return position;
    }
}
