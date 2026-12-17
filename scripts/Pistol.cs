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
    }

    public void Initialize(CharacterBody2D owner)
    {
        if (_weaponRay is null)
        {
            GD.PushError($"WeaponRay is missing at {GetPath()}.");
            return;
        }

        _weaponRay.AddException(owner);
    }

    public void Use(Vector2 origin, Vector2 direction)
    {
        if (_weaponRay is null || _weaponRayVisual is null || direction.IsZeroApprox())
        {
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

            if (collider is IDamageable damageable)
            {
                damageable.TakeDamage(Damage);
            }
        }

        _weaponRayVisual.SetPointPosition(0, ToLocal(origin));
        _weaponRayVisual.SetPointPosition(1, ToLocal(rayEnd));
        _weaponRayVisual.Visible = true;
    }
}
