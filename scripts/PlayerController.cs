using Godot;

/// <summary>
/// Coordinates local player input, component wiring, facing and camera control.
/// </summary>
public partial class PlayerController : CharacterBody2D, IDamageable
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
    private Label? _healthLabel;
    private bool _captureRequested;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("PlayerCamera");
        _movement = GetNode<PlayerMovement>("Movement");
        _aim = GetNode<PlayerAim>("Equipment/AimOrigin");
        _equipment = GetNode<PlayerEquipment>("Equipment");
        _health = GetNode<PlayerHealth>("Health");
        _vfx = GetNode<PlayerVfx>("Vfx");
        _healthLabel = GetNode<Label>("HealthLabel");

        _movement.Initialize(this);
        _equipment.Initialize(this);

        _vfx.SetBaseColor(BodyColor);
        _health.HealthChanged += OnHealthChanged;
        _health.Depleted += OnPlayerDepleted;
        OnHealthChanged(_health.CurrentHealth, _health.MaximumHealth);

        _camera.Enabled = IsLocalPlayer;

        if (!IsLocalPlayer)
        {
            return;
        }

        _camera.MakeCurrent();
        _captureRequested = true;
        ApplyMouseCapture();
    }

    public override void _UnhandledInput(InputEvent @event)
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
                ShotResult result = _equipment.UseEquippedItem(
                    _aim.GetOrigin(),
                    _aim.GetDirection());

                // The result is available here for hit markers and shot feedback.
                if (result.WasFired && result.Hit)
                {
                    GetViewport().SetInputAsHandled();
                }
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
        if (_health is not null)
        {
            _health.HealthChanged -= OnHealthChanged;
            _health.Depleted -= OnPlayerDepleted;
        }

        if (IsLocalPlayer)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    public void TakeDamage(DamageInfo damageInfo)
    {
        _health?.TakeDamage(damageInfo);
    }

    private void OnHealthChanged(int currentHealth, int maximumHealth)
    {
        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HP {currentHealth}";
        }

        _vfx?.UpdateHealthFeedback(currentHealth, maximumHealth);
    }

    private void OnPlayerDepleted()
    {
        QueueFree();
    }

    private void ApplyMouseCapture()
    {
        Input.MouseMode = _captureRequested
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }
}
