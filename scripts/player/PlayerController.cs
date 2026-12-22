using System;
using Godot;

/// <summary>
/// Coordinates player input, server-side movement, component wiring and camera control.
/// </summary>
public partial class PlayerController : CharacterBody2D, IDamageable
{
    private const ulong InputTimeoutMilliseconds = 300;

    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    private int _ownerPeerId;
    private int _teamId;
    private bool _isLocalPlayer;
    private bool _isControllable = true;
    private bool _spectatorCameraActive;
    private bool _sessionStopping;

    [Export]
    public int OwnerPeerId
    {
        get => _ownerPeerId;
        set
        {
            if (_ownerPeerId == value)
            {
                return;
            }

            _ownerPeerId = value;
            RefreshLocalOwnership();
            OwnerPeerIdChanged?.Invoke(this);
        }
    }

    [Export]
    public bool IsControllable
    {
        get => _isControllable;
        set
        {
            if (_isControllable == value)
            {
                return;
            }

            _isControllable = value;
            if (!_isControllable)
            {
                _pendingMovementDirection = Vector2.Zero;
                _pendingRotation = Rotation;
                Velocity = Vector2.Zero;
                _movement?.Stop();
            }

            RefreshLocalOwnership();
        }
    }

    [Export]
    public int TeamId
    {
        get => _teamId;
        set
        {
            _teamId = value;
            BodyColor = _teamId == 0
                ? new Color(0.2f, 0.72f, 0.92f, 1.0f)
                : new Color(0.92f, 0.32f, 0.28f, 1.0f);
        }
    }

    private Color _bodyColor = new(0.2f, 0.72f, 0.92f, 1.0f);

    [Export]
    public Color BodyColor
    {
        get => _bodyColor;
        set
        {
            _bodyColor = value;
            _vfx?.SetBaseColor(_bodyColor);

            if (_health is not null)
            {
                OnHealthChanged(_health.CurrentHealth, _health.MaximumHealth);
            }
        }
    }

    public bool IsLocalPlayer => IsInsideTree() && _isLocalPlayer;

    private Camera2D? _camera;
    private PlayerMovement? _movement;
    private PlayerAim? _aim;
    private PlayerEquipment? _equipment;
    private PlayerHealth? _health;
    private PlayerVfx? _vfx;
    private Label? _healthLabel;
    private CollisionShape2D? _collisionShape;
    private bool _captureRequested;

    private Vector2 _pendingMovementDirection;
    private float _pendingRotation;
    private float _requestedRotation;
    private ulong _lastInputReceivedAt;
    private long _nextShotId;

    public event Action<PlayerController, long, float>? ShotRequested;
    public event Action<PlayerController>? OwnerPeerIdChanged;
    public event Action<PlayerController, Vector2, float>? InputUpdated;
    public event Action<PlayerController>? Eliminated;

    public override void _Ready()
    {
        _camera = GetNode<Camera2D>("PlayerCamera");
        _movement = GetNode<PlayerMovement>("Movement");
        _aim = GetNode<PlayerAim>("Equipment/AimOrigin");
        _equipment = GetNode<PlayerEquipment>("Equipment");
        _health = GetNode<PlayerHealth>("Health");
        _vfx = GetNode<PlayerVfx>("Vfx");
        _healthLabel = GetNode<Label>("HealthLabel");
        _collisionShape = GetNode<CollisionShape2D>("CollisionShape2D");

        _movement.Initialize(this);
        _equipment.Initialize(this);
        _requestedRotation = Rotation;

        _vfx.SetBaseColor(BodyColor);
        _health.HealthChanged += OnHealthChanged;
        _health.Depleted += OnPlayerDepleted;
        OnHealthChanged(_health.CurrentHealth, _health.MaximumHealth);

        RefreshLocalOwnership();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_sessionStopping || !IsLocalPlayer)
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
                float aimRotation = Multiplayer.IsServer()
                    ? Mathf.Wrap(Rotation, -Mathf.Pi, Mathf.Pi)
                    : _requestedRotation;
                Vector2 aimDirection = _aim.GetDirection(aimRotation);
                long shotId = ++_nextShotId;

