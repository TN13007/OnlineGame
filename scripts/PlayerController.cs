using Godot;

/// <summary>
/// Coordinates local player input, facing and the camera.
/// Local presentation ownership is separate from multiplayer authority.
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    [Export]
    public bool IsLocalPlayer { get; set; }

    [Export]
    public Color BodyColor { get; set; } = new(0.2f, 0.72f, 0.92f, 1.0f);

    private Camera2D? _camera;
    private PlayerMovement? _movement;
    private PlayerAim? _aim;
    private PlayerEquipment? _equipment;
    private PlayerHealth? _health;
    private PlayerVfx? _vfx;
    private bool _captureRequested;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("PlayerCamera");
        _movement = GetNode<PlayerMovement>("Movement");
        _aim = GetNode<PlayerAim>("Equipment/AimOrigin");
        _equipment = GetNode<PlayerEquipment>("Equipment");
        _health = GetNode<PlayerHealth>("Health");
        _vfx = GetNode<PlayerVfx>("Vfx");

        _vfx.SetBaseColor(BodyColor);
        _health.HealthChanged += _vfx.UpdateHealthFeedback;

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

        if (!_captureRequested || Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            return;
        }

        if (@event.IsActionPressed("fire"))
        {
            if (_aim is not null && _equipment is not null)
            {
                _equipment.UseEquippedItem(_aim.GetOrigin(), _aim.GetDirection());
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseMotion mouseMotion)
        {
            Rotation += Mathf.DegToRad(
                mouseMotion.Relative.X * RotationSpeedDegreesPerPixel);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsLocalPlayer || _camera is null || _movement is null)
        {
            return;
        }

        Vector2 localDirection = Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");

        _movement.Move(localDirection, _camera.GlobalRotation);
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
