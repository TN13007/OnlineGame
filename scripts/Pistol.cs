using Godot;

/// <summary>
/// Implements the prototype pistol's local hitscan behavior and temporary shot effects.
/// </summary>
public partial class Pistol : Node2D, IUsableItem
{
    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "1, 10, 1, or_greater")]
    public int Damage { get; set; } = 1;

    [Export(PropertyHint.Range, "1, 2000, 1, or_greater")]
    public float Range { get; set; } = 700.0f;

    [Export(PropertyHint.Range, "0, 2, 0.01")]
    public float FireCooldown { get; set; } = 0.16f;

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float SpreadAngleDegrees { get; set; } = 1.5f;

    [ExportGroup("Visuals")]
    [Export(PropertyHint.Range, "0.01, 1, 0.01")]
    public float SmokeFadeDuration { get; set; } = 0.22f;

    [Export(PropertyHint.Range, "0.01, 1, 0.01")]
    public float MuzzleFadeDuration { get; set; } = 0.085f;

    [Export(PropertyHint.Range, "0.01, 1, 0.01")]
    public float ImpactFadeDuration { get; set; } = 0.14f;

    [Export(PropertyHint.Range, "2, 32, 1")]
    public int SmokePointCount { get; set; } = 9;

    [Export(PropertyHint.Range, "0, 5, 0.1")]
    public float SmokeWobble { get; set; } = 1.8f;

    [Export(PropertyHint.Range, "0, 5, 0.05")]
    public float MuzzleLightEnergy { get; set; } = 1.35f;

    [Export(PropertyHint.Range, "0, 5, 0.05")]
    public float ImpactLightEnergy { get; set; } = 0.9f;

    [Export(PropertyHint.Range, "0.1, 2, 0.05")]
    public float MinimumShotPitch { get; set; } = 0.96f;

    [Export(PropertyHint.Range, "0.1, 2, 0.05")]
    public float MaximumShotPitch { get; set; } = 1.04f;

    private RayCast2D? _weaponRay;
    private Line2D? _weaponRayVisual;
    private Polygon2D? _muzzleFlash;
    private Polygon2D? _impactFlash;
    private PointLight2D? _muzzleLight;
    private PointLight2D? _impactLight;
    private AudioStreamPlayer2D? _shotAudio;

    private Tween? _shotVisualTween;
    private Tween? _impactVisualTween;
    private CharacterBody2D? _pendingOwner;
    private bool _ownerExceptionApplied;
    private double _lastShotTime = -1000.0;
    private float _shotPhase;

    private Color _weaponRayBaseColor = Colors.White;
    private Color _muzzleBaseColor = Colors.White;
    private Color _impactBaseColor = Colors.White;

    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        _weaponRay = GetNode<RayCast2D>("WeaponRay");
        _weaponRayVisual = GetNode<Line2D>("WeaponRayVisual");
        _muzzleFlash = GetNode<Polygon2D>("MuzzleFlash");
        _impactFlash = GetNode<Polygon2D>("ImpactFlash");
        _muzzleLight = GetNode<PointLight2D>("MuzzleLight");
        _impactLight = GetNode<PointLight2D>("ImpactLight");
        _shotAudio = GetNode<AudioStreamPlayer2D>("ShotAudio");

        _weaponRay.Enabled = false;
        _weaponRay.TargetPosition = new Vector2(0.0f, -Mathf.Max(Range, 1.0f));

        _weaponRayBaseColor = _weaponRayVisual.Modulate;
        _muzzleBaseColor = _muzzleFlash.Modulate;
        _impactBaseColor = _impactFlash.Modulate;

        _weaponRayVisual.Visible = false;
        _muzzleFlash.Visible = false;
        _impactFlash.Visible = false;
        _muzzleLight.Energy = 0.0f;
        _impactLight.Energy = 0.0f;

        _rng.Randomize();
        TryApplyOwnerException();
    }

    public void Initialize(CharacterBody2D owner)
    {
        if (owner is null || !GodotObject.IsInstanceValid(owner))
        {
            GD.PushError($"Pistol.Initialize: owner is null or invalid at {GetPath()}.");
            return;
        }

        if (_ownerExceptionApplied && _pendingOwner != owner)
        {
            GD.PushError($"Pistol at {GetPath()} cannot change owner after initialization.");
            return;
        }

        _pendingOwner = owner;
        TryApplyOwnerException();
    }

    public bool CanUse()
    {
        double currentTime = Time.GetTicksMsec() * 0.001;
        return currentTime - _lastShotTime >= Mathf.Max(FireCooldown, 0.0f);
    }

    public ShotResult Use(Vector2 origin, Vector2 direction)
    {
        if (!CanUse()
            || direction.IsZeroApprox()
            || _weaponRay is null)
        {
            return ShotResult.NotFired;
        }

        Vector2 aimDirection = ApplySpread(direction.Normalized());
        ShotResult result = ResolveShot(origin, aimDirection);

        _lastShotTime = Time.GetTicksMsec() * 0.001;
        ShowShotVisuals(origin, result.HitPosition, aimDirection);

        if (result.Hit)
        {
            ShowImpactVisuals(result.HitPosition, result.HitNormal);
        }

        return result;
    }

    private void TryApplyOwnerException()
    {
        if (_ownerExceptionApplied
            || _pendingOwner is null
            || !GodotObject.IsInstanceValid(_pendingOwner)
            || _weaponRay is null)
        {
            return;
        }

        _weaponRay.AddException(_pendingOwner);
        _ownerExceptionApplied = true;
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

    private ShotResult ResolveShot(Vector2 origin, Vector2 direction)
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
                int damageAmount = Mathf.Max(Damage, 1);
                damageable.TakeDamage(new DamageInfo(
                    damageAmount,
                    _pendingOwner,
                    hitPosition,
                    hitNormal));
                damagedTarget = true;
            }
        }

        return new ShotResult(
            true,
            hit,
            damagedTarget,
            hitPosition,
            hitNormal,
            direction);
    }

    private void ShowShotVisuals(Vector2 origin, Vector2 rayEnd, Vector2 direction)
    {
        if (_weaponRayVisual is null
            || _muzzleFlash is null
            || _muzzleLight is null)
        {
            return;
        }

        _shotVisualTween?.Kill();

        DrawSmokeTrail(
            _weaponRayVisual.ToLocal(origin),
            _weaponRayVisual.ToLocal(rayEnd));

        _muzzleFlash.GlobalPosition = origin;
        _muzzleFlash.GlobalRotation = direction.Angle() + Mathf.Pi / 2.0f;
        _muzzleFlash.Scale = Vector2.One;
        _muzzleFlash.Modulate = _muzzleBaseColor;
        _muzzleFlash.Visible = true;

        _muzzleLight.GlobalPosition = origin;
        _muzzleLight.Energy = MuzzleLightEnergy;

        _weaponRayVisual.Modulate = _weaponRayBaseColor;
        _weaponRayVisual.Visible = true;

        if (_shotAudio is not null)
        {
            _shotAudio.Stop();
            float minimumPitch = Mathf.Min(MinimumShotPitch, MaximumShotPitch);
            float maximumPitch = Mathf.Max(MinimumShotPitch, MaximumShotPitch);
            _shotAudio.PitchScale = _rng.RandfRange(minimumPitch, maximumPitch);
            _shotAudio.Play();
        }

        _shotVisualTween = CreateTween().SetParallel(true);
        _shotVisualTween
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        _shotVisualTween.TweenProperty(
            _weaponRayVisual,
            "modulate",
            WithZeroAlpha(_weaponRayBaseColor),
            SmokeFadeDuration);
        _shotVisualTween.TweenProperty(
            _muzzleFlash,
            "modulate",
            WithZeroAlpha(_muzzleBaseColor),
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

        _shotPhase = Mathf.PosMod(_shotPhase + 0.83f, Mathf.Tau);

        int pointCount = Mathf.Max(SmokePointCount, 2);
        for (int i = 0; i < pointCount; i++)
        {
            float progress = (float)i / (pointCount - 1);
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

        _impactVisualTween?.Kill();

        _impactFlash.GlobalPosition = position;
        _impactFlash.GlobalRotation = normal.Angle();
        _impactFlash.Scale = new Vector2(0.65f, 0.65f);
        _impactFlash.Modulate = _impactBaseColor;
        _impactFlash.Visible = true;

        _impactLight.GlobalPosition = position;
        _impactLight.Energy = ImpactLightEnergy;

        _impactVisualTween = CreateTween().SetParallel(true);
        _impactVisualTween
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);

        _impactVisualTween.TweenProperty(
            _impactFlash,
            "scale",
            new Vector2(1.45f, 1.45f),
            ImpactFadeDuration);
        _impactVisualTween.TweenProperty(
            _impactFlash,
            "modulate",
            WithZeroAlpha(_impactBaseColor),
            ImpactFadeDuration);
        _impactVisualTween.TweenProperty(
            _impactLight,
            "energy",
            0.0f,
            ImpactFadeDuration);

        _impactVisualTween.Chain().TweenCallback(Callable.From(HideImpactVisuals));
    }

    private static Color WithZeroAlpha(Color color)
    {
        return new Color(color.R, color.G, color.B, 0.0f);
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

    public override void _ExitTree()
    {
        _shotVisualTween?.Kill();
        _impactVisualTween?.Kill();
    }
}
