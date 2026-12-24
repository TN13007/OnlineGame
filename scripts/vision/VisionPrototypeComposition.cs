using Godot;

/// <summary>
/// Standalone test-scene composition root. In production, the owning actor/root
/// supplies the same observer data from its existing movement and aim components.
/// </summary>
public partial class VisionPrototypeComposition : Node2D
{
    [Export] public NodePath ObserverPath { get; set; } = new("Observer");
    [Export] public NodePath MapRootPath { get; set; } = new("TestArena");
    [Export] public NodePath VisionControllerPath { get; set; } = new("VisionController");
    [Export] public NodePath VisibilityRendererPath { get; set; } = new("VisibilityRenderer");
    [Export] public NodePath StatusLabelPath { get; set; } = new("CanvasLayer/Instructions");

    [Export]
    public VisionProfile? Profile { get; set; }

    private Node2D? _observer;
    private CollisionObject2D? _observerBody;
    private Node2D? _mapRoot;
    private VisionController? _visionController;
    private VisibilityRenderer? _visibilityRenderer;
    private Label? _statusLabel;
    private bool _initialized;

    public override void _Ready()
    {
        VisionProfile? profile = Profile;
        _observer = GetNodeOrNull<Node2D>(ObserverPath);
        _observerBody = _observer as CollisionObject2D;
        _mapRoot = GetNodeOrNull<Node2D>(MapRootPath);
        _visionController = GetNodeOrNull<VisionController>(VisionControllerPath);
        _visibilityRenderer = GetNodeOrNull<VisibilityRenderer>(VisibilityRendererPath);
        _statusLabel = GetNodeOrNull<Label>(StatusLabelPath);

        if (_observer is null
            || _mapRoot is null
            || _visionController is null
            || _visibilityRenderer is null
            || profile is null)
        {
            GD.PushError($"{nameof(VisionPrototypeComposition)} has a missing scene dependency or profile.");
            SetPhysicsProcess(false);
            return;
        }

        if (!_visionController.Initialize(profile, _mapRoot, out string controllerError))
        {
            GD.PushError($"Could not initialize Vision: {controllerError}");
            SetPhysicsProcess(false);
            return;
        }

        if (!_visibilityRenderer.Initialize(profile, out string rendererError))
        {
            GD.PushError($"Could not initialize Vision renderer: {rendererError}");
            SetPhysicsProcess(false);
            return;
        }

        _visionController.FrameUpdated += _visibilityRenderer.ApplyFrame;
        _initialized = true;

        if (_statusLabel is not null)
        {
            _statusLabel.Text =
                $"WASD: move    Mouse: aim\nFoV: {profile.FieldOfViewDegrees:0} degrees   |   Vision radius: {profile.VisionRadius:0}";
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_initialized || _observer is null || _visionController is null)
        {
            return;
        }

        Vector2 facingDirection = Vector2.Up.Rotated(_observer.GlobalRotation);
        _visionController.SetObserverState(new VisionObserverState(
            _observer.GlobalPosition,
            facingDirection,
            _observerBody));
    }

    /// <summary>
    /// Called by the map owner after adding/removing a blocker or changing shape geometry.
    /// </summary>
    public bool RefreshMapGeometry()
    {
        return _visionController is not null
            && _visionController.RefreshMapGeometry(out _);
    }

    public override void _ExitTree()
    {
        if (_visionController is not null)
        {
            if (_visibilityRenderer is not null)
            {
                _visionController.FrameUpdated -= _visibilityRenderer.ApplyFrame;
                _visibilityRenderer.Clear();
            }

            _visionController.ClearObserverState();
        }

        _initialized = false;
    }
}
