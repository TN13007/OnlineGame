using System;
using Godot;

[Flags]
public enum CharacterInputBlocker
{
    None = 0,
    PauseMenu = 1,
    Shop = 2
}

/// <summary>
/// Godot composition root and actor facade for the Character subsystem.
/// CharacterHealthService and CharacterDamageService own Character health/damage use cases;
/// movement, device, presentation and physics adapters remain separate.
/// </summary>
public partial class CharacterController : CharacterBody2D, IDamageable
{
    private int _teamId;
    private Color _bodyColor = new(0.2f, 0.72f, 0.92f, 1.0f);
    private bool _sessionStopping;
    private CharacterInputBlocker _inputBlockers;
    private DamageInfo? _pendingEliminationDamage;

    private CharacterHealthService? _healthService;
    private CharacterDamageService? _damageService;
    private CharacterRuntime? _runtime;
    private CharacterMovement? _movement;
    private CharacterInventory? _inventory;
    private CharacterWeaponActions? _weaponActions;
    private CharacterMeleeActions? _meleeActions;
    private CharacterAim? _aim;
    private CharacterHealth? _health;
    private CharacterAvatar? _avatar;
    private PlayerInputAdapter? _inputAdapter;
    private PlayerLocalViewAdapter? _localView;
    private CharacterSimulationAdapter? _simulation;
    private CharacterPhysicsAdapter? _physics;
    private PlayerControlBinding? _controlBinding;
    private CollisionShape2D? _collisionShape;
    private MultiplayerSynchronizer? _visibilitySynchronizer;

    [Export]
    public int TeamId
    {
        get => _teamId;
        set
        {
            _teamId = value;
            BodyColor = CharacterAvatar.ResolveTeamColor(_teamId);
        }
    }

    [Export]
    public Color BodyColor
    {
        get => _bodyColor;
        set
        {
            _bodyColor = value;
            _avatar?.SetBaseColor(_bodyColor);
        }
    }

    public PlayerControlBinding ControlBinding =>
        _controlBinding ?? GetNode<PlayerControlBinding>("ControlBinding");

    public int OwnerPeerId => ControlBinding.OwnerPeerId;
    public bool IsLocalOwner => ControlBinding.IsLocalOwner;

    public bool IsOwnedAndConnectedBy(int peerId)
    {
        return peerId > 0
            && ControlBinding.OwnerPeerId == peerId
            && ControlBinding.IsOwnerConnected;
    }

    public bool IsAlive => _healthService?.IsAlive == true;
    public int MaximumHealth => _healthService?.MaximumHealth
        ?? CharacterConfiguration.DefaultMaximumHealth;
    public CharacterInventory Inventory => _inventory ?? GetNode<CharacterInventory>("Inventory");
    public CharacterAim Aim => _aim ?? GetNode<CharacterAim>("Inventory/AimOrigin");
    public bool IsCameraActive => _localView?.IsCameraActive == true;

    public bool IsLocalInputSuspended => _inputBlockers != CharacterInputBlocker.None;

    public bool IsInputBlockedBy(CharacterInputBlocker blocker)
    {
        return blocker != CharacterInputBlocker.None
            && (_inputBlockers & blocker) != CharacterInputBlocker.None;
    }

    public void SetLocalInputBlocked(CharacterInputBlocker blocker, bool blocked)
    {
        if (blocker == CharacterInputBlocker.None)
        {
            return;
        }

        CharacterInputBlocker next = blocked
            ? _inputBlockers | blocker
            : _inputBlockers & ~blocker;
        if (next == _inputBlockers)
        {
            return;
        }

        bool wasSuspended = IsLocalInputSuspended;
        _inputBlockers = next;
        bool isSuspended = IsLocalInputSuspended;
        if (wasSuspended != isSuspended)
        {
            _inputAdapter?.SetInputSuspended(isSuspended);
        }
    }

    private bool _avatarHealthLabelVisible = true;

    public void SetAvatarHealthLabelVisible(bool visible)
    {
        _avatarHealthLabelVisible = visible;
        _avatar?.SetHealthLabelVisible(visible);
    }

    /// <summary>
    /// Conservative world-space radius derived from the Character collision shape.
    /// </summary>
    public float VisibilityBoundsRadius
    {
        get
        {
            CollisionShape2D? collisionShape = ResolveCollisionShape();
            if (collisionShape?.Shape is not Shape2D shape)
            {
                return 0.0f;
            }

            Vector2 scale = collisionShape.GlobalScale;
            float maximumScale = Mathf.Max(Mathf.Abs(scale.X), Mathf.Abs(scale.Y));
            if (shape is CircleShape2D circle)
            {
                return circle.Radius * maximumScale;
            }

            return shape.GetRect().Size.Length() * 0.5f * maximumScale;
        }
    }

