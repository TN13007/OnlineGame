using Godot;

/// <summary>
/// Source-neutral observer data supplied by the owning actor/composition root.
/// Vision borrows the excluded body only to keep it out of its own physics queries.
/// </summary>
public readonly struct VisionObserverState
{
    public Vector2 Position { get; }
    public Vector2 FacingDirection { get; }
    public CollisionObject2D? ExcludedBody { get; }

    public VisionObserverState(
        Vector2 position,
        Vector2 facingDirection,
        CollisionObject2D? excludedBody = null)
    {
        Position = position;
        FacingDirection = facingDirection;
        ExcludedBody = excludedBody;
    }
}
