using Godot;

/// <summary>
/// Provides the current aim origin and a direction derived from authoritative or requested facing.
/// </summary>
public partial class CharacterAim : Marker2D
{
    public Vector2 GetOrigin()
    {
        return GlobalPosition;
    }

    public Vector2 GetDirection()
    {
        return -GlobalTransform.Y.Normalized();
    }

    public Vector2 GetDirection(float playerRotation)
    {
        return Vector2.Up.Rotated(playerRotation).Normalized();
    }
}
