using Godot;

/// <summary>
/// Handles local player movement and horizontal mouse-driven facing.
/// Local presentation ownership is separate from multiplayer authority.
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    [Export]
    public bool IsLocalPlayer { get; set; }

    private Camera2D? _camera;
    private bool _captureRequested;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("PlayerCamera");
        _camera.Enabled = IsLocalPlayer;

        if (!IsLocalPlayer)
        {
            return;
        }

        _camera.MakeCurrent();
        _captureRequested = true;
        ApplyMouseCapture();
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsLocalPlayer)
        {
            return;
        }

        if (@event is InputEventKey keyEvent
            && keyEvent.Pressed
            && !keyEvent.Echo
            && keyEvent.Keycode == Key.Escape)
        {
            _captureRequested = false;
            ApplyMouseCapture();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseButton mouseButton
            && mouseButton.Pressed
            && !_captureRequested)
        {
            _captureRequested = true;
            ApplyMouseCapture();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_captureRequested
            || Input.MouseMode != Input.MouseModeEnum.Captured
            || @event is not InputEventMouseMotion mouseMotion)
        {
            return;
        }

        Rotation += Mathf.DegToRad(
            mouseMotion.Relative.X * RotationSpeedDegreesPerPixel);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsLocalPlayer || _camera is null)
        {
            return;
        }

        Vector2 localDirection = Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");

        Vector2 worldDirection = localDirection.Rotated(_camera.GlobalRotation);
        Velocity = worldDirection * MoveSpeed;
        MoveAndSlide();
    }

    public override void _Notification(int what)
    {
        if (!IsLocalPlayer || !_captureRequested)
        {
            return;
        }

        if (what == NotificationApplicationFocusOut)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (what == NotificationApplicationFocusIn)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _ExitTree()
    {
        if (IsLocalPlayer)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private void ApplyMouseCapture()
    {
        Input.MouseMode = _captureRequested
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }
}