    public event Action<CharacterController, Vector2, float>? InputUpdated;
    public event Action<CharacterController, long, float>? ShotRequested;
    public event Action<CharacterController, long, float>? MeleeAttackRequested;
    public event Action<CharacterController, bool>? InteractUpdated;
    public event Action<CharacterController, string>? InventoryItemSelectionRequested;
    public event Action<CharacterController>? InventoryChanged;
    public event Action<CharacterController>? InventoryContentChanged;
    public event Action<CharacterController, int, bool>? ReplicationVisibilityChanged;
    public event Action<CharacterController>? DropItemRequested;
    public event Action<CharacterController>? Eliminated;
    public event Action<CharacterController, DamageInfo>? EliminatedBy;
    public event Action<CharacterController, bool>? CameraActiveChanged;

    public override void _Ready()
    {
        _controlBinding = GetNode<PlayerControlBinding>("ControlBinding");
        _collisionShape = ResolveCollisionShape();
        _visibilitySynchronizer = ResolveVisibilitySynchronizer();
        _movement = GetNode<CharacterMovement>("Movement");
        _inventory = GetNode<CharacterInventory>("Inventory");
        _aim = GetNode<CharacterAim>("Inventory/AimOrigin");
        _health = GetNode<CharacterHealth>("Health");
        _avatar = GetNode<CharacterAvatar>("Avatar");
        _avatar.SetHealthLabelVisible(_avatarHealthLabelVisible);
        _inputAdapter = GetNode<PlayerInputAdapter>("PlayerInput");
        _localView = GetNode<PlayerLocalViewAdapter>("LocalView");
        _inputAdapter.SetInputSuspended(IsLocalInputSuspended);
        _simulation = GetNode<CharacterSimulationAdapter>("Simulation");
        _physics = GetNode<CharacterPhysicsAdapter>("Physics");

        _movement.Initialize(this);
        CharacterHealthService healthService = new(
            new CharacterState(new CharacterConfiguration(_health.MaximumHealth)));
        ArmorService armorService = new();
        _healthService = healthService;
        _damageService = new CharacterDamageService(armorService, healthService);
        _runtime = new CharacterRuntime(healthService, _movement);
        healthService.HealthChanged += OnHealthServiceChanged;
        healthService.Depleted += OnCharacterDepleted;

        _health.HealthValueChanged += OnHealthChanged;
        _health.Initialize(this);
        _inventory.Initialize(this);
        _weaponActions = new CharacterWeaponActions(_inventory);
        _meleeActions = new CharacterMeleeActions(_inventory);
        _inventory.InventoryChanged += OnInventoryChanged;
        _inventory.ContentChanged += OnInventoryContentChanged;

        _inputAdapter.MovementUpdated += OnLocalMovementUpdated;
        _inputAdapter.ShotRequested += OnLocalShotRequested;
        _inputAdapter.MeleeAttackRequested += OnLocalMeleeAttackRequested;
        _inputAdapter.InteractUpdated += OnLocalInteractUpdated;
        _inputAdapter.InventoryItemSelectionRequested += OnLocalInventoryItemSelectionRequested;
        _inputAdapter.DropItemRequested += OnLocalDropItemRequested;
        _localView.CameraActiveChanged += OnCameraActiveChanged;
        OnCameraActiveChanged(_localView.IsCameraActive);

        _avatar.SetBaseColor(BodyColor);
        OnHealthChanged(_health.CurrentHealth, _health.MaximumHealth);
    }

