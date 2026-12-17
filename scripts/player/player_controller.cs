using Godot;

/// <summary>
/// Handles local movement for one player instance.
/// The multiplayer authority owns input; remote instances do not read local input.
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    private bool _hasAuthority;

    public override void _Ready()
    {
        _hasAuthority = IsMultiplayerAuthority();

        Camera2D camera = GetNode<Camera2D>("Camera2D");
        camera.Enabled = _hasAuthority;

        if (_hasAuthority)
        {
            camera.MakeCurrent();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_hasAuthority)
        {
            return;
        }

        Vector2 direction = Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");

        Velocity = direction * MoveSpeed;
        MoveAndSlide();
    }
}
