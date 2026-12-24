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
    private bool _localInputSuspended;

    private PlayerRuntime? _runtime;
    private PlayerMovement? _movement;
    private PlayerInventory? _inventory;
    private PlayerAim? _aim;
    private PlayerHealth? _health;
    private PlayerPresentation? _presentation;
    private PlayerInputAdapter? _inputAdapter;
    private PlayerLocalViewAdapter? _localView;
    private PlayerSimulationAdapter? _simulation;
    private PlayerPhysicsAdapter? _physics;
    private PlayerControlBinding? _controlBinding;

    [Export]
    public int TeamId
    {
        get => _teamId;
        set
        {
            _teamId = value;
            BodyColor = PlayerPresentation.ResolveTeamColor(_teamId);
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
    public PlayerInventory Inventory => _inventory ?? GetNode<PlayerInventory>("Inventory");

    public bool IsLocalInputSuspended => _localInputSuspended;

    public void SetLocalInputSuspended(bool suspended)
    {
        _localInputSuspended = suspended;
        _inputAdapter?.SetInputSuspended(suspended);
    }

    private bool _healthLabelVisible = true;

    public void SetHealthLabelVisible(bool visible)
    {
        _healthLabelVisible = visible;
        _presentation?.SetHealthLabelVisible(visible);
    }

    public event Action<PlayerController, Vector2, float>? InputUpdated;
    public event Action<PlayerController, long, float>? ShotRequested;
    public event Action<PlayerController, bool>? InteractUpdated;
    public event Action<PlayerController, string>? InventoryItemSelectionRequested;
    public event Action<PlayerController>? InventoryChanged;
    public event Action<PlayerController>? DropItemRequested;
    public event Action<PlayerController>? Eliminated;

    public override void _Ready()
    {
        _controlBinding = GetNode<PlayerControlBinding>("ControlBinding");
        _movement = GetNode<PlayerMovement>("Movement");
        _inventory = GetNode<PlayerInventory>("Inventory");
        _aim = GetNode<PlayerAim>("Inventory/AimOrigin");
        _health = GetNode<PlayerHealth>("Health");
        _presentation = GetNode<PlayerPresentation>("Presentation");
        _presentation.SetHealthLabelVisible(_healthLabelVisible);
        _inputAdapter = GetNode<PlayerInputAdapter>("PlayerInput");
        _localView = GetNode<PlayerLocalViewAdapter>("LocalView");
        _inputAdapter.SetInputSuspended(_localInputSuspended);
        _simulation = GetNode<PlayerSimulationAdapter>("Simulation");
        _physics = GetNode<PlayerPhysicsAdapter>("Physics");

        _movement.Initialize(this);
        _runtime = new PlayerRuntime(
            new PlayerState(new PlayerConfiguration(_health.MaximumHealth)),
            _movement);
        _runtime.StateChanged += OnRuntimeStateChanged;
        _runtime.Eliminated += OnPlayerDepleted;

        _health.HealthValueChanged += OnHealthChanged;
        _health.Initialize(this);
        _inventory.Initialize(this);
        _inventory.InventoryChanged += OnInventoryChanged;

        _inputAdapter.MovementUpdated += OnLocalMovementUpdated;
        _inputAdapter.ShotRequested += OnLocalShotRequested;
        _inputAdapter.InteractUpdated += OnLocalInteractUpdated;
        _inputAdapter.InventoryItemSelectionRequested += OnLocalInventoryItemSelectionRequested;
        _inputAdapter.DropItemRequested += OnLocalDropItemRequested;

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
        _inventory?.ResetForRound();
        _runtime?.ResetMovement(0.0f);
        _runtime?.Restore();
    }

    public ShotResult ResolveAuthoritativeShot(float aimRotation)
    {
        if (_aim is null || _inventory is null)
        {
            return ShotResult.NotFired;
        }

        return _inventory.ResolveAuthoritativeShot(
            _aim.GetOrigin(),
            _aim.GetDirection(aimRotation));
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        _inventory?.ConfirmShot(shotId, result);
    }

    public Vector2 GetShotOrigin()
    {
        return _aim?.GetOrigin() ?? GlobalPosition;
    }

    public void ShowRemoteShot(string weaponItemId, Vector2 origin, ShotResult result)
    {
        _inventory?.ShowRemoteShot(weaponItemId, origin, result);
    }

    public void RejectShot(long shotId)
    {
        _inventory?.RejectShot(shotId);
    }

    public void TakeDamage(DamageInfo damageInfo)
    {
        if (!_sessionStopping)
        {
            _health?.ReportDamageReceived(damageInfo);
            _runtime?.ApplyDamage(damageInfo.Amount);
        }
    }

    public void ApplyReplicatedHealth(int currentHealth)
    {
        _runtime?.SetCurrentHealth(currentHealth);
    }

    public void RestoreHealth()
    {
        _runtime?.Restore();
    }

    public override void _ExitTree()
    {
        if (_health is not null)
        {
            _health.HealthValueChanged -= OnHealthChanged;
        }

        if (_inventory is not null)
        {
            _inventory.InventoryChanged -= OnInventoryChanged;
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
            _inputAdapter.InteractUpdated -= OnLocalInteractUpdated;
            _inputAdapter.InventoryItemSelectionRequested -= OnLocalInventoryItemSelectionRequested;
            _inputAdapter.DropItemRequested -= OnLocalDropItemRequested;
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
        _inputAdapter?.RefreshOwnership();
        _localView?.RefreshOwnership();

        _physics?.SetAlive(alive);
    }

    private void OnLocalMovementUpdated(Vector2 direction, float rotation)
    {
        InputUpdated?.Invoke(this, direction, rotation);
    }

    private void OnLocalShotRequested(long shotId, float aimRotation)
    {
        ShotRequested?.Invoke(this, shotId, aimRotation);
    }

    private void OnLocalInteractUpdated(bool isHoldingInteract)
    {
        InteractUpdated?.Invoke(this, isHoldingInteract);
    }

    private void OnLocalInventoryItemSelectionRequested(string itemId)
    {
        InventoryItemSelectionRequested?.Invoke(this, itemId);
    }

    private void OnInventoryChanged()
    {
        InventoryChanged?.Invoke(this);
    }

    private void OnLocalDropItemRequested()
    {
        DropItemRequested?.Invoke(this);
    }

    private void OnPlayerDepleted()
    {
        if (!_sessionStopping)
        {
            Eliminated?.Invoke(this);
        }
    }
}
