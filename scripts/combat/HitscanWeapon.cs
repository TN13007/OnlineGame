using Godot;

/// <summary>
/// Configurable Host-authoritative hitscan firearm. Each weapon scene supplies its own
/// item identity and handling values; presentation remains a separate child component.
/// </summary>
public partial class HitscanWeapon : Node2D, IUsableItem
{
    [ExportGroup("Identity")]
    [Export]
    public string ItemId { get; set; } = "pistol";

    [Export]
    public string DisplayName { get; set; } = "Pistol";

    [Export]
    public bool IsAutomatic { get; set; }

    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "1, 10, 1, or_greater")]
    public int Damage { get; set; } = 1;

    [Export(PropertyHint.Range, "1, 2000, 1, or_greater")]
    public float Range { get; set; } = 700.0f;

    [Export(PropertyHint.Range, "0, 2, 0.01")]
    public float FireCooldown { get; set; } = 0.16f;

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float SpreadAngleDegrees { get; set; } = 1.5f;

    private RayCast2D? _weaponRay;
    private WeaponPresentation? _presentation;
    private CharacterBody2D? _owner;
    private double _lastAuthoritativeShotTime = -1000.0;
    private double _lastPredictedShotTime = -1000.0;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _presentation = GetNode<WeaponPresentation>("Presentation");
        _weaponRay.Enabled = false;
        _weaponRay.TargetPosition = new Vector2(0.0f, -Mathf.Max(Range, 1.0f));
        _rng.Randomize();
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
        if (direction.IsZeroApprox() || !IsFinite(direction) || !IsFinite(origin))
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

    public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction)
    {
        if (!Multiplayer.IsServer()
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

        Vector2 shotDirection = ApplySpread(direction.Normalized());
        ShotResult result = ResolveHit(origin, shotDirection);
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

    private Vector2 ApplySpread(Vector2 direction)
    {
        float spread = Mathf.Clamp(SpreadAngleDegrees, 0.0f, 180.0f);
        if (spread <= 0.0f)
        {
            return direction;
        }

        float halfRadians = Mathf.DegToRad(spread) * 0.5f;
        return direction.Rotated(_rng.RandfRange(-halfRadians, halfRadians));
    }

    private ShotResult ResolveHit(Vector2 origin, Vector2 direction)
    {
        if (_weaponRay is null)
        {
            return ShotResult.NotFired;
        }

        float shotRange = Mathf.Max(Range, 1.0f);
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
                damageable.TakeDamage(new DamageInfo(
                    Mathf.Max(Damage, 1),
                    _owner,
                    hitPosition,
                    hitNormal));
                damagedTarget = true;
            }
        }

        return new ShotResult(true, hit, damagedTarget, hitPosition, hitNormal, direction);
    }

    private static bool IsFinite(Vector2 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
