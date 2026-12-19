using UnityEngine;

/// <summary>Shared target, height and obstruction rules for melee attacks.</summary>
internal readonly struct MeleeHitQuery
{
    private const float AimDistance = 100f;
    private readonly Transform owner;
    private readonly float groundY;
    private readonly float strikeY;
    private readonly float floorTolerance;

    internal int TargetLayers { get; }
    internal int ObstacleLayers { get; }
    private float HalfHeight { get; }

    internal MeleeHitQuery(PlayerMeleeCombat combat, float groundY)
    {
        owner = combat.transform;
        this.groundY = groundY;
        strikeY = groundY + combat.hitHeight;
        floorTolerance = Mathf.Max(0f, combat.verticalTolerance);
        HalfHeight = Mathf.Max(0.05f, combat.hitVerticalReach);
        TargetLayers = combat.targetLayers;
        ObstacleLayers = combat.obstacleLayers;
    }

    internal EnemyHealth GetTarget(Collider collider)
    {
        if (collider == null || !collider.enabled || collider.transform.IsChildOf(owner)
            || !Includes(TargetLayers, collider))
            return null;

        var target = collider.GetComponentInParent<EnemyHealth>();
        return target != null && !target.IsDead
            && Mathf.Abs(target.transform.position.y - groundY) <= floorTolerance ? target : null;
    }

    internal bool IsObstacle(Collider collider)
    {
        return collider != null && !collider.isTrigger && !collider.transform.IsChildOf(owner)
            && Includes(ObstacleLayers, collider) && collider.GetComponentInParent<EnemyHealth>() == null;
    }

    internal bool IsBlocked(Vector3 origin, Vector3 point)
    {
        Vector3 direction = point - origin;
        foreach (var hit in Physics.RaycastAll(origin, direction.normalized, direction.magnitude,
                     ObstacleLayers, QueryTriggerInteraction.Ignore))
        {
            if (IsObstacle(hit.collider)) return true;
        }
        return false;
    }

    internal Collider[] OverlapSwing(Vector3 center, float radius)
    {
        if (radius <= 0f) return System.Array.Empty<Collider>();
        center.y = strikeY;
        return Physics.OverlapBox(center, new Vector3(radius, HalfHeight, radius),
            Quaternion.identity, TargetLayers, QueryTriggerInteraction.Collide);
    }

    internal Vector3 BladeCapsuleAxis(float radius)
        => Vector3.up * Mathf.Max(0f, HalfHeight - radius);

    internal bool TryAimAtBody(Ray ray, out Vector3 point)
    {
        point = default;
        RaycastHit body = default;
        EnemyHealth target = null;
        float obstacleDistance = AimDistance;
        foreach (var hit in Physics.RaycastAll(ray, AimDistance, TargetLayers | ObstacleLayers,
                     QueryTriggerInteraction.Collide))
        {
            if (IsObstacle(hit.collider))
            {
                obstacleDistance = Mathf.Min(obstacleDistance, hit.distance);
                continue;
            }
            if (target != null && hit.distance >= body.distance) continue;
            var candidate = GetTarget(hit.collider);
            if (candidate == null) continue;
            body = hit;
            target = candidate;
        }

        if (target == null || body.distance >= obstacleDistance) return false;
        if (TryProjectToBody(body.collider, body.point, out point)) return true;

        // A high head or limb may sit outside the strike band. Look for a hittable
        // part of that same actor under the pointer before falling back to the ground.
        float nearest = float.PositiveInfinity;
        Vector3 projectedPointer = body.point;
        projectedPointer.y = groundY;
        foreach (var collider in target.GetComponentsInChildren<Collider>())
        {
            if (GetTarget(collider) != target || !TryProjectToBody(collider, body.point, out var candidate))
                continue;
            float distance = (candidate - projectedPointer).sqrMagnitude;
            if (distance >= nearest) continue;
            nearest = distance;
            point = candidate;
        }
        return nearest < float.PositiveInfinity;
    }

    private bool TryProjectToBody(Collider collider, Vector3 pointer, out Vector3 point)
    {
        point = default;
        Bounds bounds = collider.bounds;
        float minY = Mathf.Max(bounds.min.y, strikeY - HalfHeight);
        float maxY = Mathf.Min(bounds.max.y, strikeY + HalfHeight);
        if (minY > maxY) return false;

        pointer.y = Mathf.Clamp(strikeY, minY, maxY);
        Vector3 contact = collider.ClosestPoint(pointer);
        if (contact.y < minY - 0.001f || contact.y > maxY + 0.001f) return false;
        point = new Vector3(contact.x, groundY, contact.z);
        return true;
    }

    private static bool Includes(int mask, Collider collider) => (mask & (1 << collider.gameObject.layer)) != 0;
}
