using System;
using Godot;

/// <summary>
/// Godot composition root and actor facade for the Player subsystem.
/// Gameplay rules live in PlayerRuntime/PlayerState; devices, peer identity,
/// presentation and physics are handled by child adapters.
/// </summary>
public partial class PlayerController : CharacterBody2D, IDamageable
{
    private int _teamId;
    private Color _bodyColor = new(0.2f, 0.72f, 0.92f, 1.0f);
    private bool _sessionStopping;

    private PlayerRuntime? _runtime;
    private PlayerMovement? _movement;
    private PlayerEquipment? _equipment;
    private PlayerAim? _aim;
    private PlayerHealth? _health;
    private PlayerPresentation? _presentation;
    private PlayerInputAdapter? _inputAdapter;
    private PlayerLocalViewAdapter? _localView;
    private PlayerSimulationAdapter? _simulation;
    private CollisionShape2D? _collisionShape;
    private PlayerControlBinding? _controlBinding;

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

    [Export]
    public Color BodyColor
    {
        get => _bodyColor;
        set
        {
            _bodyColor = value;
            _presentation?.SetBaseColor(_bodyColor);
        }
    }

    public PlayerControlBinding ControlBinding =>
        _controlBinding ?? GetNode<PlayerControlBinding>("ControlBinding");

    public bool IsAlive => _runtime?.State.IsAlive == true;
    public int MaximumHealth => _runtime?.State.MaximumHealth
        ?? PlayerConfiguration.DefaultMaximumHealth;

    public event Action<PlayerController, Vector2, float>? InputUpdated;
    public event Action<PlayerController, long, float>? ShotRequested;
    public event Action<PlayerController>? Eliminated;

    public override void _Ready()
    {
        _controlBinding = GetNode<PlayerControlBinding>("ControlBinding");
        _movement = GetNode<PlayerMovement>("Movement");
        _equipment = GetNode<PlayerEquipment>("Equipment");
        _aim = GetNode<PlayerAim>("Equipment/AimOrigin");
        _health = GetNode<PlayerHealth>("Health");
        _presentation = GetNode<PlayerPresentation>("Presentation");
        _inputAdapter = GetNode<PlayerInputAdapter>("PlayerInput");
        _localView = GetNode<PlayerLocalViewAdapter>("LocalView");
        _simulation = GetNode<PlayerSimulationAdapter>("Simulation");
        _collisionShape = GetNode<CollisionShape2D>("CollisionShape2D");

        _movement.Initialize(this);
        _runtime = new PlayerRuntime(
            new PlayerState(new PlayerConfiguration(_health.MaximumHealth)),
            _movement);
        _runtime.StateChanged += OnRuntimeStateChanged;
        _runtime.Eliminated += OnPlayerDepleted;

        _health.HealthChanged += OnHealthChanged;
        _health.Initialize(this);
        _equipment.Initialize(this);

        _inputAdapter.MovementUpdated += OnLocalMovementUpdated;
        _inputAdapter.ShotRequested += OnLocalShotRequested;

        _presentation.SetBaseColor(BodyColor);
        OnHealthChanged(_health.CurrentHealth, _health.MaximumHealth);
    }

    public void ReceiveMovementCommand(Vector2 localDirection, float targetRotation)
    {
        if (_sessionStopping)
        {
            return;
        }

        _runtime?.ReceiveMovement(new PlayerMovementCommand(
            localDirection.X,
            localDirection.Y,
            targetRotation));
    }

    public void ClearMovementCommand()
    {
        _runtime?.ClearMovement();
    }

    public void Simulate(float deltaSeconds)
    {
        if (!_sessionStopping)
        {
            _runtime?.Tick(deltaSeconds);
        }
    }

    public void StopSessionProcessing()
    {
        if (_sessionStopping || !GodotObject.IsInstanceValid(this))
        {
            return;
        }

        _sessionStopping = true;
        _inputAdapter?.Stop();
        _simulation?.Stop();
        _localView?.Stop();
        _runtime?.ClearMovement();
        Velocity = Vector2.Zero;
    }

    public void SetSpectatorCameraActive(bool active)
    {
        _localView?.SetSpectatorCameraActive(active);
    }

    public void ResetForRound(int teamId, Vector2 spawnPosition)
    {
        if (_sessionStopping)
        {
            return;
        }

        TeamId = teamId;
        Position = spawnPosition;
        Rotation = 0.0f;
        Velocity = Vector2.Zero;
        _inputAdapter?.ResetAim(0.0f);
        _runtime?.Restore();
    }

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
        if (!_sessionStopping)
        {
            _runtime?.ApplyDamage(damageInfo.Amount);
        }
    }

    public void ApplyReplicatedHealth(int currentHealth)
    {
        _runtime?.SynchronizeHealth(currentHealth);
    }

    public void RestoreHealth()
    {
        _runtime?.Restore();
    }

    public override void _ExitTree()
    {
        if (_health is not null)
        {
            _health.HealthChanged -= OnHealthChanged;
        }

        if (_runtime is not null)
        {
            _runtime.StateChanged -= OnRuntimeStateChanged;
            _runtime.Eliminated -= OnPlayerDepleted;
        }

        if (_inputAdapter is not null)
        {
            _inputAdapter.MovementUpdated -= OnLocalMovementUpdated;
            _inputAdapter.ShotRequested -= OnLocalShotRequested;
        }
    }

    private void OnRuntimeStateChanged(PlayerState state)
    {
        _health?.PublishFromRuntime(state.CurrentHealth, state.MaximumHealth);
    }

    private void OnHealthChanged(int currentHealth, int maximumHealth)
    {
        _presentation?.UpdateHealth(currentHealth, maximumHealth);

        bool alive = currentHealth > 0;
        _presentation?.SetAlive(alive);
        _inputAdapter?.SetPlayerAlive(alive);
        _localView?.SetPlayerAlive(alive);

        _collisionShape?.SetDeferred(CollisionShape2D.PropertyName.Disabled, !alive);
    }

    private void OnLocalMovementUpdated(Vector2 direction, float rotation)
    {
        InputUpdated?.Invoke(this, direction, rotation);
    }

    private void OnLocalShotRequested(long shotId, float aimRotation)
    {
        ShotRequested?.Invoke(this, shotId, aimRotation);
    }

    private void OnPlayerDepleted()
    {
        if (!_sessionStopping)
        {
            Eliminated?.Invoke(this);
        }
    }
}
