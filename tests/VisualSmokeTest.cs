using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class VisualSmokeTest : Node
{
    private const int ScreenshotSettleFrames = 4;
    private const int HostStartTimeoutMilliseconds = 5_000;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            Main main = GetNode<Main>("Main");
            NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
            Button hostButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Button disconnectButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            Label sessionStatus = main.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");
            PanelContainer lobbyPanel = main.GetNode<PanelContainer>(
                "RoomLobby/LobbyPanel");

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("01-main-disconnected");

            hostButton.EmitSignal(BaseButton.SignalName.Pressed);
            ulong hostDeadline = Time.GetTicksMsec() + HostStartTimeoutMilliseconds;
            while ((!networkConnection.IsServer || !lobbyPanel.Visible)
                && Time.GetTicksMsec() < hostDeadline)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            if (!networkConnection.IsServer || !lobbyPanel.Visible)
            {
                throw new InvalidOperationException(
                    $"Host did not reach the visible Lobby state. Status: {sessionStatus.Text}");
            }

            await WaitForFrames(ScreenshotSettleFrames);
            CaptureScreenshot("02-host-room-lobby");

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
            {
                throw new InvalidOperationException(
                    $"Host teardown did not return to Disconnected; got {networkConnection.State}.");
            }

            GD.Print("VISUAL_SMOKE_PASS: disconnected screen and hosted Lobby captured.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISUAL_SMOKE_FAIL: {exception}");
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

    private void CaptureScreenshot(string name)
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

        string outputPath = Path.GetFullPath(Path.Combine(outputDirectory, $"{name}.png"));
        Error saveResult = image.SavePng(outputPath);
        if (saveResult != Error.Ok)
        {
            throw new InvalidOperationException(
                $"Could not save screenshot {outputPath}: {saveResult}.");
        }

        FileInfo screenshot = new(outputPath);
        if (!screenshot.Exists || screenshot.Length < 1_024)
        {
            throw new InvalidOperationException(
                $"Screenshot file is missing or unexpectedly small: {outputPath}.");
        }

        GD.Print($"VISUAL_SMOKE_SCREENSHOT: {outputPath} ({image.GetWidth()}x{image.GetHeight()}).");
    }
}
