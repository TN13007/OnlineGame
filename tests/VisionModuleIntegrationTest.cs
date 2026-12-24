using System;
using Godot;

/// <summary>
/// Verifies the Vision input/output contract, profile replacement and renderer coordinates.
/// </summary>
public partial class VisionModuleIntegrationTest : Node2D
{
    private VisionController _controller = null!;
    private VisibilityRenderer _renderer = null!;
    private Node2D _mapRoot = null!;
    private VisionProfile _profile = null!;
    private int _stage;

    public override void _Ready()
    {
        _controller = GetNode<VisionController>("VisionController");
        _renderer = GetNode<VisibilityRenderer>("VisibilityRenderer");
        _mapRoot = GetNode<Node2D>("MapRoot");

        _profile = new VisionProfile
        {
            VisionRadius = 200.0f,
            FieldOfViewDegrees = 180.0f,
            RayCount = 128,
            OccluderCollisionMask = 2
        };

        if (!_controller.Initialize(_profile, _mapRoot, out string controllerError))
        {
            Fail(controllerError);
            return;
        }

        if (!_renderer.Initialize(_profile, out string rendererError))
        {
            Fail(rendererError);
            return;
        }

        _controller.FrameUpdated += _renderer.ApplyFrame;
        _controller.FrameUpdated += OnFrameUpdated;
        if (!_controller.SetObserverState(new VisionObserverState(
                _mapRoot.GlobalPosition,
                Vector2.Right)))
        {
            Fail("VisionController rejected a valid observer data snapshot.");
        }
    }

    private void OnFrameUpdated(VisionFrame frame)
    {
        try
        {
            if (!ReferenceEquals(frame, _controller.CurrentFrame))
            {
                throw new InvalidOperationException(
                    "The published frame and the pull-query frame are not the same snapshot.");
            }

            if (_stage == 0)
            {
                Vector2 clearPoint = frame.Origin + new Vector2(35.0f, 35.0f);
                Vector2 blockedPoint = frame.Origin + new Vector2(180.0f, 0.0f);
                Vector2 farClearPoint = frame.Origin + new Vector2(35.0f, 90.0f);

                if (!_controller.IsPointVisible(clearPoint))
                {
                    throw new InvalidOperationException("A point before the wall should be visible.");
                }

                if (_controller.IsPointVisible(blockedPoint))
                {
                    throw new InvalidOperationException("A point behind the wall should be occluded.");
                }

                if (!_controller.IsPointVisible(farClearPoint))
                {
                    throw new InvalidOperationException(
                        "The initial 200-pixel profile should include the unobstructed point.");
                }

                Polygon2D visibleArea = _renderer.GetNode<Polygon2D>("VisibleArea");
                if (!visibleArea.Visible || visibleArea.Polygon.Length < 4)
                {
                    throw new InvalidOperationException(
                        "VisibilityRenderer did not receive the controller's output frame.");
                }

                Vector2 renderedOrigin = visibleArea.ToGlobal(visibleArea.Polygon[0]);
                if (renderedOrigin.DistanceTo(frame.Origin) > 0.1f)
                {
                    throw new InvalidOperationException(
                        "World-space polygon data was not converted into renderer-local coordinates.");
                }

                VisionProfile invalidProfile = new()
                {
                    VisionRadius = 0.0f,
                    FieldOfViewDegrees = 180.0f,
                    RayCount = 128,
                    OccluderCollisionMask = 2
                };
                if (_controller.ApplyProfile(invalidProfile, out _))
                {
                    throw new InvalidOperationException("Invalid profile data was accepted.");
                }

                _profile.VisionRadius = 80.0f;
                if (!_controller.ApplyProfile(_profile, out string profileError))
                {
                    throw new InvalidOperationException(profileError);
                }

                _renderer.ApplyProfile(_profile);
                _stage = 1;
                return;
            }

            Vector2 clearNearPoint = frame.Origin + new Vector2(35.0f, 35.0f);
            Vector2 clearFarPoint = frame.Origin + new Vector2(35.0f, 90.0f);
            if (!_controller.IsPointVisible(clearNearPoint))
            {
                throw new InvalidOperationException(
                    "Applying a profile should preserve clear points within the new radius.");
            }

            if (_controller.IsPointVisible(clearFarPoint))
            {
                throw new InvalidOperationException(
                    "The updated 80-pixel profile should exclude a clear point beyond its radius.");
            }

            GD.Print(
                $"VISION_MODULE_INTEGRATION_PASS: event output, point query, world/local transform and profile validation/replacement passed. Polygon points={frame.WorldPolygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            Fail(exception.ToString());
        }
    }

    private void Fail(string message)
    {
        GD.PushError($"VISION_MODULE_INTEGRATION_FAIL: {message}");
        if (_controller is not null)
        {
            _controller.FrameUpdated -= _renderer.ApplyFrame;
            _controller.FrameUpdated -= OnFrameUpdated;
        }

        GetTree().Quit(1);
    }

    public override void _ExitTree()
    {
        if (_controller is not null)
        {
            _controller.FrameUpdated -= _renderer.ApplyFrame;
            _controller.FrameUpdated -= OnFrameUpdated;
        }
    }
}
