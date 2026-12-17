using Godot;

public partial class NetworkSessionLifecycleTest : Node
{
    public override void _Ready()
    {
        CallDeferred(nameof(RunTest));
    }

    private async void RunTest()
    {
        Node? main = null;

        try
        {
            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");

            main = mainScene.Instantiate();
            AddChild(main);

            Button hostButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Button disconnectButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            Label status = main.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");

            hostButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (!status.Text.StartsWith("Hosting"))
            {
                throw new InvalidOperationException(
                    $"First host attempt failed: {status.Text}");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            hostButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (!status.Text.StartsWith("Hosting"))
            {
                throw new InvalidOperationException(
                    $"Host could not reuse UDP port after disconnect: {status.Text}");
            }

            GD.Print("PASS: host can recreate an ENet server on UDP port 7000 after disconnect.");
            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Network session lifecycle test failed: {exception}");
            GetTree().Quit(1);
        }
    }
}