    public void ReceiveMovementCommand(Vector2 localDirection, float targetRotation)
    {
        if (_sessionStopping)
        {
            return;
        }

        _runtime?.ReceiveMovement(new CharacterMovementCommand(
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

    /// <summary>
    /// Changes this process's rendered Character subtree visibility only; physics and replication are untouched.
    /// </summary>
    public void SetLocalCharacterVisible(bool visible)
    {
        if (Visible != visible)
        {
            Visible = visible;
        }
    }

    /// <summary>
    /// Changes MultiplayerSynchronizer visibility for one remote peer.
    /// </summary>
    public void SetReplicationVisibility(int peerId, bool visible)
    {
        if (peerId <= 0)
        {
            return;
        }

        MultiplayerSynchronizer? synchronizer = ResolveVisibilitySynchronizer();
        if (synchronizer is null || synchronizer.GetVisibilityFor(peerId) == visible)
        {
            return;
        }

        synchronizer.SetVisibilityFor(peerId, visible);
        ReplicationVisibilityChanged?.Invoke(this, peerId, visible);
    }

    public bool IsReplicationVisibleTo(int peerId)
    {
        if (peerId <= 0)
        {
            return false;
        }

        if (ControlBinding.OwnerPeerId == peerId)
        {
            return true;
        }

        return ResolveVisibilitySynchronizer()?.GetVisibilityFor(peerId) == true;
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
        _weaponActions?.ResetForRound();
        _meleeActions?.ResetForRound();
        _runtime?.ResetMovement(0.0f);
        _healthService?.Restore();
    }

    public bool IsSelectedWeaponAutomatic => _weaponActions?.IsSelectedAutomatic == true;

    public bool IsSelectedWeaponFirearm
    {
        get => _inventory is not null
            && _inventory.TryGetRuntime(_inventory.SelectedItemInstanceId, out IInventoryItemRuntime? runtime)
            && runtime is IFirearmAction;
    }

    public bool IsSelectedWeaponMelee => _meleeActions?.HasSelectedMeleeAction == true;

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        return _weaponActions?.PredictShot(shotId, origin, direction) == true;
    }

    public ShotResult ResolveAuthoritativeShot(float aimRotation)
    {
        return ResolveAuthoritativeShot(aimRotation, sourceMatchPlayerId: 0);
    }

    public ShotResult ResolveAuthoritativeShot(float aimRotation, int sourceMatchPlayerId)
    {
        if (_aim is null || _weaponActions is null)
        {
            return ShotResult.NotFired;
        }

        return _weaponActions.ResolveAuthoritativeShot(
            _aim.GetOrigin(),
            _aim.GetDirection(aimRotation),
            sourceMatchPlayerId);
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        _weaponActions?.ConfirmShot(shotId, result);
    }

    public Vector2 GetShotOrigin()
    {
        return _aim?.GetOrigin() ?? GlobalPosition;
    }

    public void ShowRemoteShot(string weaponInstanceId, Vector2 origin, ShotResult result)
    {
        _weaponActions?.ShowRemoteShot(weaponInstanceId, origin, result);
    }

    public void RejectShot(long shotId)
    {
        _weaponActions?.RejectShot(shotId);
    }

    public bool PredictMeleeAttack(long attackId, Vector2 origin, Vector2 direction)
    {
        return _meleeActions?.PredictAttack(attackId, origin, direction) == true;
    }

    public CharacterMeleeAttackResolution ResolveAuthoritativeMeleeAttack(
        float aimRotation,
        int sourceMatchPlayerId)
    {
        string weaponInstanceId = Inventory.SelectedItemInstanceId;
        Vector2 origin = GetMeleeAttackOrigin();
        MeleeAttackResult result = _meleeActions is null
            ? MeleeAttackResult.NotPerformed
            : _meleeActions.ResolveAuthoritativeAttack(
                origin,
                GetMeleeAttackDirection(aimRotation),
                sourceMatchPlayerId);

        return new CharacterMeleeAttackResolution(weaponInstanceId, origin, result);
    }

    public void ConfirmMeleeAttack(long attackId, MeleeAttackResult result)
    {
        _meleeActions?.ConfirmAttack(attackId, result);
    }

    public Vector2 GetMeleeAttackOrigin()
    {
        return _aim?.GetOrigin() ?? GlobalPosition;
    }

    public Vector2 GetMeleeAttackDirection(float aimRotation)
    {
        return _aim?.GetDirection(aimRotation) ?? Vector2.Up.Rotated(aimRotation);
    }

    public void ShowRemoteMeleeAttack(string weaponInstanceId, Vector2 origin, MeleeAttackResult result)
    {
        _meleeActions?.ShowRemoteAttack(weaponInstanceId, origin, result);
    }

    public void RejectMeleeAttack(long attackId)
    {
        _meleeActions?.RejectAttack(attackId);
    }

    public DamageApplicationResult TakeDamage(DamageInfo damageInfo)
    {
        if (_sessionStopping
            || (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer())
            || _damageService is null
            || _healthService is null)
        {
            return DamageApplicationResult.NotApplied(
                damageInfo.Amount,
                _healthService?.CurrentHealth ?? 0);
        }

        _health?.ReportDamageReceived(damageInfo);
        _pendingEliminationDamage = damageInfo;
        try
        {
            Vector2 localIncomingDirection = ResolveLocalIncomingDirection(damageInfo.HitDirection);
            return _damageService.ApplyDamage(new CharacterDamageCommand(
                damageInfo.Amount,
                localIncomingDirection.X,
                localIncomingDirection.Y));
        }
        finally
        {
            _pendingEliminationDamage = null;
        }
    }

    public void ApplyReplicatedHealth(int currentHealth)
    {
        _healthService?.SetCurrentHealth(currentHealth);
    }

    public void RestoreHealth()
    {
        _runtime?.ClearMovement();
        _healthService?.Restore();
    }

    public override void _ExitTree()
    {
        _weaponActions?.ResetForRound();
        _meleeActions?.ResetForRound();
        if (_health is not null)
        {
            _health.HealthValueChanged -= OnHealthChanged;
        }

        if (_inventory is not null)
        {
            _inventory.InventoryChanged -= OnInventoryChanged;
            _inventory.ContentChanged -= OnInventoryContentChanged;
        }

        if (_localView is not null)
        {
            _localView.CameraActiveChanged -= OnCameraActiveChanged;
        }

        if (_healthService is not null)
        {
            _healthService.HealthChanged -= OnHealthServiceChanged;
            _healthService.Depleted -= OnCharacterDepleted;
        }

        if (_inputAdapter is not null)
        {
            _inputAdapter.MovementUpdated -= OnLocalMovementUpdated;
            _inputAdapter.ShotRequested -= OnLocalShotRequested;
            _inputAdapter.MeleeAttackRequested -= OnLocalMeleeAttackRequested;
            _inputAdapter.InteractUpdated -= OnLocalInteractUpdated;
            _inputAdapter.InventoryItemSelectionRequested -= OnLocalInventoryItemSelectionRequested;
            _inputAdapter.DropItemRequested -= OnLocalDropItemRequested;
        }
    }

    private Vector2 ResolveLocalIncomingDirection(Vector2 hitDirection)
    {
        if (!float.IsFinite(hitDirection.X)
            || !float.IsFinite(hitDirection.Y)
            || hitDirection.IsZeroApprox())
        {
            return Vector2.Zero;
        }

        Vector2 localOrigin = ToLocal(GlobalPosition);
        Vector2 localSourcePoint = ToLocal(GlobalPosition - hitDirection);
        return localSourcePoint - localOrigin;
    }

    private CollisionShape2D? ResolveCollisionShape()
    {
        if (_collisionShape is not null && GodotObject.IsInstanceValid(_collisionShape))
        {
            return _collisionShape;
        }

        foreach (Node child in GetChildren())
        {
            if (child is CollisionShape2D collisionShape)
            {
                _collisionShape = collisionShape;
                break;
            }
        }

        return _collisionShape;
    }

    private MultiplayerSynchronizer? ResolveVisibilitySynchronizer()
    {
        if (_visibilitySynchronizer is not null
            && GodotObject.IsInstanceValid(_visibilitySynchronizer))
        {
            return _visibilitySynchronizer;
        }

        _visibilitySynchronizer = GetNodeOrNull<MultiplayerSynchronizer>("MultiplayerSynchronizer");
        return _visibilitySynchronizer;
    }

    private void OnCameraActiveChanged(bool active)
    {
        CameraActiveChanged?.Invoke(this, active);
    }

    private void OnHealthServiceChanged(int currentHealth, int maximumHealth)
    {
        _health?.PublishFromRuntime(currentHealth, maximumHealth);
    }

    private void OnHealthChanged(int currentHealth, int maximumHealth)
    {
        _avatar?.UpdateHealth(currentHealth, maximumHealth);

        bool alive = currentHealth > 0;
        _avatar?.SetAlive(alive);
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

    private void OnLocalMeleeAttackRequested(long attackId, float aimRotation)
    {
        MeleeAttackRequested?.Invoke(this, attackId, aimRotation);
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
        _weaponActions?.HandleInventoryChanged();
        _meleeActions?.HandleInventoryChanged();
        InventoryChanged?.Invoke(this);
    }

    private void OnInventoryContentChanged()
    {
        InventoryContentChanged?.Invoke(this);
    }

    private void OnLocalDropItemRequested()
    {
        DropItemRequested?.Invoke(this);
    }

    private void OnCharacterDepleted()
    {
        if (_sessionStopping)
        {
            return;
        }

        if (_pendingEliminationDamage is DamageInfo damageInfo)
        {
            EliminatedBy?.Invoke(this, damageInfo);
        }

        Eliminated?.Invoke(this);
    }
}
