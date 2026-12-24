using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Builds a forward visibility polygon from physics raycasts and obstacle vertices.
/// The caller must invoke Calculate during the physics frame.
/// </summary>
public static class VisibilityPolygonCalculator
{
    private const float CornerAngleEpsilon = 0.0005f;
    private const float DuplicateAngleEpsilon = 0.0001f;
    private const float MinimumPointDistanceSquared = 0.0001f;

    /// <summary>
    /// Collects world-space corner points from physics bodies beneath the supplied map root.
    /// Rectangle and convex-polygon shapes contribute corner samples.
    /// </summary>
    public static List<Vector2> CollectOccluderVertices(Node mapRoot)
    {
        List<Vector2> vertices = new();
        CollectOccluderVerticesRecursive(mapRoot, vertices);
        return vertices;
    }

    /// <summary>
    /// Returns a polygon whose first point is the observer and whose remaining
    /// points describe the visible boundary in increasing signed-angle order.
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
        if (visionRadius <= 0.0f || facingDirection.LengthSquared() < 0.0001f)
        {
            return Array.Empty<Vector2>();
        }

        Vector2 facing = facingDirection.Normalized();
        float fieldOfView = Mathf.Clamp(fieldOfViewDegrees, 1.0f, 360.0f) * Mathf.Pi / 180.0f;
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
        if (excludedBody is not null)
        {
            exclusions.Add(excludedBody.GetRid());
        }

        List<Vector2> polygon = new(uniqueAngles.Count + 1) { origin };
        foreach (float angle in uniqueAngles)
        {
            Vector2 direction = facing.Rotated(angle).Normalized();
            Vector2 target = origin + direction * visionRadius;
            PhysicsRayQueryParameters2D query = PhysicsRayQueryParameters2D.Create(
                origin,
                target,
                collisionMask,
                exclusions);
            query.CollideWithAreas = false;
            query.CollideWithBodies = true;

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
    /// Returns the signed angle in radians from one direction to another.
    /// </summary>
    public static float GetSignedAngle(Vector2 fromDirection, Vector2 toDirection)
    {
        Vector2 from = fromDirection.Normalized();
        Vector2 to = toDirection.Normalized();
        return Mathf.Atan2(from.Cross(to), from.Dot(to));
    }

    private static void CollectOccluderVerticesRecursive(Node node, List<Vector2> vertices)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CollisionShape2D collisionShape
                && !collisionShape.Disabled
                && collisionShape.Shape is Shape2D shape
                && collisionShape.GetParent() is PhysicsBody2D)
            {
                AddShapeVertices(collisionShape, shape, vertices);
            }

            CollectOccluderVerticesRecursive(child, vertices);
        }
    }

    private static void AddShapeVertices(
        CollisionShape2D collisionShape,
        Shape2D shape,
        List<Vector2> vertices)
    {
        if (shape is RectangleShape2D rectangle)
        {
            Vector2 halfSize = rectangle.Size * 0.5f;
            AddWorldVertex(collisionShape, new Vector2(-halfSize.X, -halfSize.Y), vertices);
            AddWorldVertex(collisionShape, new Vector2(halfSize.X, -halfSize.Y), vertices);
            AddWorldVertex(collisionShape, new Vector2(halfSize.X, halfSize.Y), vertices);
            AddWorldVertex(collisionShape, new Vector2(-halfSize.X, halfSize.Y), vertices);
            return;
        }

        if (shape is ConvexPolygonShape2D convexPolygon)
        {
            foreach (Vector2 point in convexPolygon.Points)
            {
                AddWorldVertex(collisionShape, point, vertices);
            }
        }
    }

    private static void AddWorldVertex(
        CollisionShape2D collisionShape,
        Vector2 localPoint,
        List<Vector2> vertices)
    {
        vertices.Add(collisionShape.GlobalTransform * localPoint);
    }
}
