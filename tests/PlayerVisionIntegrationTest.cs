using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Exercises one viewport Vision adapter against production Players and the map-owned profile.
/// </summary>
public partial class PlayerVisionIntegrationTest : Node2D
{
    private LocalVisionAdapter? _localVision;
    private PlayerController? _player;
    private PlayerController? _secondPlayer;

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

            _secondPlayer = playerScene.Instantiate<PlayerController>();
            _secondPlayer.Name = "SecondPlayerUnderTest";
            _secondPlayer.Position = new Vector2(900.0f, 0.0f);
            AddChild(_secondPlayer);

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
            _secondPlayer.CameraActiveChanged += OnPlayerCameraActiveChanged;

            VisionController controller = _localVision.GetNode<VisionController>("VisionController");
            VisibilityRenderer renderer = _localVision.GetNode<VisibilityRenderer>("VisibilityRenderer");
            Polygon2D visibleArea = renderer.GetNode<Polygon2D>("VisibleArea");
            Polygon2D darkness = renderer.GetNode<Polygon2D>("Darkness");
            Camera2D firstCamera = _player.GetNode<Camera2D>("LocalView/PlayerCamera");
            Camera2D secondCamera = _secondPlayer.GetNode<Camera2D>("LocalView/PlayerCamera");

            // Switch observer A -> B, then deliver A's camera-off event after B is active.
            _player.SetSpectatorCameraActive(true);
            await WaitForFrames(6);
            AssertCurrentObserver(controller, _player, "Player A");

            _secondPlayer.SetSpectatorCameraActive(true);
            await WaitForFrames(6);
            AssertCurrentObserver(controller, _secondPlayer, "Player B");

            _player.SetSpectatorCameraActive(false);
            await WaitForFrames(3);
            AssertCurrentObserver(controller, _secondPlayer, "Player B after stale Player A deactivation");

            _secondPlayer.SetSpectatorCameraActive(false);
            await WaitForFrames(2);
            if (controller.CurrentFrame is not null
                || visibleArea.Visible
                || darkness.Visible
                || secondCamera.Enabled)
            {
                throw new InvalidOperationException("Disabling the selected camera must clear the current frame and overlay.");
            }

            // Re-activate A and verify the actual map occluder and configured field of view.
            _player.SetSpectatorCameraActive(true);
            await WaitForFrames(8);

            if (!firstCamera.Enabled
                || !visibleArea.Visible
                || visibleArea.Polygon.Length < 4
                || !darkness.Visible
                || !darkness.InvertEnabled)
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
                throw new InvalidOperationException("A point behind the Player should be outside the configured field of view.");
            }

            CaptureScreenshot();

            _player.SetSpectatorCameraActive(false);
            await WaitForFrames(2);

            if (firstCamera.Enabled
                || controller.CurrentFrame is not null
                || visibleArea.Visible
                || darkness.Visible)
            {
                throw new InvalidOperationException("Disabling the active camera must clear Vision state and overlay.");
            }

            GD.Print(
                $"PLAYER_VISION_INTEGRATION_PASS: map profile, PlayerAim, wall occlusion, FOV, camera switching and stale deactivation. Polygon points={frame.WorldPolygon.Length}.");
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

    private static void AssertCurrentObserver(
        VisionController controller,
        PlayerController expectedPlayer,
        string context)
    {
        VisionFrame frame = controller.CurrentFrame
            ?? throw new InvalidOperationException($"{context}: no current Vision frame.");

        if (frame.Origin.DistanceTo(expectedPlayer.Aim.GetOrigin()) > 0.1f)
        {
            throw new InvalidOperationException($"{context}: Vision observer did not follow the active camera.");
        }
    }

    private void CaptureScreenshot()
    {
        string outputDirectory = System.Environment.GetEnvironmentVariable(
            "ONLINEGAME_SCREENSHOT_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            return;
        }

        Directory.CreateDirectory(outputDirectory);
        Image image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty() || image.GetWidth() < 640 || image.GetHeight() < 360)
        {
            throw new InvalidOperationException(
                "Production Player Vision viewport screenshot is empty or smaller than 640x360.");
        }

        string screenshotPath = Path.Combine(
            outputDirectory,
            "player-vision-integration.png");
        Error saveResult = image.SavePng(screenshotPath);
        if (saveResult != Error.Ok)
        {
            throw new InvalidOperationException(
                $"Could not save production Player Vision screenshot: {saveResult}.");
        }

        GD.Print($"PLAYER_VISION_SCREENSHOT: {screenshotPath}");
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

        if (_secondPlayer is not null)
        {
            _secondPlayer.CameraActiveChanged -= OnPlayerCameraActiveChanged;
        }

        _localVision?.ClearObserver();
    }
}
