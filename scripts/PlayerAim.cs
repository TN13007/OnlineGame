using Godot;

/// <summary>
/// Provides the current aim origin and forward direction.
/// </summary>
public partial class PlayerAim : Marker2D
{
    public Vector2 GetOrigin()
    {
        return GlobalPosition;
    }

    public Vector2 GetDirection()
    {
        return -GlobalTransform.Y.Normalized();
    }
}
