using Godot;

/// <summary>
/// Implements the prototype pistol's local hitscan behavior and shot trace.
/// </summary>
public partial class Pistol : Node2D, IUsableItem
{
    private const int Damage = 1;
    private const float Range = 700.0f;

    private RayCast2D? _weaponRay;
    private Line2D? _weaponRayVisual;

    public override void _Ready()
    {
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _weaponRayVisual = GetNode<Line2D>("WeaponRayVisual");
        _weaponRayVisual.Visible = false;
        GD.Print($"[Pistol] Ready: ray={_weaponRay.GetPath()}, enabled={_weaponRay.Enabled}, collision_mask={_weaponRay.CollisionMask}, visual={_weaponRayVisual.GetPath()}.");
    }

    public void Initialize(CharacterBody2D owner)
    {
        if (_weaponRay is null)
        {
            GD.PushError($"[Pistol] Cannot initialize: WeaponRay is missing at {GetPath()}.");
            return;
        }

        _weaponRay.AddException(owner);
        GD.Print($"[Pistol] Initialized for owner={owner.GetPath()}, owner_collision_layer={owner.CollisionLayer}, ray_excludes_owner={_weaponRay.GetCollider() != owner}.");
    }

    public void Use(Vector2 origin, Vector2 direction)
    {
        if (_weaponRay is null || _weaponRayVisual is null || direction.IsZeroApprox())
        {
            GD.PushWarning($"[Pistol] Shot aborted: ray_missing={_weaponRay is null}, visual_missing={_weaponRayVisual is null}, direction_zero={direction.IsZeroApprox()}.");
            return;
        }

        Vector2 normalizedDirection = direction.Normalized();
        _weaponRay.GlobalPosition = origin;
        _weaponRay.GlobalRotation = normalizedDirection.Angle() + Mathf.Pi / 2.0f;
        _weaponRay.TargetPosition = new Vector2(0.0f, -Range);
        _weaponRay.ForceRaycastUpdate();

        Vector2 rayEnd = origin + normalizedDirection * Range;

        if (_weaponRay.IsColliding())
        {
            GodotObject? collider = _weaponRay.GetCollider();
            rayEnd = _weaponRay.GetCollisionPoint();

            if (collider is CollisionObject2D collisionObject)
            {
                GD.Print($"[Pistol] Hit: collider={collisionObject.GetPath()}, type={collisionObject.GetClass()}, layer={collisionObject.CollisionLayer}, point={rayEnd}.");

                if (collisionObject is Node2D hitNode)
                {
                    PlayerHealth? targetHealth = hitNode.GetNodeOrNull<PlayerHealth>("Health");
                    GD.Print($"[Pistol] Health lookup: target={hitNode.GetPath()}, found={targetHealth is not null}.");

                    targetHealth?.TakeDamage(Damage);
                }
            }
            else
            {
                GD.Print($"[Pistol] Hit non-CollisionObject collider: {collider?.GetClass() ?? "null"}.");
            }
        }
        else
        {
            GD.Print($"[Pistol] No hit: origin={origin}, direction={normalizedDirection}, ray_global_rotation={_weaponRay.GlobalRotation}, target={_weaponRay.TargetPosition}, collision_mask={_weaponRay.CollisionMask}.");
        }

        _weaponRayVisual.SetPointPosition(0, ToLocal(origin));
        _weaponRayVisual.SetPointPosition(1, ToLocal(rayEnd));
        _weaponRayVisual.Visible = true;
        GD.Print($"[Pistol] Trace shown: from={origin} to={rayEnd}.");
    }
}
