using System;
using Godot;

/// <summary>
/// Immutable-by-contract output snapshot shared with renderers and gameplay consumers.
/// Polygon points are expressed in world coordinates.
/// </summary>
public sealed class VisionFrame
{
    private const float IntersectionEpsilon = 0.0001f;
    private readonly Vector2[] _worldPolygon;

    public Vector2 Origin { get; }
    public Vector2 FacingDirection { get; }
    public ReadOnlyMemory<Vector2> WorldPolygon => _worldPolygon;

    public VisionFrame(Vector2 origin, Vector2 facingDirection, Vector2[] worldPolygon)
    {
        Origin = origin;
        FacingDirection = facingDirection;
        _worldPolygon = worldPolygon ?? Array.Empty<Vector2>();
    }

    public bool ContainsWorldPoint(Vector2 worldPosition)
    {
        return _worldPolygon.Length >= 3
            && Geometry2D.IsPointInPolygon(worldPosition, _worldPolygon);
    }

    /// <summary>
    /// Tests whether a world-space circle overlaps the visible polygon. Tangency counts as visible.
    /// </summary>
    public bool IntersectsWorldCircle(Vector2 worldCenter, float radius)
    {
        if (_worldPolygon.Length < 3 || !float.IsFinite(radius) || radius < 0.0f)
        {
            return false;
        }

        if (ContainsWorldPoint(worldCenter))
        {
            return true;
        }

        if (radius <= 0.0f)
        {
            return false;
        }

        float radiusSquared = radius * radius + IntersectionEpsilon;
        for (int index = 0; index < _worldPolygon.Length; index++)
        {
            Vector2 start = _worldPolygon[index];
            Vector2 segment = _worldPolygon[(index + 1) % _worldPolygon.Length] - start;
            float segmentLengthSquared = segment.LengthSquared();
            float ratio = segmentLengthSquared <= IntersectionEpsilon
                ? 0.0f
                : Mathf.Clamp((worldCenter - start).Dot(segment) / segmentLengthSquared, 0.0f, 1.0f);
            Vector2 closestPoint = start + segment * ratio;

            if (worldCenter.DistanceSquaredTo(closestPoint) <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    public Vector2[] CopyWorldPolygon()
    {
        return (Vector2[])_worldPolygon.Clone();
    }
}
