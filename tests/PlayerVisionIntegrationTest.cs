using System;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Exercises one viewport Vision adapter against the production Player scene and TestArena.
/// </summary>
public partial class PlayerVisionIntegrationTest : Node2D
{
    private LocalVisionAdapter? _localVision;
    private PlayerController? _player;

    public override void _Ready()
    {
        _localVision = GetNode<LocalVisionAdapter>("LocalVision");
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            PackedScene mapScene = GD.Load<PackedScene>("res://scenes/arena/test_arena.tscn")
                ?? throw new InvalidOperationException("Could not load TestArena.");
            PackedScene playerScene = GD.Load<PackedScene>("res://scenes/player/player.tscn")
                ?? throw new InvalidOperationException("Could not load the production Player scene.");

            Node2D mapRoot = mapScene.Instantiate<Node2D>();
            mapRoot.Name = "TestArena";
            AddChild(mapRoot);

            _player = playerScene.Instantiate<PlayerController>();
            _player.Name = "PlayerUnderTest";
            AddChild(_player);

            VisionMapSettings mapSettings = mapRoot.GetNode<VisionMapSettings>("VisionSettings");
            if (!mapSettings.TryGetProfile(
                out VisionProfile? profile,
                out string profileError)
                || profile is null)
            {
                throw new InvalidOperationException($"Map profile is invalid: {profileError}");
            }

            if (!_localVision!.Initialize(profile, mapRoot, out string initializeError))
            {
                throw new InvalidOperationException($"Local Vision rejected the map profile: {initializeError}");
            }

            _player.CameraActiveChanged += OnPlayerCameraActiveChanged;
            _player.SetSpectatorCameraActive(true);
            await WaitForFrames(8);

            Camera2D camera = _player.GetNode<Camera2D>("LocalView/PlayerCamera");
            VisionController controller = _localVision.GetNode<VisionController>("VisionController");
            VisibilityRenderer renderer = _localVision.GetNode<VisibilityRenderer>("VisibilityRenderer");
            Polygon2D visibleArea = renderer.GetNode<Polygon2D>("VisibleArea");
            Polygon2D darkness = renderer.GetNode<Polygon2D>("Darkness");

            if (!camera.Enabled)
            {
                throw new InvalidOperationException("The selected Player camera was not enabled.");
            }

            if (!visibleArea.Visible || visibleArea.Polygon.Length < 4
                || !darkness.Visible || !darkness.InvertEnabled)
            {
                throw new InvalidOperationException("The active Player camera did not receive a Vision overlay.");
            }

            VisionFrame frame = controller.CurrentFrame
                ?? throw new InvalidOperationException("Local Vision did not publish a frame.");

            if (frame.Origin.DistanceTo(_player.Aim.GetOrigin()) > 0.1f
                || frame.FacingDirection.DistanceTo(_player.Aim.GetDirection()) > 0.001f)
            {
                throw new InvalidOperationException("Local Vision did not use the active Player's PlayerAim contract.");
            }

            Vector2 clearPoint = frame.Origin + frame.FacingDirection * 150.0f;
            Vector2 blockedPoint = frame.Origin + frame.FacingDirection * 350.0f;
            Vector2 behindPoint = frame.Origin - frame.FacingDirection * 150.0f;

            if (!controller.IsPointVisible(clearPoint))
            {
                throw new InvalidOperationException("A point in front of the Player before the wall should be visible.");
            }

            if (controller.IsPointVisible(blockedPoint))
            {
                throw new InvalidOperationException("A point behind TestArena's MidNorthWall should be occluded.");
            }

            if (controller.IsPointVisible(behindPoint))
            {
                throw new InvalidOperationException("A point behind the Player should be outside the 180-degree field of view.");
            }

            _player.SetSpectatorCameraActive(false);
            await WaitForFrames(2);

            if (camera.Enabled || visibleArea.Visible || darkness.Visible)
            {
                throw new InvalidOperationException("Vision must clear when this Player camera is no longer active.");
            }

            GD.Print(
                $"PLAYER_VISION_INTEGRATION_PASS: map profile, PlayerAim, wall occlusion, active camera and camera deactivation. Polygon points={frame.WorldPolygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"PLAYER_VISION_INTEGRATION_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }

    private void OnPlayerCameraActiveChanged(PlayerController player, bool active)
    {
        _localVision?.SetObserver(player.Aim, player, active);
    }

    private async Task WaitForFrames(int frameCount)
    {
        for (int frame = 0; frame < frameCount; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    public override void _ExitTree()
    {
        if (_player is not null)
        {
            _player.CameraActiveChanged -= OnPlayerCameraActiveChanged;
        }

        _localVision?.ClearObserver();
    }
}
