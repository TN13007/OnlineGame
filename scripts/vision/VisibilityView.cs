using System.Collections.Generic;
using Godot;

/// <summary>
/// Updates the local visibility polygon and draws darkness outside the visible area.
/// This prototype view is intentionally independent of the networked Player scene.
/// </summary>
public partial class VisibilityView : Node2D
{
    [Export]
    public NodePath ObserverPath { get; set; } = new("../Observer");

    [Export]
    public NodePath OccluderRootPath { get; set; } = new("../TestArena");

    [Export(PropertyHint.Range, "64, 1200, 16")]
    public float VisionRadius { get; set; } = 650.0f;

    [Export(PropertyHint.Range, "30, 360, 1")]
    public float FieldOfViewDegrees { get; set; } = 180.0f;

    [Export(PropertyHint.Range, "16, 512, 1")]
    public int RayCount { get; set; } = 128;

    [Export(PropertyHint.Layers2DPhysics)]
    public uint OccluderCollisionMask { get; set; } = 1;

    [Export]
    public Color DarknessColor { get; set; } = new(0.015f, 0.02f, 0.04f, 0.82f);

    [Export]
    public Color VisibleTintColor { get; set; } = new(0.45f, 0.72f, 1.0f, 0.07f);

    private Node2D? _observer;
    private CollisionObject2D? _observerBody;
    private Polygon2D? _darkness;
    private Polygon2D? _visibleArea;
    private List<Vector2> _occluderVertices = new();

    public override void _Ready()
    {
        _observer = GetNodeOrNull<Node2D>(ObserverPath);
        _observerBody = _observer as CollisionObject2D;
        _darkness = GetNodeOrNull<Polygon2D>("Darkness");
        _visibleArea = GetNodeOrNull<Polygon2D>("VisibleArea");

        Node? occluderRoot = GetNodeOrNull<Node>(OccluderRootPath);
        if (_observer is null || _darkness is null || _visibleArea is null || occluderRoot is null)
        {
            GD.PushError(
                $"{nameof(VisibilityView)} requires ObserverPath, OccluderRootPath, Darkness and VisibleArea.");
            SetPhysicsProcess(false);
            return;
        }

        _occluderVertices = VisibilityPolygonCalculator.CollectOccluderVertices(occluderRoot);
        _darkness.InvertEnabled = true;
        _darkness.InvertBorder = Mathf.Max(VisionRadius * 4.0f, 2400.0f);
        _darkness.Color = DarknessColor;
        _darkness.ZIndex = 80;
        _darkness.Antialiased = true;

        _visibleArea.Color = VisibleTintColor;
        _visibleArea.ZIndex = 79;
        _visibleArea.Antialiased = true;

        if (_occluderVertices.Count == 0)
        {
            GD.PushWarning($"{nameof(VisibilityView)} found no supported obstacle corner geometry.");
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_observer is null || _darkness is null || _visibleArea is null)
        {
            return;
        }

        PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;
        Vector2 facingDirection = Vector2.Up.Rotated(_observer.GlobalRotation);
        Vector2[] polygon = VisibilityPolygonCalculator.Calculate(
            spaceState,
            _observer.GlobalPosition,
            facingDirection,
            VisionRadius,
            FieldOfViewDegrees,
            RayCount,
            OccluderCollisionMask,
            _occluderVertices,
            _observerBody);

        bool hasValidPolygon = polygon.Length >= 4;
        _darkness.Visible = hasValidPolygon;
        _visibleArea.Visible = hasValidPolygon;
        if (!hasValidPolygon)
        {
            return;
        }

        _darkness.Polygon = polygon;
        _visibleArea.Polygon = polygon;
        _darkness.Color = DarknessColor;
        _visibleArea.Color = VisibleTintColor;
        _darkness.InvertBorder = Mathf.Max(VisionRadius * 4.0f, 2400.0f);
    }
}
