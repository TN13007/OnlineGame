using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Calculates a forward visibility polygon from physics raycasts and map corner samples.
/// It does not know about Player, Map ownership, configuration resources or rendering.
/// </summary>
public static class VisibilityPolygonCalculator
{
    private const float CornerAngleEpsilon = 0.0005f;
    private const float DuplicateAngleEpsilon = 0.0001f;
    private const float MinimumPointDistanceSquared = 0.0001f;

    /// <summary>
    /// Returns a world-space polygon whose first point is the observer and whose
    /// remaining points describe the visible boundary in increasing signed-angle order.
    /// The caller must invoke this method during a physics frame.
    /// </summary>
    public static Vector2[] Calculate(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facingDirection,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody)
    {
        if (!float.IsFinite(origin.X)
            || !float.IsFinite(origin.Y)
            || !float.IsFinite(facingDirection.X)
            || !float.IsFinite(facingDirection.Y)
            || !float.IsFinite(visionRadius)
            || visionRadius <= 0.0f
            || facingDirection.LengthSquared() < 0.0001f
            || collisionMask == 0
            || occluderVertices is null)
        {
            return Array.Empty<Vector2>();
        }

        Vector2 facing = facingDirection.Normalized();
        float fieldOfView = Mathf.Clamp(
            float.IsFinite(fieldOfViewDegrees) ? fieldOfViewDegrees : 180.0f,
            1.0f,
            360.0f) * Mathf.Pi / 180.0f;
        float halfFieldOfView = fieldOfView * 0.5f;
        int samples = Math.Clamp(rayCount, 8, 512);

        List<float> angleOffsets = new(samples + occluderVertices.Count * 3);
        for (int index = 0; index <= samples; index++)
        {
            float progress = (float)index / samples;
            angleOffsets.Add(Mathf.Lerp(-halfFieldOfView, halfFieldOfView, progress));
        }

        float radiusSquared = visionRadius * visionRadius;
        foreach (Vector2 vertex in occluderVertices)
        {
            Vector2 toVertex = vertex - origin;
            float distanceSquared = toVertex.LengthSquared();
            if (distanceSquared < MinimumPointDistanceSquared || distanceSquared > radiusSquared)
            {
                continue;
            }

            float angle = GetSignedAngle(facing, toVertex);
            if (Mathf.Abs(angle) > halfFieldOfView + CornerAngleEpsilon)
            {
                continue;
            }

            // A center ray plus two tiny angular offsets catches both sides of a sharp corner.
            angleOffsets.Add(Mathf.Clamp(angle - CornerAngleEpsilon, -halfFieldOfView, halfFieldOfView));
            angleOffsets.Add(Mathf.Clamp(angle, -halfFieldOfView, halfFieldOfView));
            angleOffsets.Add(Mathf.Clamp(angle + CornerAngleEpsilon, -halfFieldOfView, halfFieldOfView));
        }

        angleOffsets.Sort();

        List<float> uniqueAngles = new(angleOffsets.Count);
        foreach (float angle in angleOffsets)
        {
            if (uniqueAngles.Count == 0
                || Mathf.Abs(angle - uniqueAngles[^1]) > DuplicateAngleEpsilon)
            {
                uniqueAngles.Add(angle);
            }
        }

        Godot.Collections.Array<Rid> exclusions = new();
        if (excludedBody is not null && GodotObject.IsInstanceValid(excludedBody))
        {
            exclusions.Add(excludedBody.GetRid());
        }

        List<Vector2> polygon = new(uniqueAngles.Count + 1) { origin };

        // Reuse one native query object for all rays in this frame. Physics ray queries are
        // Godot RefCounted objects; a per-ray allocation creates many wrappers each frame.
        using PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
            origin,
            origin,
            collisionMask,
            exclusions);
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;

        foreach (float angle in uniqueAngles)
        {
            Vector2 direction = facing.Rotated(angle).Normalized();
            Vector2 target = origin + direction * visionRadius;
            query.From = origin;
            query.To = target;

            Godot.Collections.Dictionary hit = spaceState.IntersectRay(query);
            Vector2 endpoint = hit.Count > 0
                ? hit["position"].AsVector2()
                : target;

            if (polygon[^1].DistanceSquaredTo(endpoint) > MinimumPointDistanceSquared)
            {
                polygon.Add(endpoint);
            }
        }

