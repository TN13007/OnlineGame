using Godot;

/// <summary>
/// Implements the prototype pistol's local hitscan behavior and temporary shot effects.
/// </summary>
public partial class Pistol : Node2D, IUsableItem
{
    private const int Damage = 1;
    private const float Range = 700.0f;
    private const float SmokeFadeDuration = 0.22f;
    private const float MuzzleFadeDuration = 0.085f;
    private const float ImpactFadeDuration = 0.14f;
    private const int SmokePointCount = 9;
    private const float SmokeWobble = 1.8f;

    private RayCast2D? _weaponRay;
    private Line2D? _weaponRayVisual;
    private Polygon2D? _muzzleFlash;
    private Polygon2D? _impactFlash;
    private PointLight2D? _muzzleLight;
    private PointLight2D? _impactLight;
    private AudioStreamPlayer2D? _shotAudio;
    private Tween? _shotVisualTween;
    private Tween? _impactVisualTween;
    private float _shotPhase;

    public override void _Ready()
    {
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _weaponRayVisual = GetNode<Line2D>("WeaponRayVisual");
        _muzzleFlash = GetNode<Polygon2D>("MuzzleFlash");
        _impactFlash = GetNode<Polygon2D>("ImpactFlash");
        _muzzleLight = GetNode<PointLight2D>("MuzzleLight");
        _impactLight = GetNode<PointLight2D>("ImpactLight");
        _shotAudio = GetNode<AudioStreamPlayer2D>("ShotAudio");

        _weaponRayVisual.Visible = false;
        _muzzleFlash.Visible = false;
        _impactFlash.Visible = false;
        _muzzleLight.Energy = 0.0f;
        _impactLight.Energy = 0.0f;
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
        if (_weaponRay is null
            || _weaponRayVisual is null
            || _muzzleFlash is null
            || direction.IsZeroApprox())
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
            else
            {
                ShowImpactVisuals(rayEnd, _weaponRay.GetCollisionNormal());
            }
        }

        ShowShotVisuals(origin, rayEnd, normalizedDirection);
    }

    private void ShowShotVisuals(Vector2 origin, Vector2 rayEnd, Vector2 direction)
    {
        if (_weaponRayVisual is null
            || _muzzleFlash is null
            || _muzzleLight is null)
        {
            return;
        }

        if (_shotVisualTween is not null && _shotVisualTween.IsValid())
        {
            _shotVisualTween.Kill();
        }

        DrawSmokeTrail(ToLocal(origin), ToLocal(rayEnd));

        _muzzleFlash.GlobalPosition = origin;
        _muzzleFlash.GlobalRotation = direction.Angle() + Mathf.Pi / 2.0f;
        _muzzleFlash.Scale = Vector2.One;
        _muzzleFlash.Modulate = Colors.White;
        _muzzleFlash.Visible = true;

        _muzzleLight.GlobalPosition = origin;
        _muzzleLight.Energy = 1.35f;

        _weaponRayVisual.Modulate = Colors.White;
        _weaponRayVisual.Visible = true;
        _shotAudio?.Play();

        _shotVisualTween = CreateTween().SetParallel(true);
        _shotVisualTween.TweenProperty(
            _weaponRayVisual,
            "modulate",
            new Color(1.0f, 1.0f, 1.0f, 0.0f),
            SmokeFadeDuration);
        _shotVisualTween.TweenProperty(
            _muzzleFlash,
            "modulate",
            new Color(1.0f, 1.0f, 1.0f, 0.0f),
            MuzzleFadeDuration);
        _shotVisualTween.TweenProperty(
            _muzzleFlash,
            "scale",
            new Vector2(0.35f, 0.6f),
            MuzzleFadeDuration);
        _shotVisualTween.TweenProperty(
            _muzzleLight,
            "energy",
            0.0f,
            MuzzleFadeDuration);

        _shotVisualTween.Chain().TweenCallback(Callable.From(HideShotVisuals));
    }

    private void DrawSmokeTrail(Vector2 start, Vector2 end)
    {
        if (_weaponRayVisual is null)
        {
            return;
        }

        _weaponRayVisual.ClearPoints();

        Vector2 segment = end - start;
        Vector2 perpendicular = segment.IsZeroApprox()
            ? Vector2.Zero
            : new Vector2(-segment.Y, segment.X).Normalized();

        _shotPhase += 0.83f;

        for (int i = 0; i < SmokePointCount; i++)
        {
            float progress = (float)i / (SmokePointCount - 1);
            float envelope = Mathf.Sin(progress * Mathf.Pi);
            float wobble = Mathf.Sin(progress * Mathf.Pi * 2.0f + _shotPhase)
                * SmokeWobble;

            Vector2 point = start.Lerp(end, progress)
                + perpendicular * (envelope * wobble);

            _weaponRayVisual.AddPoint(point);
        }
    }

    private void ShowImpactVisuals(Vector2 position, Vector2 normal)
    {
        if (_impactFlash is null || _impactLight is null)
        {
            return;
        }

        if (_impactVisualTween is not null && _impactVisualTween.IsValid())
        {
            _impactVisualTween.Kill();
        }

        _impactFlash.GlobalPosition = position;
        _impactFlash.GlobalRotation = normal.Angle();
        _impactFlash.Scale = new Vector2(0.65f, 0.65f);
        _impactFlash.Modulate = Colors.White;
        _impactFlash.Visible = true;

        _impactLight.GlobalPosition = position;
        _impactLight.Energy = 0.9f;

        _impactVisualTween = CreateTween().SetParallel(true);
        _impactVisualTween.TweenProperty(
            _impactFlash,
            "scale",
            new Vector2(1.45f, 1.45f),
            ImpactFadeDuration);
        _impactVisualTween.TweenProperty(
            _impactFlash,
            "modulate",
            new Color(1.0f, 1.0f, 1.0f, 0.0f),
            ImpactFadeDuration);
        _impactVisualTween.TweenProperty(
            _impactLight,
            "energy",
            0.0f,
            ImpactFadeDuration);
        _impactVisualTween.Chain().TweenCallback(Callable.From(HideImpactVisuals));
    }

    private void HideShotVisuals()
    {
        if (_weaponRayVisual is not null)
        {
            _weaponRayVisual.Visible = false;
        }

        if (_muzzleFlash is not null)
        {
            _muzzleFlash.Visible = false;
        }
    }

    private void HideImpactVisuals()
    {
        if (_impactFlash is not null)
        {
            _impactFlash.Visible = false;
        }
    }
}
