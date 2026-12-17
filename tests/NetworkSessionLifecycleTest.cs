using System;
using Godot;

public partial class NetworkSessionLifecycleTest : Node
{
    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");

            Node main = mainScene.Instantiate();
            AddChild(main);

            LineEdit addressInput = main.GetNode<LineEdit>(
                "CanvasLayer/SessionPanel/Layout/AddressInput");
            Button hostButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Button joinButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/JoinButton");
            Button disconnectButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            Label status = main.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");
            Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");

            addressInput.Text = "127.0.0.1";
            joinButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (!status.Text.StartsWith("Connecting"))
            {
                throw new InvalidOperationException(
                    $"Client session did not start: {status.Text}");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedPlayers, status);

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                hostButton.EmitSignal(BaseButton.SignalName.Pressed);

                if (!status.Text.StartsWith("Hosting"))
                {
                    throw new InvalidOperationException(
                        $"Host attempt {attempt} failed: {status.Text}");
                }

                if (spawnedPlayers.GetChildCount() != 1)
                {
                    throw new InvalidOperationException(
                        $"Host attempt {attempt} expected one local Player, " +
                        $"found {spawnedPlayers.GetChildCount()}.");
                }

                disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
                disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertSessionDestroyed(main, spawnedPlayers, status);
            }

            GD.Print(
                "PASS: client cancellation and three Host/Disconnect cycles " +
                "release Players, detach MultiplayerAPI and reuse UDP 7000.");

            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Network session lifecycle test failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private static void AssertSessionDestroyed(
        Node main,
        Node spawnedPlayers,
        Label status)
    {
        if (status.Text != "Disconnected.")
        {
            throw new InvalidOperationException(
                $"Expected Disconnected status, got: {status.Text}");
        }

        if (main.Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer)
        {
            throw new InvalidOperationException(
                "MultiplayerAPI did not return to its offline peer after teardown.");
        }

        if (spawnedPlayers.GetChildCount() != 0)
        {
            throw new InvalidOperationException(
                $"Expected no spawned Players after teardown, " +
                $"found {spawnedPlayers.GetChildCount()}.");
        }
    }
}