        return polygon.ToArray();
    }


    /// <summary>
    /// Tests a target bounds circle against the same sampled visibility polygon used by
    /// the original Host policy. A clear center ray is a definitive visible result; when
    /// blocked, only the polygon boundary inside the circle's angular sector is raycast.
    /// </summary>
    public static bool IsWorldCircleVisible(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facingDirection,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        Vector2 circleCenter,
        float circleRadius)
    {
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y)
            || !float.IsFinite(circleCenter.X) || !float.IsFinite(circleCenter.Y)
            || !float.IsFinite(facingDirection.X) || !float.IsFinite(facingDirection.Y)
            || !float.IsFinite(circleRadius) || circleRadius < 0.0f
            || !float.IsFinite(visionRadius) || visionRadius <= 0.0f
            || facingDirection.LengthSquared() < 0.0001f
            || collisionMask == 0
            || occluderVertices is null)
        {
            return false;
        }

        Vector2 toCenter = circleCenter - origin;
        float distanceSquared = toCenter.LengthSquared();
        float distance = Mathf.Sqrt(distanceSquared);
        if (distance > visionRadius + circleRadius)
        {
            return false;
        }

        Vector2 facing = facingDirection.Normalized();
        float fieldOfView = Mathf.Clamp(
            float.IsFinite(fieldOfViewDegrees) ? fieldOfViewDegrees : 180.0f,
            1.0f,
            360.0f) * Mathf.Pi / 180.0f;
        float halfFieldOfView = fieldOfView * 0.5f;
        float middleOffset = distanceSquared <= MinimumPointDistanceSquared
            ? 0.0f
            : GetSignedAngle(facing, toCenter);
        float angularSpan = distance <= circleRadius || distance <= 0.0001f
            ? Mathf.Pi
            : Mathf.Asin(Mathf.Clamp(circleRadius / distance, 0.0f, 1.0f));

        if (Mathf.Abs(middleOffset) > halfFieldOfView + angularSpan)
        {
            return false;
        }

        // If the circle contains the origin, or crosses the FOV seam, use the reference
        // polygon. These uncommon cases avoid changing wraparound/tangent behavior.
        float minimumOffset = middleOffset - angularSpan;
        float maximumOffset = middleOffset + angularSpan;
        if (circleRadius <= 0.0f
            || distance <= circleRadius
            || angularSpan >= Mathf.Pi * 0.5f
            || minimumOffset < -halfFieldOfView
            || maximumOffset > halfFieldOfView)
        {
            return IntersectsFullPolygon(
                spaceState, origin, facing, visionRadius, fieldOfViewDegrees,
                rayCount, collisionMask, occluderVertices, excludedBody,
                circleCenter, circleRadius);
        }

        bool centerInsideView = distance <= visionRadius
            && Mathf.Abs(middleOffset) <= halfFieldOfView;
        int samples = Math.Clamp(rayCount, 8, 512);
        float samplePosition = (middleOffset + halfFieldOfView)
            / (halfFieldOfView * 2.0f) * samples;
        float nearestSample = Mathf.Round(samplePosition);
        bool matchesOriginalBaseRay = nearestSample >= 0.0f
            && nearestSample <= samples
            && Mathf.Abs(samplePosition - nearestSample) <= 0.0001f;

        // A clear center ray is a safe shortcut only when it is one of the original
        // polygon's sampled rays. Between samples, the old polygon's chord can still
        // hide a geometrically clear point (for example, through a very narrow gap).
        if (centerInsideView
            && matchesOriginalBaseRay
            && !IsRayBlocked(spaceState, origin, circleCenter, collisionMask, excludedBody))
        {
            return true;
        }

        Vector2[] sectorPolygon = CalculateSector(
            spaceState,
            origin,
            facing,
            visionRadius,
            halfFieldOfView,
            rayCount,
            collisionMask,
            occluderVertices,
            excludedBody,
            minimumOffset,
            maximumOffset);

        if (sectorPolygon.Length < 3)
        {
            return IntersectsFullPolygon(
                spaceState, origin, facing, visionRadius, fieldOfViewDegrees,
                rayCount, collisionMask, occluderVertices, excludedBody,
                circleCenter, circleRadius);
        }

        return new VisionFrame(origin, facing, sectorPolygon)
            .IntersectsWorldCircle(circleCenter, circleRadius);
    }

    private static bool IntersectsFullPolygon(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facing,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        Vector2 circleCenter,
        float circleRadius)
    {
        Vector2[] polygon = Calculate(
            spaceState, origin, facing, visionRadius, fieldOfViewDegrees,
            rayCount, collisionMask, occluderVertices, excludedBody);
        return polygon.Length >= 3
            && new VisionFrame(origin, facing, polygon)
                .IntersectsWorldCircle(circleCenter, circleRadius);
    }

    private static bool IsRayBlocked(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 target,
        uint collisionMask,
        CollisionObject2D? excludedBody)
    {
        Godot.Collections.Array<Rid> exclusions = new();
        if (excludedBody is not null && GodotObject.IsInstanceValid(excludedBody))
        {
            exclusions.Add(excludedBody.GetRid());
        }

        using PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
            origin, target, collisionMask, exclusions);
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;
        return spaceState.IntersectRay(query).Count > 0;
    }

    private static Vector2[] CalculateSector(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facing,
        float visionRadius,
        float halfFieldOfView,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        float minimumOffset,
        float maximumOffset)
    {
        int samples = Math.Clamp(rayCount, 8, 512);
        List<float> angleOffsets = new(samples + occluderVertices.Count * 3);
        for (int index = 0; index <= samples; index++)
        {
            float progress = (float)index / samples;
            angleOffsets.Add(Mathf.Lerp(-halfFieldOfView, halfFieldOfView, progress));
        }

        float radiusSquared = visionRadius * visionRadius;
        foreach (Vector2 vertex in occluderVertices)
        {
            Vector2 toVertex = vertex - origin;
            float distanceSquared = toVertex.LengthSquared();
            if (distanceSquared < MinimumPointDistanceSquared || distanceSquared > radiusSquared)
            {
                continue;
            }

            float angle = GetSignedAngle(facing, toVertex);
            if (Mathf.Abs(angle) > halfFieldOfView + CornerAngleEpsilon)
            {
                continue;
            }

            angleOffsets.Add(Mathf.Clamp(angle - CornerAngleEpsilon, -halfFieldOfView, halfFieldOfView));
            angleOffsets.Add(Mathf.Clamp(angle, -halfFieldOfView, halfFieldOfView));
            angleOffsets.Add(Mathf.Clamp(angle + CornerAngleEpsilon, -halfFieldOfView, halfFieldOfView));
        }

        angleOffsets.Sort();
        List<float> uniqueAngles = new(angleOffsets.Count);
        foreach (float angle in angleOffsets)
        {
            if (uniqueAngles.Count == 0
                || Mathf.Abs(angle - uniqueAngles[^1]) > DuplicateAngleEpsilon)
            {
                uniqueAngles.Add(angle);
            }
        }

        int firstInside = 0;
        while (firstInside < uniqueAngles.Count && uniqueAngles[firstInside] < minimumOffset)
        {
            firstInside++;
        }

        int firstAfter = firstInside;
        while (firstAfter < uniqueAngles.Count && uniqueAngles[firstAfter] <= maximumOffset)
        {
            firstAfter++;
        }

        int startIndex = Math.Max(0, firstInside - 1);
        int endIndex = Math.Min(uniqueAngles.Count - 1, firstAfter);
        if (uniqueAngles.Count < 2 || startIndex >= endIndex)
        {
            return Array.Empty<Vector2>();
        }

        Godot.Collections.Array<Rid> exclusions = new();
        if (excludedBody is not null && GodotObject.IsInstanceValid(excludedBody))
        {
            exclusions.Add(excludedBody.GetRid());
        }

        List<Vector2> polygon = new(endIndex - startIndex + 2) { origin };
        using PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
            origin, origin, collisionMask, exclusions);
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;

        for (int index = startIndex; index <= endIndex; index++)
        {
            Vector2 direction = facing.Rotated(uniqueAngles[index]).Normalized();
            Vector2 target = origin + direction * visionRadius;
            query.From = origin;
            query.To = target;
            Godot.Collections.Dictionary hit = spaceState.IntersectRay(query);
            Vector2 endpoint = hit.Count > 0 ? hit["position"].AsVector2() : target;
            if (polygon[^1].DistanceSquaredTo(endpoint) > MinimumPointDistanceSquared)
            {
                polygon.Add(endpoint);
            }
        }

        // The extra ray on each side preserves the exact original polygon edge crossing
        // the target-sector boundary. Clip those edges instead of approximating them.
        List<Vector2> clipped = ClipAgainstAngularBoundary(
            polygon, origin, facing.Rotated(minimumOffset), keepCounterClockwise: true);
        clipped = ClipAgainstAngularBoundary(
            clipped, origin, facing.Rotated(maximumOffset), keepCounterClockwise: false);

        return clipped.Count >= 3 ? clipped.ToArray() : Array.Empty<Vector2>();
    }

    private static List<Vector2> ClipAgainstAngularBoundary(
        IReadOnlyList<Vector2> polygon,
        Vector2 origin,
        Vector2 boundaryDirection,
        bool keepCounterClockwise)
    {
        List<Vector2> clipped = new(polygon.Count + 2);
        if (polygon.Count == 0)
        {
            return clipped;
        }

        Vector2 previous = polygon[^1];
        float previousDistance = boundaryDirection.Cross(previous - origin);
        bool previousInside = keepCounterClockwise
            ? previousDistance >= -IntersectionTolerance
            : previousDistance <= IntersectionTolerance;

        foreach (Vector2 current in polygon)
        {
            float currentDistance = boundaryDirection.Cross(current - origin);
            bool currentInside = keepCounterClockwise
                ? currentDistance >= -IntersectionTolerance
                : currentDistance <= IntersectionTolerance;

            if (currentInside != previousInside)
            {
                float denominator = previousDistance - currentDistance;
                if (Mathf.Abs(denominator) > 0.000001f)
                {
                    float ratio = Mathf.Clamp(previousDistance / denominator, 0.0f, 1.0f);
                    clipped.Add(previous.Lerp(current, ratio));
                }
            }

            if (currentInside)
            {
                clipped.Add(current);
            }

            previous = current;
            previousDistance = currentDistance;
            previousInside = currentInside;
        }

        return clipped;
    }

    private const float IntersectionTolerance = 0.00001f;

    /// <summary>
    /// Returns the signed angle in radians from one direction to another.
    /// </summary>
    public static float GetSignedAngle(Vector2 fromDirection, Vector2 toDirection)
    {
        Vector2 from = fromDirection.Normalized();
        Vector2 to = toDirection.Normalized();
        return Mathf.Atan2(from.Cross(to), from.Dot(to));
    }
}
