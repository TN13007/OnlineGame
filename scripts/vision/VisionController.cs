using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Coordinates Vision inputs, map geometry, calculation and output publication.
/// It borrows the observer/map/profile supplied by its composition root.
/// </summary>
public partial class VisionController : Node2D
{
    private readonly VisionOccluderSource _occluderSource = new();
    private readonly VisibilityPolygonScratch _calculatorScratch = new();

    private VisionProfile? _profile;
    private VisionObserverState _observerState;
    private VisionFrame? _currentFrame;
    private bool _initialized;
    private bool _hasObserverState;
    private bool _unsupportedWarningReported;

    /// <summary>
    /// Raised synchronously after a visibility frame is calculated during physics processing.
    /// Consumers must unsubscribe when their owning scene exits.
    /// </summary>
    public event Action<VisionFrame>? FrameUpdated;

    public VisionFrame? CurrentFrame => _currentFrame;

    public bool Initialize(
        VisionProfile profile,
        Node2D mapRoot,
        out string error)
    {
        if (_initialized)
        {
            error = "VisionController is already initialized.";
            return false;
        }

        if (!IsInsideTree())
        {
            error = "VisionController must be inside the scene tree before initialization.";
            return false;
        }

        if (profile is null)
        {
            error = "VisionController requires a valid VisionProfile.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            return false;
        }

        if (mapRoot is null
            || !GodotObject.IsInstanceValid(mapRoot)
            || !mapRoot.IsInsideTree()
            || mapRoot.GetWorld2D() != GetWorld2D())
        {
            error = "VisionController and the supplied map root must exist in the same World2D.";
            return false;
        }

        if (!_occluderSource.Initialize(mapRoot, out error))
        {
            return false;
        }

        _profile = profile;
        _initialized = true;
        SetPhysicsProcess(true);

        return true;
    }

    /// <summary>
    /// Replaces the active data profile after validating it.
    /// Invalid profiles are rejected without replacing the current configuration.
    /// </summary>
    public bool ApplyProfile(VisionProfile profile, out string error)
    {
        if (!_initialized)
        {
            error = "VisionController must be initialized before applying a profile.";
            return false;
        }

        if (profile is null)
        {
            error = "A valid VisionProfile is required.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            return false;
        }

        _profile = profile;
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Accepts current observer data from the actor or scene composition root.
    /// This method does not move, rotate or own the observer.
    /// </summary>
    public bool SetObserverState(VisionObserverState observerState)
    {
        if (!_initialized
            || !float.IsFinite(observerState.Position.X)
            || !float.IsFinite(observerState.Position.Y)
            || !float.IsFinite(observerState.FacingDirection.X)
            || !float.IsFinite(observerState.FacingDirection.Y)
            || observerState.FacingDirection.LengthSquared() < 0.0001f)
        {
            return false;
        }

        _observerState = observerState;
        _hasObserverState = true;
        return true;
    }

    public void ClearObserverState()
    {
        _hasObserverState = false;
        _currentFrame = null;
    }

    /// <summary>
    /// Re-reads map membership and local shape geometry after map-owned collider changes.
    /// Existing shape transforms and collision-layer changes are read dynamically.
    /// </summary>
    public bool RefreshMapGeometry(out string error)
    {
        if (!_initialized)
        {
            error = "VisionController must be initialized before refreshing map geometry.";
            return false;
        }

        bool refreshed = _occluderSource.Refresh(out error);
        if (refreshed)
        {
            _currentFrame = null;
            _unsupportedWarningReported = false;
        }

        return refreshed;
    }

    /// <summary>
    /// Queries the latest calculated polygon without starting another physics raycast.
    /// </summary>
    public bool IsPointVisible(Vector2 worldPosition)
    {
        return _currentFrame?.ContainsWorldPoint(worldPosition) == true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_initialized || !_hasObserverState || _profile is null)
        {
            return;
        }

        IReadOnlyList<Vector2> vertices = _occluderSource.GetWorldVertices(
            _profile.OccluderCollisionMask);

        if (_occluderSource.UnsupportedShapeCount > 0 && !_unsupportedWarningReported)
        {
            // Unsupported shapes still block physics rays; they simply add no corner samples.
            GD.PushWarning(
                $"Vision found {_occluderSource.UnsupportedShapeCount} selected collision shape(s) without corner sampling support.");
            _unsupportedWarningReported = true;
        }

        PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;
        Vector2[] polygon = VisibilityPolygonCalculator.Calculate(
            spaceState,
            _observerState.Position,
            _observerState.FacingDirection,
            _profile.VisionRadius,
            _profile.FieldOfViewDegrees,
            _profile.RayCount,
            _profile.OccluderCollisionMask,
            vertices,
            _observerState.ExcludedBody,
            _calculatorScratch,
            out _);

        _currentFrame = new VisionFrame(
            _observerState.Position,
            _observerState.FacingDirection.Normalized(),
            polygon);

        FrameUpdated?.Invoke(_currentFrame);
    }

    public override void _ExitTree()
    {
        SetPhysicsProcess(false);
        _initialized = false;
        _hasObserverState = false;
        _profile = null;
        _currentFrame = null;
        _occluderSource.Clear();
        FrameUpdated = null;
    }
}
