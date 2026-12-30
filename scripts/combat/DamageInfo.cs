using Godot;

/// <summary>
/// Carries the context needed to attribute and present a damage event.
/// HitDirection is the actual post-spread travel direction from source to target.
/// </summary>
public readonly struct DamageInfo
{
    public int Amount { get; }
    public Node2D? Source { get; }
    public Vector2 HitPosition { get; }
    public Vector2 HitNormal { get; }
    public Vector2 HitDirection { get; }
    public int SourceMatchPlayerId { get; }
    public string SourceItemId { get; }

    public DamageInfo(
        int amount,
        Node2D? source,
        Vector2 hitPosition,
        Vector2 hitNormal,
        int sourceMatchPlayerId = 0,
        string sourceItemId = "",
        Vector2 hitDirection = default)
    {
        Amount = amount;
        Source = source;
        HitPosition = hitPosition;
        HitNormal = hitNormal;
        HitDirection = hitDirection;
        SourceMatchPlayerId = sourceMatchPlayerId;
        SourceItemId = sourceItemId ?? string.Empty;
    }
}
