using Godot;

/// <summary>
/// Applies movement to the owning CharacterBody2D.
/// </summary>
public partial class PlayerMovement : Node
{
    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    private CharacterBody2D? _body;

    public override void _Ready()
    {
        _body = GetParent() as CharacterBody2D;

        if (_body is null)
        {
            GD.PushError("PlayerMovement must be a child of a CharacterBody2D.");
        }
    }

    public void Move(Vector2 localDirection, float cameraRotation)
    {
        if (_body is null)
        {
            return;
        }

        Vector2 worldDirection = localDirection.Rotated(cameraRotation);
        _body.Velocity = worldDirection * MoveSpeed;
        _body.MoveAndSlide();
    }
}
