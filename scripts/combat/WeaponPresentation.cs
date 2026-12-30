using Godot;

/// <summary>
/// Owns a firearm's local muzzle, tracer, impact and audio presentation.
/// </summary>
public partial class WeaponPresentation : Node2D
{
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

    private Line2D? _weaponRayVisual;
    private Polygon2D? _muzzleFlash;
    private Polygon2D? _impactFlash;
    private PointLight2D? _muzzleLight;
    private PointLight2D? _impactLight;
    private AudioStreamPlayer2D? _shotAudio;
    private Tween? _shotVisualTween;
    private Tween? _impactVisualTween;
    private long _predictedShotId = -1;
    private Vector2 _predictedOrigin;
    private bool _hasPredictedShot;
    private float _shotPhase;
    private Color _weaponRayBaseColor = Colors.White;
    private Color _muzzleBaseColor = Colors.White;
    private Color _impactBaseColor = Colors.White;
    private Color _weaponRayOriginalColor = Colors.White;
    private Color _muzzleOriginalColor = Colors.White;
    private Color _impactOriginalColor = Colors.White;
    private Color _muzzleLightOriginalColor = Colors.White;
    private Color _impactLightOriginalColor = Colors.White;
    private Color _presentationTint = Colors.White;
    private float _shotPitchScale = 1.0f;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        _weaponRayVisual = GetNode<Line2D>("WeaponRayVisual");
        _muzzleFlash = GetNode<Polygon2D>("MuzzleFlash");
        _impactFlash = GetNode<Polygon2D>("ImpactFlash");
        _muzzleLight = GetNode<PointLight2D>("MuzzleLight");
        _impactLight = GetNode<PointLight2D>("ImpactLight");
        _shotAudio = GetNode<AudioStreamPlayer2D>("ShotAudio");

