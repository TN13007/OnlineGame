using Godot;

/// <summary>Small reusable slash and impact projection; it does not own hit resolution.</summary>
public partial class MeleeWeaponPresentation : Node2D
{
    [Export(PropertyHint.Range, "0.05, 1.0, 0.01")]
    public float EffectDurationSeconds { get; set; } = 0.18f;

    [Export(PropertyHint.Range, "10, 180, 1")]
    public float SwingAngleDegrees { get; set; } = 72.0f;

    private const int ArcPointCount = 18;
    private Tween? _activeTween;
    private float _reach;
    private Vector2 _impactPosition;
    private bool _showImpact;

    public override void _Ready()
    {
        Visible = false;
    }

    public void ShowAttack(Vector2 origin, Vector2 direction, float reach, Vector2 hitPosition, bool hit)
    {
        if (!IsFinite(origin)
            || !IsFinite(direction)
            || direction.IsZeroApprox()
            || !float.IsFinite(reach)
            || reach <= 0.0f)
        {
            return;
        }

        _activeTween?.Kill();
        GlobalPosition = origin;
        GlobalRotation = direction.Normalized().Angle();
        _reach = reach;
        _impactPosition = ToLocal(hitPosition);
        _showImpact = hit;
        Modulate = Colors.White;
        Visible = true;
        QueueRedraw();

        _activeTween = CreateTween();
        _activeTween.TweenProperty(
            this,
            "modulate",
            new Color(1.0f, 1.0f, 1.0f, 0.0f),
            Mathf.Max(EffectDurationSeconds, 0.05f));
        _activeTween.TweenCallback(Callable.From(() => Visible = false));
    }

    public void CancelAttack()
    {
        _activeTween?.Kill();
        _activeTween = null;
        Visible = false;
        Modulate = Colors.White;
    }

    public override void _ExitTree()
    {
        _activeTween?.Kill();
        _activeTween = null;
    }

    public override void _Draw()
    {
        if (_reach <= 0.0f)
        {
            return;
        }

        float halfAngle = Mathf.DegToRad(Mathf.Clamp(SwingAngleDegrees, 10.0f, 180.0f)) * 0.5f;
        Color slashColor = new(0.96f, 0.88f, 0.66f, 0.92f);
        DrawArc(Vector2.Zero, _reach, -halfAngle, halfAngle, ArcPointCount, slashColor, 4.0f, true);
        DrawLine(Vector2.Zero, Vector2.Right * _reach, slashColor, 2.0f, true);

        if (_showImpact)
        {
            DrawCircle(_impactPosition, 6.0f, new Color(1.0f, 0.72f, 0.42f, 0.95f));
            DrawArc(_impactPosition, 11.0f, 0.0f, Mathf.Pi * 2.0f, 12, slashColor, 2.0f, true);
        }
    }

    private static bool IsFinite(Vector2 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
