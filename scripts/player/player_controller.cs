using Godot;

/// <summary>
/// Handles prototype movement for the player controlled by this client.
/// Local presentation ownership is separate from multiplayer authority.
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    [Export]
    public bool IsLocalPlayer { get; set; }

    public override void _Ready()
    {
        Camera2D camera = GetNode<Camera2D>("Camera2D");
        camera.Enabled = IsLocalPlayer;

        if (IsLocalPlayer)
        {
            camera.MakeCurrent();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsLocalPlayer)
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
