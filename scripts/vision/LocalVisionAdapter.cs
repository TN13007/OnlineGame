using Godot;

/// <summary>
/// Owns the single Vision observer and renderer for this process's active game camera.
/// It borrows the current CharacterAim/body and the map; it does not own any of them.
/// </summary>
public partial class LocalVisionAdapter : Node, ISessionResettable
{
    [Export]
    public NodePath VisionControllerPath { get; set; } = new("VisionController");

    [Export]
    public NodePath VisibilityRendererPath { get; set; } = new("VisibilityRenderer");

    private VisionController? _visionController;
    private VisibilityRenderer? _visibilityRenderer;
    private CharacterAim? _observerAim;
    private CollisionObject2D? _excludedBody;
    private Node2D? _mapRoot;
    private bool _observerActive;
    private bool _initialized;
    private bool _processing;

    public override void _Ready()
    {
        _visionController = GetNode<VisionController>(VisionControllerPath);
        _visibilityRenderer = GetNode<VisibilityRenderer>(VisibilityRendererPath);
        SetPhysicsProcess(false);
    }

    /// <summary>
    /// Initializes the viewport's Vision pipeline from the map-owned profile.
    /// Repeated calls may update the profile, but cannot rebind the adapter to another map root.
    /// </summary>
    public bool Initialize(VisionProfile profile, Node2D mapRoot, out string error)
    {
        if (!IsInsideTree()
            || profile is null
            || mapRoot is null
            || !GodotObject.IsInstanceValid(mapRoot)
            || !mapRoot.IsInsideTree())
        {
            error = "Local Vision requires an in-tree adapter, map root and VisionProfile.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            return false;
        }

        if (_initialized)
        {
            if (_mapRoot != mapRoot)
            {
                error = "Local Vision cannot switch map roots during this scene lifetime.";
                return false;
            }

            if (_visionController is null)
            {
                error = "Local VisionController is unavailable.";
                return false;
            }

            if (!_visionController.ApplyProfile(profile, out error))
            {
                return false;
            }

            _visibilityRenderer?.ApplyProfile(profile);
            error = string.Empty;
            RefreshActivation();
            return true;
        }

        if (_visionController is null || _visibilityRenderer is null)
        {
            error = "Local Vision requires its VisionController and VisibilityRenderer children.";
            return false;
        }

        if (!_visibilityRenderer.Initialize(profile, out error))
        {
            return false;
        }

        if (!_visionController.Initialize(profile, mapRoot, out error))
        {
            _visibilityRenderer.Clear();
            return false;
        }

        _mapRoot = mapRoot;
        _visionController.FrameUpdated += OnFrameUpdated;
        _initialized = true;
        RefreshActivation();
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Resolves a Character camera-change event into the observer contract.
    /// </summary>
    public void SetObserverFromCameraChange(CharacterController character, bool isActive)
    {
        SetObserver(character.Aim, character, isActive);
    }

    /// <summary>
    /// Selects or releases the observer when a Player camera becomes active/inactive.
    /// A stale deactivation from another Player cannot clear the currently selected observer.
    /// </summary>
    public void SetObserver(CharacterAim aim, CollisionObject2D excludedBody, bool active)
    {
        if (active)
        {
            if (aim is null
                || !GodotObject.IsInstanceValid(aim)
                || !aim.IsInsideTree()
                || excludedBody is null
                || !GodotObject.IsInstanceValid(excludedBody)
                || !excludedBody.IsInsideTree())
            {
                return;
            }

            _observerAim = aim;
            _excludedBody = excludedBody;
            _observerActive = true;
            RefreshActivation();
            return;
        }

        if (_excludedBody == excludedBody)
        {
            ClearObserver();
        }
    }

    /// <summary>
    /// Clears the current camera observer without discarding the initialized map/profile.
    /// </summary>
    public void ResetSession()
    {
        ClearObserver();
    }

    public void ClearObserver()
    {
        _observerActive = false;
        _observerAim = null;
        _excludedBody = null;
        RefreshActivation();
        _visionController?.ClearObserverState();
        _visibilityRenderer?.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_processing || !_observerActive)
        {
            return;
        }

        if (_observerAim is null
            || _excludedBody is null
            || !GodotObject.IsInstanceValid(_observerAim)
            || !GodotObject.IsInstanceValid(_excludedBody)
            || !_observerAim.IsInsideTree()
            || !_excludedBody.IsInsideTree()
            || _visionController is null)
        {
            ClearObserver();
            return;
        }

        _visionController.SetObserverState(new VisionObserverState(
            _observerAim.GetOrigin(),
            _observerAim.GetDirection(),
            _excludedBody));
    }

    public override void _ExitTree()
    {
        SetPhysicsProcess(false);

        if (_visionController is not null)
        {
            _visionController.FrameUpdated -= OnFrameUpdated;
            _visionController.ClearObserverState();
        }

        _visibilityRenderer?.Clear();
        _observerAim = null;
        _excludedBody = null;
        _mapRoot = null;
        _observerActive = false;
        _initialized = false;
        _processing = false;
    }

    private void RefreshActivation()
    {
        bool shouldProcess = _initialized && _observerActive;
        if (_processing == shouldProcess)
        {
            return;
        }

        _processing = shouldProcess;
        SetPhysicsProcess(shouldProcess);

        if (!shouldProcess)
        {
            _visionController?.ClearObserverState();
            _visibilityRenderer?.Clear();
        }
    }

    private void OnFrameUpdated(VisionFrame frame)
    {
        _visibilityRenderer?.ApplyFrame(frame);
    }
}
