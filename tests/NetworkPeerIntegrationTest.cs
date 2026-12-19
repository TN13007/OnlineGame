using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class NetworkPeerIntegrationTest : Node
{
    private const int ServerPort = 7000;
    private const int TestTimeoutMilliseconds = 20_000;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            string role = GetUserArgument("--role");
            string readyFile = GetUserArgument("--ready-file");
            if (string.IsNullOrWhiteSpace(readyFile))
            {
                throw new InvalidOperationException("The --ready-file argument is required.");
            }

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");
            Node main = mainScene.Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
            RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
            RoundController roundController = main.GetNode<RoundController>("RoundController");
            Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");

            if (role == "host")
            {
                await RunHost(main, connection, roomLobby, roundController, spawnedPlayers, readyFile);
            }
            else if (role == "client")
            {
                await RunClient(main, connection, roomLobby, roundController, spawnedPlayers, readyFile);
            }
            else
            {
                throw new InvalidOperationException($"Unknown test role '{role}'.");
            }

            GD.Print($"PASS: separate-process multiplayer integration ({role}).");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Separate-process multiplayer integration failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunHost(
        Node main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers,
        string readyFile)
    {
        Button hostButton = main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        hostButton.EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => connection.IsServer && roomLobby.IsSessionActive,
            "host session startup");

        GD.Print("E2E_HOST_READY");

        await WaitUntil(
            () => roomLobby.GetPlayerPeerIds().Count == 2,
            "client joining as a Player");

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/LineupLockButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "host Player spawning and Prepare phase");

        await WaitUntil(
            () => File.Exists(readyFile),
            "client confirmation of replicated Players and Prepare phase");

        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("E2E_HOST_DISCONNECTED");
    }

    private async Task RunClient(
        Node main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers,
        string readyFile)
    {
        main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => connection.IsConnectionEstablished,
            "client ENet connection");

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "room snapshot, replicated Players and Prepare phase");

        File.WriteAllText(readyFile, "client-ready");
        GD.Print("E2E_CLIENT_MATCH_READY");

        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Reconnecting,
            "client detecting host shutdown");
        GD.Print("E2E_CLIENT_DETECTED_HOST_LOSS");
    }

    private static bool IsTwoPlayerMatchReady(
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers)
    {
        return roomLobby.IsMatchActive
            && roomLobby.GetPlayerPeerIds().Count == 2
            && spawnedPlayers.GetChildCount() == 2
            && roundController.CurrentPhase == GameState.RoundPhase.Prepare;
    }

    private async Task WaitUntil(Func<bool> condition, string description)
    {
        ulong deadline = Time.GetTicksMsec() + TestTimeoutMilliseconds;
        while (!condition() && Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!condition())
        {
            throw new TimeoutException($"Timed out waiting for {description}.");
        }
    }

    private static string GetUserArgument(string name)
    {
        string prefix = $"{name}=";
        string? argument = OS.GetCmdlineUserArgs().FirstOrDefault(
            item => item.StartsWith(prefix, StringComparison.Ordinal));
        return argument is null ? string.Empty : argument.Substring(prefix.Length);
    }
}
