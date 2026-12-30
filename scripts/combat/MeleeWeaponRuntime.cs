using Godot;

/// <summary>
/// Host-authoritative close-range melee runtime. Definition owns tuning; this Node owns
/// per-instance cooldown and the shape-cast query.
/// </summary>
public partial class MeleeWeaponRuntime : Node2D, IInventoryItemRuntime, ICharacterOwnedItemRuntime, IMeleeAction
{
    [Export]
    public MeleeWeaponDefinition? Definition { get; set; }

    [Export]
    public string InstanceId { get; set; } = string.Empty;

    public InventoryItemDefinition ItemDefinition => Definition!;

    private ShapeCast2D? _attackShape;
    private MeleeWeaponPresentation? _presentation;
    private CharacterBody2D? _owner;
    private double _lastAuthoritativeAttackTime = -1000.0;
    private double _lastPredictedAttackTime = -1000.0;
    private long _predictedAttackId;
    private Vector2 _predictedOrigin;
    private Vector2 _predictedDirection;
    private bool _hasValidDefinition;

    public override void _Ready()
    {
        _attackShape = GetNode<ShapeCast2D>("AttackShape");
        _presentation = GetNode<MeleeWeaponPresentation>("Presentation");
        _attackShape.Enabled = false;

        if (string.IsNullOrWhiteSpace(InstanceId))
        {
            GD.PushError("MeleeWeaponRuntime at " + GetPath() + " requires a stable InstanceId.");
            return;
        }

        if (Definition is null)
        {
            GD.PushError("MeleeWeaponRuntime at " + GetPath() + " requires a MeleeWeaponDefinition resource.");
            return;
        }

        if (!Definition.TryValidate(out string error))
        {
            GD.PushError("MeleeWeaponRuntime at " + GetPath() + " has an invalid definition: " + error);
            return;
        }

        _attackShape.Shape = new CircleShape2D { Radius = Definition.HitRadius };
        _attackShape.TargetPosition = Vector2.Right * Definition.Reach;
        _hasValidDefinition = true;
        ApplyOwnerConfiguration();
    }

    public void Initialize(CharacterBody2D owner)
    {
        if (owner is null || !GodotObject.IsInstanceValid(owner))
        {
            GD.PushError("MeleeWeaponRuntime.Initialize requires a valid Character owner.");
            return;
        }

        if (_owner is not null && _owner != owner)
        {
            GD.PushError("MeleeWeaponRuntime cannot change owner after initialization.");
            return;
        }

        _owner = owner;
        ApplyOwnerConfiguration();
    }

    public bool PredictAttack(long attackId, Vector2 origin, Vector2 direction)
    {
        if (!_hasValidDefinition
            || attackId <= 0
            || !IsFinite(origin)
            || !IsFinite(direction)
            || direction.IsZeroApprox())
        {
            return false;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (now - _lastPredictedAttackTime < Definition!.Cooldown)
        {
            return false;
        }

        _lastPredictedAttackTime = now;
        _predictedAttackId = attackId;
        _predictedOrigin = origin;
        _predictedDirection = direction.Normalized();
        _presentation?.ShowAttack(
            _predictedOrigin,
            _predictedDirection,
            Definition.Reach,
            _predictedOrigin + _predictedDirection * Definition.Reach,
            false);
        return true;
    }

    public MeleeAttackResult ResolveAuthoritativeAttack(
        Vector2 origin,
        Vector2 direction,
        int sourceMatchPlayerId)
    {
        if (!_hasValidDefinition
            || !Multiplayer.IsServer()
            || _owner is null
            || !GodotObject.IsInstanceValid(_owner)
            || !_owner.IsInsideTree()
            || _attackShape is null
            || !IsFinite(origin)
            || !IsFinite(direction)
            || direction.IsZeroApprox())
        {
            return MeleeAttackResult.NotPerformed;
        }

        double now = Time.GetTicksMsec() * 0.001;
        if (now - _lastAuthoritativeAttackTime < Definition!.Cooldown)
        {
            return MeleeAttackResult.NotPerformed;
        }

        Vector2 attackDirection = direction.Normalized();
        _attackShape.GlobalPosition = origin;
        _attackShape.GlobalRotation = attackDirection.Angle();
        _attackShape.TargetPosition = Vector2.Right * Definition.Reach;
        _attackShape.ForceShapecastUpdate();

        bool hit = false;
        bool damagedTarget = false;
        Vector2 hitPosition = origin + attackDirection * Definition.Reach;
        Vector2 hitNormal = -attackDirection;
        GodotObject? closestCollider = null;
        float closestDistance = float.MaxValue;
        int closestIndex = -1;

        for (int index = 0; index < _attackShape.GetCollisionCount(); index++)
        {
            GodotObject? collider = _attackShape.GetCollider(index);
            if (collider is null || !GodotObject.IsInstanceValid(collider))
            {
                continue;
            }

            Vector2 collisionPoint = _attackShape.GetCollisionPoint(index);
            float distance = (collisionPoint - origin).Dot(attackDirection);
            if (distance < -Definition.HitRadius || distance >= closestDistance)
            {
                continue;
            }

            closestDistance = Mathf.Max(distance, 0.0f);
            closestCollider = collider;
            closestIndex = index;
        }

        if (closestCollider is not null && closestIndex >= 0)
        {
            hit = true;
            hitPosition = _attackShape.GetCollisionPoint(closestIndex);
            hitNormal = _attackShape.GetCollisionNormal(closestIndex);
            if (hitNormal.IsZeroApprox())
            {
                hitNormal = -attackDirection;
            }

            if (closestCollider is IDamageable damageable)
            {
                DamageApplicationResult damageResult = damageable.TakeDamage(new DamageInfo(
                    Definition.Damage,
                    _owner,
                    hitPosition,
                    hitNormal,
                    sourceMatchPlayerId,
                    Definition.ItemId,
                    attackDirection));
                damagedTarget = damageResult.WasApplied;
            }
        }

        _lastAuthoritativeAttackTime = now;
        return new MeleeAttackResult(
            true,
            hit,
            damagedTarget,
            hitPosition,
            hitNormal,
            attackDirection);
    }

    public void ConfirmAttack(long attackId, MeleeAttackResult result)
    {
        if (_predictedAttackId != attackId)
        {
            return;
        }

        _predictedAttackId = 0;
        _presentation?.ShowAttack(
            _predictedOrigin,
            _predictedDirection,
            Definition?.Reach ?? 0.0f,
            result.HitPosition,
            result.Hit);
    }

    public void ShowRemoteAttack(Vector2 origin, MeleeAttackResult result)
    {
        if (!_hasValidDefinition)
        {
            return;
        }

        _presentation?.ShowAttack(
            origin,
            result.Direction,
            Definition!.Reach,
            result.HitPosition,
            result.Hit);
    }

    public void RejectAttack(long attackId)
    {
        if (_predictedAttackId != attackId)
        {
            return;
        }

        _predictedAttackId = 0;
        _presentation?.CancelAttack();
    }

    private void ApplyOwnerConfiguration()
    {
        if (_owner is null || _attackShape is null)
        {
            return;
        }

        _attackShape.ClearExceptions();
        _attackShape.AddException(_owner);
        _attackShape.CollisionMask = _owner.CollisionMask | _owner.CollisionLayer;
    }

    private static bool IsFinite(Vector2 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
