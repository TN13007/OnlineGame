using Godot;

/// <summary>
/// Converts world-space VisionFrame data into local Polygon2D coordinates.
/// It owns only the presentation nodes assigned to it.
/// </summary>
public partial class VisibilityRenderer : Node2D
{
    [Export]
    public NodePath VisibleAreaPath { get; set; } = new("VisibleArea");

    [Export]
    public NodePath DarknessPath { get; set; } = new("Darkness");

    [Export(PropertyHint.Range, "256, 10000, 64")]
    public float DarknessBorder { get; set; } = 2600.0f;

    private Polygon2D? _visibleArea;
    private Polygon2D? _darkness;

    public bool Initialize(VisionProfile profile, out string error)
    {
        if (!IsInsideTree())
        {
            error = "VisibilityRenderer must be inside the scene tree before initialization.";
            return false;
        }

        if (profile is null)
        {
            error = "VisibilityRenderer requires a valid VisionProfile.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            return false;
        }

        _visibleArea = GetNodeOrNull<Polygon2D>(VisibleAreaPath);
        _darkness = GetNodeOrNull<Polygon2D>(DarknessPath);
        if (_visibleArea is null || _darkness is null)
        {
            error = "VisibilityRenderer requires its configured VisibleArea and Darkness children.";
            return false;
        }

        ApplyProfile(profile);
        Clear();
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Applies presentation-only profile values without changing Vision calculation.
    /// </summary>
    public void ApplyProfile(VisionProfile profile)
    {
        if (_visibleArea is null || _darkness is null)
        {
            return;
        }

        _visibleArea.Color = profile.VisibleTintColor;
        _darkness.Color = profile.DarknessColor;
        _darkness.InvertEnabled = true;
        _darkness.InvertBorder = DarknessBorder;
    }

    /// <summary>
    /// Renders a world-space frame in this renderer's local coordinate space.
    /// </summary>
    public void ApplyFrame(VisionFrame frame)
    {
        if (_visibleArea is null || _darkness is null)
        {
            return;
        }

        ReadOnlyMemory<Vector2> worldPolygon = frame.WorldPolygon;
        if (worldPolygon.Length < 4)
        {
            Clear();
            return;
        }

        Transform2D worldToLocal = GlobalTransform.AffineInverse();
        Vector2[] localPolygon = new Vector2[worldPolygon.Length];
        ReadOnlySpan<Vector2> worldPoints = worldPolygon.Span;
        for (int index = 0; index < worldPoints.Length; index++)
        {
            localPolygon[index] = worldToLocal * worldPoints[index];
        }

        _visibleArea.Polygon = localPolygon;
        _darkness.Polygon = localPolygon;
        _visibleArea.Visible = true;
        _darkness.Visible = true;
    }

    public void Clear()
    {
        if (_visibleArea is not null)
        {
            _visibleArea.Visible = false;
        }

        if (_darkness is not null)
        {
            _darkness.Visible = false;
        }
    }
}
