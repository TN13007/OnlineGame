using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Captures the standalone vision scene and asserts that its visibility and
/// inverted darkness polygons are active after physics updates.
/// </summary>
public partial class VisionVisualSmokeTest : Node
{
    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            await WaitForFrames(8);

            Polygon2D visibleArea = GetNode<Polygon2D>(
                "VisionPrototype/VisibilityRenderer/VisibleArea");
            Polygon2D darkness = GetNode<Polygon2D>(
                "VisionPrototype/VisibilityRenderer/Darkness");

            if (!visibleArea.Visible || visibleArea.Polygon.Length < 4)
            {
                throw new InvalidOperationException(
                    "The visible area polygon was not generated.");
            }

            if (!darkness.Visible || !darkness.InvertEnabled || darkness.Polygon.Length < 4)
            {
                throw new InvalidOperationException(
                    "The inverted darkness mask was not initialized.");
            }

            VisionMapSettings mapSettings = GetNode<VisionMapSettings>(
                "VisionPrototype/TestArena/VisionSettings");
            if (!mapSettings.TryGetProfile(
                out VisionProfile? mapProfile,
                out string mapProfileError)
                || mapProfile is null)
            {
                throw new InvalidOperationException(
                    $"TestArena Vision profile is invalid: {mapProfileError}");
            }

            CharacterAim aim = GetNode<CharacterAim>(
                "VisionPrototype/Observer/Equipment/AimOrigin");
            VisionController controller = GetNode<VisionController>(
                "VisionPrototype/VisionController");
            VisionFrame frame = controller.CurrentFrame
                ?? throw new InvalidOperationException("Vision did not publish a current frame.");

            if (frame.Origin.DistanceTo(aim.GetOrigin()) > 0.1f)
            {
                throw new InvalidOperationException(
                    "Vision observer origin does not match CharacterAim.GetOrigin().");
            }

            if (frame.FacingDirection.DistanceTo(aim.GetDirection()) > 0.001f)
            {
                throw new InvalidOperationException(
                    "Vision observer facing does not match CharacterAim.GetDirection().");
            }

            CaptureScreenshot();

            GD.Print(
                $"VISION_VISUAL_SMOKE_PASS: visible points={visibleArea.Polygon.Length}; darkness points={darkness.Polygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISION_VISUAL_SMOKE_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task WaitForFrames(int frameCount)
    {
        for (int frame = 0; frame < frameCount; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private void CaptureScreenshot()
    {
        string outputDirectory = System.Environment.GetEnvironmentVariable(
            "ONLINEGAME_SCREENSHOT_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new InvalidOperationException(
                "ONLINEGAME_SCREENSHOT_DIR must point to the screenshot output directory.");
        }

        Directory.CreateDirectory(outputDirectory);

        Image image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty() || image.GetWidth() < 640 || image.GetHeight() < 360)
        {
            throw new InvalidOperationException(
                $"Viewport image is empty or unexpectedly small: {image.GetWidth()}x{image.GetHeight()}.");
        }

        string outputPath = Path.GetFullPath(
            Path.Combine(outputDirectory, "03-vision-prototype.png"));
        Error saveResult = image.SavePng(outputPath);
        if (saveResult != Error.Ok)
        {
            throw new InvalidOperationException(
                $"Could not save vision screenshot {outputPath}: {saveResult}.");
        }

        FileInfo screenshot = new(outputPath);
        if (!screenshot.Exists || screenshot.Length < 1_024)
        {
            throw new InvalidOperationException(
                $"Vision screenshot is missing or unexpectedly small: {outputPath}.");
        }

        GD.Print(
            $"VISION_VISUAL_SCREENSHOT: {outputPath} ({image.GetWidth()}x{image.GetHeight()}).");
    }
}
