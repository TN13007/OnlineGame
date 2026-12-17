using Godot;

/// <summary>
/// Handles local movement, facing and the prototype's local hitscan combat.
/// Local presentation ownership is separate from multiplayer authority.
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    private const int MaximumHealth = 3;
    private const int PistolDamage = 1;

    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    [Export]
    public bool IsLocalPlayer { get; set; }

    [Export]
    public Color BodyColor { get; set; } = new(0.2f, 0.72f, 0.92f, 1.0f);

    private Camera2D? _camera;
    private RayCast2D? _weaponRay;
    private Line2D? _weaponRayVisual;
    private Polygon2D? _body;
    private Label? _healthLabel;
    private int _currentHealth;
    private bool _captureRequested;

    public override void _Ready()
    {
        Camera2D camera = GetNode<Camera2D>("PlayerCamera");
        _camera = camera;
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _weaponRayVisual = GetNode<Line2D>("WeaponRayVisual");

        Polygon2D body = GetNode<Polygon2D>("Body");
        _body = body;
        _healthLabel = GetNode<Label>("HealthLabel");

        body.Color = BodyColor;
        _currentHealth = MaximumHealth;
        UpdateHealthFeedback();

        camera.Enabled = IsLocalPlayer;

        if (!IsLocalPlayer)
        {
            return;
        }

        camera.MakeCurrent();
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
            Fire();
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

    private void Fire()
    {
        if (_weaponRay is null || _weaponRayVisual is null)
        {
            return;
        }

        _weaponRay.ForceRaycastUpdate();

        Vector2 rayEnd = _weaponRay.TargetPosition;

        if (_weaponRay.IsColliding())
        {
            rayEnd = ToLocal(_weaponRay.GetCollisionPoint());
        }

        _weaponRayVisual.SetPointPosition(1, rayEnd);
        _weaponRayVisual.Visible = true;

        if (_weaponRay.GetCollider() is PlayerController target)
        {
            target.TakeDamage(PistolDamage);
        }
    }

    private void TakeDamage(int amount)
    {
        if (amount <= 0 || _currentHealth <= 0)
        {
            return;
        }

        _currentHealth = amount >= _currentHealth
            ? 0
            : _currentHealth - amount;

        UpdateHealthFeedback();

        if (_currentHealth == 0)
        {
            QueueFree();
        }
    }

    private void UpdateHealthFeedback()
    {
        if (_body is null || _healthLabel is null)
        {
            return;
        }

        _healthLabel.Text = $"HP {_currentHealth}";

        float damageRatio = 1.0f - (float)_currentHealth / MaximumHealth;
        _body.Color = BodyColor.Lerp(Colors.White, damageRatio * 0.45f);
    }

    private void ApplyMouseCapture()
    {
        Input.MouseMode = _captureRequested
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }
}
