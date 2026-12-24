using System;
using Godot;

/// <summary>
/// Immutable-by-contract output snapshot shared with renderers and gameplay consumers.
/// Polygon points are expressed in world coordinates.
/// </summary>
public sealed class VisionFrame
{
    private readonly Vector2[] _worldPolygon;

    public Vector2 Origin { get; }
    public Vector2 FacingDirection { get; }
    public ReadOnlyMemory<Vector2> WorldPolygon => _worldPolygon;

    public VisionFrame(
        Vector2 origin,
        Vector2 facingDirection,
        Vector2[] worldPolygon)
    {
        Origin = origin;
        FacingDirection = facingDirection;
        _worldPolygon = worldPolygon ?? Array.Empty<Vector2>();
    }

    /// <summary>
    /// Tests a world-space point against this calculated visibility polygon.
    /// This is a polygon query, not a new physics raycast.
    /// </summary>
    public bool ContainsWorldPoint(Vector2 worldPosition)
    {
        return _worldPolygon.Length >= 4
            && Geometry2D.IsPointInPolygon(worldPosition, _worldPolygon);
    }

    /// <summary>
    /// Returns a copy so consumers cannot mutate the frame shared with other systems.
    /// </summary>
    public Vector2[] CopyWorldPolygon()
    {
        return (Vector2[])_worldPolygon.Clone();
    }
}
