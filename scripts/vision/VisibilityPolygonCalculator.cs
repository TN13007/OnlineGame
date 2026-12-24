using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Reusable temporary storage for synchronous visibility calculations.
/// One instance belongs to a single Vision pipeline and must not be shared by overlapping calls.
/// The returned polygon is still copied to a new array so published VisionFrames remain immutable.
/// </summary>
internal sealed class VisibilityPolygonScratch
{
    internal List<float> AngleOffsets { get; } = new();
    internal List<float> UniqueAngles { get; } = new();
    internal List<Vector2> Polygon { get; } = new();
}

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
        return Calculate(
            spaceState,
            origin,
            facingDirection,
            visionRadius,
            fieldOfViewDegrees,
            rayCount,
            collisionMask,
            occluderVertices,
            excludedBody,
            out _);
    }

    /// <summary>
    /// Executes the original allocating calculation path while exposing the number of
    /// actual physics ray queries for the in-repository A/B performance benchmark.
    /// </summary>
    internal static Vector2[] Calculate(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facingDirection,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        out int rayQueryCount)
    {
        return CalculateCore(
            spaceState,
            origin,
            facingDirection,
            visionRadius,
            fieldOfViewDegrees,
            rayCount,
            collisionMask,
            occluderVertices,
            excludedBody,
            scratch: null,
            out rayQueryCount);
    }

    /// <summary>
    /// Executes the same calculation using caller-owned temporary lists.
    /// The output array remains independently owned by the returned VisionFrame.
    /// </summary>
    internal static Vector2[] Calculate(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facingDirection,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        VisibilityPolygonScratch scratch,
        out int rayQueryCount)
    {
        if (scratch is null)
        {
            throw new ArgumentNullException(nameof(scratch));
        }

        return CalculateCore(
            spaceState,
            origin,
            facingDirection,
            visionRadius,
            fieldOfViewDegrees,
            rayCount,
            collisionMask,
            occluderVertices,
            excludedBody,
            scratch,
            out rayQueryCount);
    }

    private static Vector2[] CalculateCore(
        PhysicsDirectSpaceState2D spaceState,
        Vector2 origin,
        Vector2 facingDirection,
        float visionRadius,
        float fieldOfViewDegrees,
        int rayCount,
        uint collisionMask,
        IReadOnlyList<Vector2> occluderVertices,
        CollisionObject2D? excludedBody,
        VisibilityPolygonScratch? scratch,
        out int rayQueryCount)
    {
        rayQueryCount = 0;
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

        List<float> angleOffsets = scratch?.AngleOffsets
            ?? new List<float>(samples + occluderVertices.Count * 3);
        angleOffsets.Clear();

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

        List<float> uniqueAngles = scratch?.UniqueAngles
            ?? new List<float>(angleOffsets.Count);
        uniqueAngles.Clear();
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

        List<Vector2> polygon = scratch?.Polygon
            ?? new List<Vector2>(uniqueAngles.Count + 1);
        polygon.Clear();
        polygon.Add(origin);

        // Reuse one native query object for all rays in this calculation. Physics ray queries are
        // Godot RefCounted objects; a per-ray allocation creates many wrappers each frame.
        using PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
            origin,
            origin,
            collisionMask,
            exclusions);
        query.CollideWithAreas = false;
        query.CollideWithBodies = true;

        rayQueryCount = uniqueAngles.Count;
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

        // Do not return the reusable scratch list: callers retain this polygon in VisionFrame.
        return polygon.ToArray();
    }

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
