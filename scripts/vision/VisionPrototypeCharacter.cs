using Godot;

/// <summary>
/// Local-only movement and mouse aiming used by the standalone vision test scene.
/// It does not participate in the online session or Player lifecycle.
/// </summary>
public partial class VisionPrototypeCharacter : CharacterBody2D
{
    [Export(PropertyHint.Range, "50, 600, 10")]
    public float MovementSpeed { get; set; } = 260.0f;

    public override void _Ready()
    {
        Camera2D? camera = GetNodeOrNull<Camera2D>("Camera2D");
        camera?.MakeCurrent();
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector2 movement = Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");

        Velocity = movement * MovementSpeed;
        MoveAndSlide();

        Vector2 aimDirection = GetGlobalMousePosition() - GlobalPosition;
        if (aimDirection.LengthSquared() > 1.0f)
        {
            Rotation = aimDirection.Angle() + Mathf.Pi * 0.5f;
        }
    }
}
