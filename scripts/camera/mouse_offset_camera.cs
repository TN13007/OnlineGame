using Godot;

/// <summary>
/// Keeps the camera attached to its player while easing a capped offset toward the mouse.
/// </summary>
public partial class MouseOffsetCamera : Camera2D
{
    [Export(PropertyHint.Range, "0, 400, 1")]
    public float MaxOffsetPixels { get; set; } = 150.0f;

    [Export(PropertyHint.Range, "0.1, 20, 0.1")]
    public float FollowSharpness { get; set; } = 7.0f;

    public override void _Ready()
    {
        PositionSmoothingEnabled = false;
    }

    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            return;
        }

        Vector2 viewportCenter = GetViewportRect().Size * 0.5f;
        Vector2 mouseDisplacement = GetViewport().GetMousePosition() - viewportCenter;
        Vector2 targetOffset = mouseDisplacement.LimitLength(MaxOffsetPixels);
        float interpolation = 1.0f - Mathf.Exp(-FollowSharpness * (float)delta);

        Offset = Offset.Lerp(targetOffset, interpolation);
    }
}
