using Godot;

/// <summary>
/// Host-authoritative hitscan runtime. Authored firing values come from
/// FirearmDefinition; presentation remains a separate child component.
/// </summary>
public partial class HitscanWeapon : Node2D, IInventoryItemRuntime, ICharacterOwnedItemRuntime, IFirearmAction
{
    // Keep aligned with CharacterConfiguration.DefaultMoveSpeed; full-speed movement applies the authored maximum penalty.
    private const float MovementReferenceSpeed = 240.0f;
    [Export]
    public FirearmDefinition? Definition { get; set; }

    [Export]
    public string InstanceId { get; set; } = string.Empty;

    public InventoryItemDefinition ItemDefinition => Definition!;
    public string ItemId => Definition?.ItemId ?? string.Empty;
    public string DisplayName => Definition?.DisplayName ?? string.Empty;
    public bool IsAutomatic => Definition?.IsAutomatic == true;
    public int Damage => Definition?.Damage ?? 0;
    public float Range => Definition?.Range ?? 0.0f;
    public float FireCooldown => Definition?.FireCooldown ?? 0.0f;
    public float SpreadAngleDegrees => Definition?.SpreadAngleDegrees ?? 0.0f;

    private RayCast2D? _weaponRay;
    private WeaponPresentation? _presentation;
    private CharacterBody2D? _owner;
    private double _lastAuthoritativeShotTime = -1000.0;
    private double _lastPredictedShotTime = -1000.0;
    private readonly RandomNumberGenerator _rng = new();
    private float _currentRecoilDegrees;
    private double _lastRecoilUpdateTime;
    private bool _hasValidDefinition;

    public override void _Ready()
    {
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _presentation = GetNode<WeaponPresentation>("Presentation");
        _weaponRay.Enabled = false;
        _rng.Randomize();

        if (string.IsNullOrWhiteSpace(InstanceId))
        {
            GD.PushError($"HitscanWeapon at {GetPath()} requires a stable InstanceId.");
            return;
        }

        if (Definition is null)
        {
            GD.PushError($"HitscanWeapon at {GetPath()} requires a FirearmDefinition resource.");
            return;
        }

        if (!Definition.TryValidate(out string error))
        {
            GD.PushError($"HitscanWeapon at {GetPath()} has an invalid FirearmDefinition: {error}");
            return;
        }

        _hasValidDefinition = true;
        _presentation.Configure(
            Definition.PresentationTint,
            Definition.ShotSound,
            Definition.ShotPitchScale);
        _weaponRay.TargetPosition = new Vector2(0.0f, -Definition.Range);
        ApplyOwnerException();
    }

    public void Initialize(CharacterBody2D owner)
    {
        if (owner is null || !GodotObject.IsInstanceValid(owner))
        {
            GD.PushError($"HitscanWeapon.Initialize: owner is null or invalid at {GetPath()}.");
            return;
        }

        if (_owner is not null && _owner != owner)
        {
            GD.PushError($"Weapon at {GetPath()} cannot change owner after initialization.");
            return;
        }

        _owner = owner;
        ApplyOwnerException();
    }

    public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
    {
        if (!_hasValidDefinition
            || direction.IsZeroApprox()
            || !IsFinite(direction)
            || !IsFinite(origin))
        {
            return false;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (now - _lastPredictedShotTime < Mathf.Max(FireCooldown, 0.0f))
        {
            return false;
        }

        _lastPredictedShotTime = now;
        _presentation?.PredictShot(shotId, origin, direction.Normalized(), Mathf.Max(Range, 1.0f));
        return true;
    }

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction, int sourceMatchPlayerId)
    {
        if (!_hasValidDefinition
            || !Multiplayer.IsServer()
            || _weaponRay is null
            || direction.IsZeroApprox()
            || !IsFinite(direction)
            || !IsFinite(origin))
        {
            return ShotResult.NotFired;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (now - _lastAuthoritativeShotTime < Mathf.Max(FireCooldown, 0.0f))
        {
            return ShotResult.NotFired;
        }

        Vector2 shotDirection = ApplySpread(direction.Normalized(), now);
        ShotResult result = ResolveHit(origin, shotDirection, sourceMatchPlayerId);
        _lastAuthoritativeShotTime = now;
        return result;
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        _presentation?.ConfirmShot(shotId, result);
    }

    public void ShowRemoteShot(Vector2 origin, ShotResult result)
    {
        _presentation?.ShowRemoteShot(origin, result);
    }

    public void RejectShot(long shotId)
    {
        _presentation?.RejectShot(shotId);
    }

    private void ApplyOwnerException()
    {
        if (_owner is null || _weaponRay is null)
        {
            return;
        }

        _weaponRay.AddException(_owner);
    }

    private Vector2 ApplySpread(Vector2 direction, double now)
    {
        FirearmDefinition definition = Definition!;
        if (_lastRecoilUpdateTime > 0.0)
        {
            float elapsed = Mathf.Max((float)(now - _lastRecoilUpdateTime), 0.0f);
            _currentRecoilDegrees = Mathf.Max(
                0.0f,
                _currentRecoilDegrees - definition.RecoilRecoveryDegreesPerSecond * elapsed);
        }

        float movementRatio = _owner is null
            ? 0.0f
            : Mathf.Clamp(_owner.Velocity.Length() / MovementReferenceSpeed, 0.0f, 1.0f);
        float spread = Mathf.Clamp(
            definition.SpreadAngleDegrees
                + _currentRecoilDegrees
                + definition.MovementSpreadDegrees * movementRatio,
            0.0f,
            180.0f);

        _currentRecoilDegrees = Mathf.Min(
            definition.MaximumRecoilDegrees,
            _currentRecoilDegrees + definition.RecoilPerShotDegrees);
        _lastRecoilUpdateTime = now;

        if (spread <= 0.0f)
        {
            return direction;
        }

        float halfRadians = Mathf.DegToRad(spread) * 0.5f;
        return direction.Rotated(_rng.RandfRange(-halfRadians, halfRadians));
    }

    private ShotResult ResolveHit(Vector2 origin, Vector2 direction, int sourceMatchPlayerId)
    {
        if (_weaponRay is null)
        {
            return ShotResult.NotFired;
        }

        float shotRange = Definition!.Range;
        _weaponRay.GlobalPosition = origin;
        _weaponRay.GlobalRotation = direction.Angle() + Mathf.Pi / 2.0f;
        _weaponRay.TargetPosition = new Vector2(0.0f, -shotRange);
        _weaponRay.ForceRaycastUpdate();

        Vector2 hitPosition = origin + direction * shotRange;
        Vector2 hitNormal = -direction;
        bool hit = false;
        bool damagedTarget = false;

        if (_weaponRay.IsColliding())
        {
            hit = true;
            hitPosition = _weaponRay.GetCollisionPoint();
            hitNormal = _weaponRay.GetCollisionNormal();

            if (_weaponRay.GetCollider() is IDamageable damageable)
            {
                DamageApplicationResult damageResult = damageable.TakeDamage(new DamageInfo(
                    Definition!.Damage,
                    _owner,
                    hitPosition,
                    hitNormal,
                    sourceMatchPlayerId,
                    Definition!.ItemId,
                    direction));
                damagedTarget = damageResult.WasApplied;
            }
        }

        return new ShotResult(true, hit, damagedTarget, hitPosition, hitNormal, direction);
    }

    private static bool IsFinite(Vector2 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