        _weaponRayOriginalColor = _weaponRayVisual.Modulate;
        _muzzleOriginalColor = _muzzleFlash.Modulate;
        _impactOriginalColor = _impactFlash.Modulate;
        _muzzleLightOriginalColor = _muzzleLight.Color;
        _impactLightOriginalColor = _impactLight.Color;
        ApplyTint();
        _weaponRayVisual.Visible = false;
        _muzzleFlash.Visible = false;
        _impactFlash.Visible = false;
        _muzzleLight.Energy = 0.0f;
        _impactLight.Energy = 0.0f;
        _rng.Randomize();
    }

    public void Configure(Color tint, AudioStream? shotSound, float pitchScale)
    {
        _presentationTint = tint;
        _shotPitchScale = Mathf.Clamp(pitchScale, 0.1f, 2.0f);
        if (_shotAudio is not null && shotSound is not null)
        {
            _shotAudio.Stream = shotSound;
        }

        ApplyTint();
    }

    public void PredictShot(long shotId, Vector2 origin, Vector2 direction, float range)
    {
        _predictedShotId = shotId;
        _predictedOrigin = origin;
        _hasPredictedShot = true;
        ShowShotVisuals(origin, origin + direction * range, direction, true);
    }

    public void ConfirmShot(long shotId, ShotResult result)
    {
        if (_hasPredictedShot && _predictedShotId == shotId)
        {
            _hasPredictedShot = false;
            if (_weaponRayVisual is not null)
            {
                DrawSmokeTrail(
                    _weaponRayVisual.ToLocal(_predictedOrigin),
                    _weaponRayVisual.ToLocal(result.HitPosition));
            }
        }

        if (result.Hit)
        {
            ShowImpactVisuals(result.HitPosition, result.HitNormal);
        }
    }

    public void RejectShot(long shotId)
    {
        if (!_hasPredictedShot || _predictedShotId != shotId)
        {
            return;
        }

        _hasPredictedShot = false;
        _shotVisualTween?.Kill();
        HideShotVisuals();
    }

    public void ShowRemoteShot(Vector2 origin, ShotResult result)
    {
        ShowShotVisuals(origin, result.HitPosition, result.Direction, true);
        if (result.Hit)
        {
            ShowImpactVisuals(result.HitPosition, result.HitNormal);
        }
    }

    private void ShowShotVisuals(Vector2 origin, Vector2 rayEnd, Vector2 direction, bool playAudio)
    {
        if (_weaponRayVisual is null || _muzzleFlash is null || _muzzleLight is null)
        {
            return;
        }

        _shotVisualTween?.Kill();
        DrawSmokeTrail(_weaponRayVisual.ToLocal(origin), _weaponRayVisual.ToLocal(rayEnd));

        _muzzleFlash.GlobalPosition = origin;
        _muzzleFlash.GlobalRotation = direction.Angle() + Mathf.Pi / 2.0f;
        _muzzleFlash.Scale = Vector2.One;
        _muzzleFlash.Modulate = _muzzleBaseColor;
        _muzzleFlash.Visible = true;
        _muzzleLight.GlobalPosition = origin;
        _muzzleLight.Energy = MuzzleLightEnergy;
        _weaponRayVisual.Modulate = _weaponRayBaseColor;
        _weaponRayVisual.Visible = true;

        if (playAudio && _shotAudio is not null)
        {
            _shotAudio.Stop();
            float minimumPitch = Mathf.Min(MinimumShotPitch, MaximumShotPitch);
            float maximumPitch = Mathf.Max(MinimumShotPitch, MaximumShotPitch);
            _shotAudio.PitchScale = _rng.RandfRange(minimumPitch, maximumPitch) * _shotPitchScale;
            _shotAudio.Play();
        }

        _shotVisualTween = CreateTween().SetParallel(true);
        _shotVisualTween.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _shotVisualTween.TweenProperty(_weaponRayVisual, "modulate", WithZeroAlpha(_weaponRayBaseColor), SmokeFadeDuration);
        _shotVisualTween.TweenProperty(_muzzleFlash, "modulate", WithZeroAlpha(_muzzleBaseColor), MuzzleFadeDuration);
        _shotVisualTween.TweenProperty(_muzzleFlash, "scale", new Vector2(0.35f, 0.6f), MuzzleFadeDuration);
        _shotVisualTween.TweenProperty(_muzzleLight, "energy", 0.0f, MuzzleFadeDuration);
        _shotVisualTween.Chain().TweenCallback(Callable.From(HideShotVisuals));
    }

    private void ApplyTint()
    {
        _weaponRayBaseColor = MultiplyColor(_weaponRayOriginalColor, _presentationTint);
        _muzzleBaseColor = MultiplyColor(_muzzleOriginalColor, _presentationTint);
        _impactBaseColor = MultiplyColor(_impactOriginalColor, _presentationTint);

        if (_muzzleLight is not null)
        {
            _muzzleLight.Color = MultiplyColor(_muzzleLightOriginalColor, _presentationTint);
        }

        if (_impactLight is not null)
        {
            _impactLight.Color = MultiplyColor(_impactLightOriginalColor, _presentationTint);
        }
    }

    private static Color MultiplyColor(Color value, Color tint)
    {
        return new Color(
            value.R * tint.R,
            value.G * tint.G,
            value.B * tint.B,
            value.A * tint.A);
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
            float wobble = Mathf.Sin(progress * Mathf.Pi * 2.0f + _shotPhase) * SmokeWobble;
            _weaponRayVisual.AddPoint(start.Lerp(end, progress) + perpendicular * (envelope * wobble));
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
        _impactVisualTween.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _impactVisualTween.TweenProperty(_impactFlash, "scale", new Vector2(1.45f, 1.45f), ImpactFadeDuration);
        _impactVisualTween.TweenProperty(_impactFlash, "modulate", WithZeroAlpha(_impactBaseColor), ImpactFadeDuration);
        _impactVisualTween.TweenProperty(_impactLight, "energy", 0.0f, ImpactFadeDuration);
        _impactVisualTween.Chain().TweenCallback(Callable.From(HideImpactVisuals));
    }

    private static Color WithZeroAlpha(Color color)
    {
        return new Color(color.R, color.G, color.B, 0.0f);
    }

    private void HideShotVisuals()
    {
        if (_weaponRayVisual is not null) _weaponRayVisual.Visible = false;
        if (_muzzleFlash is not null) _muzzleFlash.Visible = false;
    }

    private void HideImpactVisuals()
    {
        if (_impactFlash is not null) _impactFlash.Visible = false;
    }

    public override void _ExitTree()
    {
        _shotVisualTween?.Kill();
        _impactVisualTween?.Kill();
    }
}