                if (_equipment.PredictShot(shotId, _aim.GetOrigin(), aimDirection))
                {
                    ShotRequested?.Invoke(this, shotId, aimRotation);
                }
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseMotion mouseMotion)
        {
            float rotationDelta = Mathf.DegToRad(
                mouseMotion.Relative.X * RotationSpeedDegreesPerPixel);

            if (Multiplayer.IsServer())
            {
                Rotation += rotationDelta;
            }
            else
            {
                _requestedRotation = Mathf.Wrap(
                    _requestedRotation + rotationDelta,
                    -Mathf.Pi,
                    Mathf.Pi);
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_sessionStopping || _movement is null)
        {
            return;
        }

        if (_health is not null && _health.CurrentHealth <= 0)
        {
            Velocity = Vector2.Zero;
            return;
        }

        if (Multiplayer.IsServer())
        {
            if (IsLocalPlayer)
            {
                QueueAuthoritativeInput(ReadMovementInput(), Rotation);
            }

            ulong now = Time.GetTicksMsec();

            if (now - _lastInputReceivedAt > InputTimeoutMilliseconds)
            {
                _pendingMovementDirection = Vector2.Zero;
            }

            Rotation = _pendingRotation;
            _movement.Move(_pendingMovementDirection, Rotation);
            return;
        }

        if (IsLocalPlayer)
        {
            InputUpdated?.Invoke(this, ReadMovementInput(), _requestedRotation);
        }
    }

    public void StopSessionProcessing()
    {
        if (_sessionStopping || !GodotObject.IsInstanceValid(this))
        {
            return;
        }

        _sessionStopping = true;
        _isLocalPlayer = false;
        SetPhysicsProcess(false);
        SetProcessUnhandledInput(false);

        if (_camera is not null)
        {
            _camera.Enabled = false;
        }

        if (_captureRequested)
        {
            _captureRequested = false;
            ApplyMouseCapture();
        }
    }

    public void SetSpectatorCameraActive(bool active)
    {
        _spectatorCameraActive = active;
        if (_camera is null)
        {
            return;
        }

        // MultiplayerSpawner can notify despawn while the scene node is already
        // leaving the tree. A stale local-ownership flag must not make an
        // out-of-tree Camera2D current during Match-end cleanup.
        if (!IsInsideTree() || !_camera.IsInsideTree())
        {
            _camera.Enabled = false;
            return;
        }

        _camera.Enabled = _isLocalPlayer || _spectatorCameraActive;
        if (_camera.Enabled)
        {
            _camera.MakeCurrent();
        }
    }

    public void QueueAuthoritativeInput(Vector2 localDirection, float targetRotation)
    {
        if (!IsControllable
            || !float.IsFinite(localDirection.X)
            || !float.IsFinite(localDirection.Y)
            || !float.IsFinite(targetRotation))
        {
            return;
        }

        if (localDirection.LengthSquared() > 1.0f)
        {
            localDirection = localDirection.Normalized();
        }

        _pendingMovementDirection = localDirection;
        _pendingRotation = Mathf.Wrap(targetRotation, -Mathf.Pi, Mathf.Pi);
        _lastInputReceivedAt = Time.GetTicksMsec();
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

        if (_captureRequested)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _captureRequested = false;
        }
    }

    public void ResetForRound(int teamId, Vector2 spawnPosition, bool controllable)
    {
        if (_sessionStopping)
        {
            return;
        }

        IsControllable = false;
        TeamId = teamId;
        Position = spawnPosition;
        Rotation = 0.0f;
        Velocity = Vector2.Zero;
        _pendingMovementDirection = Vector2.Zero;
        _pendingRotation = 0.0f;
        _requestedRotation = 0.0f;
        _lastInputReceivedAt = Time.GetTicksMsec();
        _movement?.Stop();
        _health?.Restore();
        IsControllable = controllable;
    }

    public bool IsAlive => _health is not null && _health.CurrentHealth > 0;

    public ShotResult ResolveAuthoritativeShot(float aimRotation)
    {
        if (_aim is null || _equipment is null)
        {
            return ShotResult.NotFired;
        }

        return _equipment.ResolveAuthoritativeShot(
            _aim.GetOrigin(),
            _aim.GetDirection(aimRotation));
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        _equipment?.ConfirmShot(shotId, result);
    }

    public Vector2 GetShotOrigin()
    {
        return _aim?.GetOrigin() ?? GlobalPosition;
    }

    public void ShowRemoteShot(Vector2 origin, ShotResult result)
    {
        _equipment?.ShowRemoteShot(origin, result);
    }

    public void RejectShot(long shotId)
    {
        _equipment?.RejectShot(shotId);
    }

    public void TakeDamage(DamageInfo damageInfo)
    {
        _health?.TakeDamage(damageInfo);
    }

    private Vector2 ReadMovementInput()
    {
        return Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");
    }

    private void RefreshLocalOwnership()
    {
        if (_camera is null)
        {
            return;
        }

        _isLocalPlayer = IsControllable
            && OwnerPeerId > 0
            && Multiplayer.HasMultiplayerPeer()
            && OwnerPeerId == Multiplayer.GetUniqueId();

        _camera.Enabled = _isLocalPlayer || _spectatorCameraActive;

        if (_isLocalPlayer || _spectatorCameraActive)
        {
            _camera.MakeCurrent();
        }

        if (_isLocalPlayer)
        {
            _requestedRotation = Rotation;
            _captureRequested = true;
            ApplyMouseCapture();
        }
        else if (_captureRequested)
        {
            _captureRequested = false;
            ApplyMouseCapture();
        }
    }

    private void OnHealthChanged(int currentHealth, int maximumHealth)
    {
        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HP {currentHealth}";
        }

        _vfx?.UpdateHealthFeedback(currentHealth, maximumHealth);

        bool alive = currentHealth > 0;
        if (_collisionShape is not null)
        {
            _collisionShape.SetDeferred(CollisionShape2D.PropertyName.Disabled, !alive);
        }

        if (_vfx is not null)
        {
            _vfx.Visible = alive;
        }

        if (_healthLabel is not null)
        {
            _healthLabel.Visible = alive;
        }

        if (!alive)
        {
            IsControllable = false;
        }
    }

    private void OnPlayerDepleted()
    {
        // The actor reports elimination; MatchAvatarManager owns when its node is released.
        if (!_sessionStopping && Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer())
        {
            Eliminated?.Invoke(this);
        }
    }

    private void ApplyMouseCapture()
    {
        Input.MouseMode = _captureRequested
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }
}
