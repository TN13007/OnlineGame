using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using Process = System.Diagnostics.Process;

/// <summary>
/// Runs a real Host plus independently launched ENet Clients and records Host-side
/// process, engine and transport measurements for an opt-in capacity profile.
/// </summary>
public partial class HostCapacityPerformanceTest : Node
{
    private const int WarmupSeconds = 10;
    private const int MeasurementSeconds = 30;
    private const ulong InputIntervalMicroseconds = 50_000;

    private string _role = string.Empty;
    private string _participantRole = RoomRoles.Player;
    private string _scenario = string.Empty;
    private string _clientId = string.Empty;
    private string _readyDirectory = string.Empty;
    private string _hostOutputPath = string.Empty;
    private int _expectedRemoteClients;
    private int _expectedPlayers;
    private int _expectedSpectators;
    private HashSet<long> _disconnectedPeerIds = new();
    private int _movementInputCount;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            _role = GetUserArgument("--role");
            _participantRole = GetUserArgument("--participant-role");
            _scenario = GetUserArgument("--scenario");
            _clientId = GetUserArgument("--client-id");
            _readyDirectory = GetUserArgument("--ready-dir");
            _hostOutputPath = GetUserArgument("--host-output");
            _expectedRemoteClients = ParseIntArgument("--expected-remote-clients");
            _expectedPlayers = ParseIntArgument("--expected-players");
            _expectedSpectators = ParseIntArgument("--expected-spectators");

            if (string.IsNullOrWhiteSpace(_readyDirectory)
                || !Directory.Exists(_readyDirectory)
                || _role is not ("host" or "client"))
            {
                throw new InvalidOperationException("Required role/ready-directory arguments are missing or invalid.");
            }

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load res://scenes/main.tscn.");
            Node main = mainScene.Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (_role == "host")
            {
                await RunHost(main);
            }
            else
            {
                await RunClient(main);
            }

            GD.Print($"PASS: Host capacity profile process completed role={_role} scenario={_scenario} client={_clientId}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Host capacity profile failed ({_role}/{_scenario}/{_clientId}): {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunHost(Node main)
    {
        NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
        RoundController roundController = main.GetNode<RoundController>("RoundController");
        Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");
        PlayerMovementNetwork movementNetwork = main.GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");

        Godot.MultiplayerApi.PeerDisconnectedEventHandler peerDisconnected = peerId =>
        {
            _disconnectedPeerIds.Add(peerId);
        };
        main.Multiplayer.PeerDisconnected += peerDisconnected;

        try
        {
            main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            await WaitUntil(
                () => connection.IsServer && roomLobby.IsSessionActive,
                "Host starting the real ENet room");

            ConfigureHostRoom(main);
            roundController.PrepareDurationSeconds = 0.5;
            roundController.ResultDurationSeconds = 3.0;
            WriteMarker("host-ready");
            GD.Print($"CAPACITY_HOST_READY scenario={_scenario} expected_remote={_expectedRemoteClients}.");

            await WaitUntil(
                () => File.Exists(MarkerPath("all-clients-ready")),
                "all independent ENet Clients joining the room",
                timeoutMilliseconds: 120_000);
            AssertRoomCounts(main, roomLobby, expectedConnectedPeers: _expectedRemoteClients);

            main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton")
                .EmitSignal(BaseButton.SignalName.Pressed);

            await WaitUntil(
                () => roomLobby.IsMatchActive
                    && roundController.CurrentPhase == GameState.RoundPhase.Combat
                    && spawnedPlayers.GetChildren().OfType<PlayerController>().Count() == _expectedPlayers,
                "all Player Avatars spawning and Match entering Combat",
                timeoutMilliseconds: 90_000);
            AssertRoomCounts(main, roomLobby, expectedConnectedPeers: _expectedRemoteClients);

            PlayerController hostPlayer = FindLocalPlayer(spawnedPlayers)
                ?? throw new InvalidOperationException("The Host's own Player Avatar was not spawned.");
            WriteMarker("match-ready");
            GD.Print(
                $"CAPACITY_MATCH_READY participants={roomLobby.GetParticipantSnapshot().Count} " +
                $"players={roomLobby.GetPlayerSnapshot().Count} spectators={_expectedSpectators}.");

            await WaitUntil(
                () => File.Exists(MarkerPath("measurement-start")),
                "profile runner starting the coordinated measurement",
                timeoutMilliseconds: 120_000);

            await RunMovementWarmup(main, movementNetwork, hostPlayer, roomLobby, connection);
            AssertRoomCounts(main, roomLobby, expectedConnectedPeers: _expectedRemoteClients);

            ENetConnection enetHost = GetEnetHost(main);
            DrainHostStatistics(enetHost);
            _movementInputCount = 0;
            WriteMarker("measurement-window-start");

            Dictionary<string, object> hostMetrics = await MeasureHost(main, movementNetwork, hostPlayer, roomLobby, connection, enetHost);
            string commit = System.Environment.GetEnvironmentVariable("ONLINEGAME_PROFILE_COMMIT") ?? "unknown";
            List<RoomParticipant> actualParticipants = roomLobby.GetParticipantSnapshot();
            int[] actualPeerIds = main.Multiplayer.GetPeers()
                .OrderBy(peerId => peerId)
                .ToArray();
            var report = new
            {
                schemaVersion = 1,
                scenario = _scenario,
                commit,
                expected = new
                {
                    totalParticipants = _expectedPlayers + _expectedSpectators,
                    connectedRemotePeers = _expectedRemoteClients,
                    players = _expectedPlayers,
                    spectators = _expectedSpectators
                },
                actual = new
                {
                    totalParticipants = actualParticipants.Count,
                    connectedRemotePeers = actualPeerIds.Length,
                    connectedRemotePeerIds = actualPeerIds,
                    players = actualParticipants.Count(participant => participant.Role == RoomRoles.Player),
                    spectators = actualParticipants.Count(participant => participant.Role == RoomRoles.Spectator),
                    spawnedPlayerAvatars = spawnedPlayers.GetChildren().OfType<PlayerController>().Count()
                },
                runtime = new
                {
                    godotVersion = Engine.GetVersionInfo()["string"].AsString(),
                    os = OS.GetName(),
                    logicalProcessorCount = System.Environment.ProcessorCount,
                    hostProcessId = System.Environment.ProcessId
                },
                warmupSeconds = WarmupSeconds,
                measurementSeconds = MeasurementSeconds,
                host = hostMetrics
            };

            if (string.IsNullOrWhiteSpace(_hostOutputPath))
            {
                throw new InvalidOperationException("--host-output is required for the Host role.");
            }

            string? outputDirectory = Path.GetDirectoryName(_hostOutputPath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }
            File.WriteAllText(_hostOutputPath, JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true
            }));

            WriteMarker("host-report-ready");
            GD.Print(
                $"CAPACITY_PROFILE_PASS scenario={_scenario} sample_count={hostMetrics["processFrameSampleCount"]} " +
                $"physics_p95_ms={hostMetrics["physicsFrameTimeP95Ms"]} " +
                $"process_p95_ms={hostMetrics["processFrameTimeP95Ms"]} " +
                $"sent_bytes={hostMetrics["enetBytesSent"]} received_bytes={hostMetrics["enetBytesReceived"]}.");

            await WaitUntil(
                () => File.Exists(MarkerPath("scenario-finished")),
                "profile runner ending Client workloads",
                timeoutMilliseconds: 120_000);
            await WaitUntil(
                () => Enumerable.Range(1, _expectedRemoteClients)
                    .All(index => File.Exists(MarkerPath($"client-done-{index:D2}"))),
                "all Client processes stopping cleanly",
                timeoutMilliseconds: 60_000);

            roomLobby.RequestMatchEnd();
            connection.Disconnect();
            GD.Print("CAPACITY_HOST_CLEANUP_PASS.");
        }
        finally
        {
            main.Multiplayer.PeerDisconnected -= peerDisconnected;
        }
    }

    private async Task RunClient(Node main)
    {
        if (_participantRole is not (RoomRoles.Player or RoomRoles.Spectator)
            || string.IsNullOrWhiteSpace(_clientId))
        {
            throw new InvalidOperationException("Client participant role and client ID are required.");
        }

        NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
        RoundController roundController = main.GetNode<RoundController>("RoundController");
        Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");
        PlayerMovementNetwork movementNetwork = main.GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");

        OptionButton roleOption = main.GetNode<OptionButton>("CanvasLayer/SessionPanel/Layout/JoinRoleOption");
        roleOption.Select(_participantRole == RoomRoles.Spectator ? 1 : 0);
        main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        PressJoin(main);

        await WaitUntil(
            () => connection.IsConnectionEstablished,
            "Client establishing an independent ENet connection",
            timeoutMilliseconds: 45_000);

        int localPeerId = main.Multiplayer.GetUniqueId();
        await WaitUntil(
            () => roomLobby.GetParticipantSnapshot().Any(participant =>
                participant.PeerId == localPeerId
                && participant.Role == _participantRole
                && participant.IsConnected),
            $"Host admitting Client {_clientId} as {_participantRole}",
            timeoutMilliseconds: 45_000);
        WriteMarker($"client-admitted-{_clientId}");
        GD.Print($"CAPACITY_CLIENT_ADMITTED id={_clientId} role={_participantRole} peer={localPeerId}.");

        await WaitUntil(
            () => File.Exists(MarkerPath("match-ready"))
                && roomLobby.IsMatchActive
                && roundController.CurrentPhase == GameState.RoundPhase.Combat
                && (_participantRole == RoomRoles.Spectator
                    || FindLocalPlayer(spawnedPlayers) is not null),
            "Client receiving Match start, Combat phase and its owned Avatar",
            timeoutMilliseconds: 120_000);
        PlayerController? localPlayer = FindLocalPlayer(spawnedPlayers);
        if (_participantRole == RoomRoles.Player && localPlayer is null)
        {
            throw new InvalidOperationException($"Player Client {_clientId} did not receive its own Avatar.");
        }
        if (_participantRole == RoomRoles.Spectator && !roomLobby.IsLocalSpectator())
        {
            throw new InvalidOperationException($"Spectator Client {_clientId} was not recognized as a Spectator.");
        }

        WriteMarker($"client-match-ready-{_clientId}");
        await WaitUntil(
            () => File.Exists(MarkerPath("measurement-start")),
            "profile runner starting the coordinated Client workload",
            timeoutMilliseconds: 120_000);

        await DriveClientUntilComplete(main, movementNetwork, connection, localPlayer);

        connection.Disconnect();
        WriteMarker($"client-done-{_clientId}");
        GD.Print($"CAPACITY_CLIENT_CLEANUP_PASS id={_clientId}.");
    }

    private void ConfigureHostRoom(Node main)
    {
        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/EditConfigButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/Editor/RoundTimeInput").Value = 300;
        main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/Editor/RoundCountInput").Value = 30;
        main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/Editor/SlotsPerTeamInput").Value = 6;
        main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/Editor/SpectatorSlotsInput").Value = 6;

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/ApplyConfigButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
    }

    private async Task RunMovementWarmup(
        Node main,
        PlayerMovementNetwork movementNetwork,
        PlayerController hostPlayer,
        RoomLobby roomLobby,
        NetworkConnection connection)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        ulong nextInputAt = Time.GetTicksUsec();
        float targetRotation = hostPlayer.Rotation;

        while (stopwatch.Elapsed.TotalSeconds < WarmupSeconds)
        {
            if (!connection.IsServer || !roomLobby.IsMatchActive || _disconnectedPeerIds.Count > 0)
            {
                throw new InvalidOperationException("Host session changed or a peer disconnected during warm-up.");
            }

            SendMovementInput(movementNetwork, hostPlayer, ref nextInputAt, ref targetRotation);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task<Dictionary<string, object>> MeasureHost(
        Node main,
        PlayerMovementNetwork movementNetwork,
        PlayerController hostPlayer,
        RoomLobby roomLobby,
        NetworkConnection connection,
        ENetConnection enetHost)
    {
        using Process process = Process.GetCurrentProcess();
        TimeSpan cpuBefore = process.TotalProcessorTime;
        long allocatedBefore = GC.GetTotalAllocatedBytes(false);
        int gen0Before = GC.CollectionCount(0);

        List<double> processFrameSamples = new(4096);
        List<double> physicsFrameSamples = new(2048);
        ulong physicsFramesAtStart = Engine.GetPhysicsFrames();
        ulong lastSampledPhysicsFrame = physicsFramesAtStart;
        ulong physicsFramesSkippedBetweenSamples = 0;
        Stopwatch stopwatch = Stopwatch.StartNew();
        ulong nextInputAt = Time.GetTicksUsec();
        ulong nextPeerCheckAt = Time.GetTicksUsec();
        float targetRotation = hostPlayer.Rotation;

        void CaptureLatestPhysicsFrameSample()
        {
            ulong currentPhysicsFrame = Engine.GetPhysicsFrames();
            if (currentPhysicsFrame <= lastSampledPhysicsFrame)
            {
                return;
            }

            ulong framesAdvanced = currentPhysicsFrame - lastSampledPhysicsFrame;
            if (framesAdvanced > 1)
            {
                physicsFramesSkippedBetweenSamples += framesAdvanced - 1;
            }

            // TIME_PHYSICS_PROCESS describes the latest completed physics frame.
            // Sample it once when the physics-frame counter advances, never once
            // per rendered/process frame.
            double physicsTimeMs = Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0;
            if (double.IsFinite(physicsTimeMs) && physicsTimeMs >= 0.0)
            {
                physicsFrameSamples.Add(physicsTimeMs);
            }

            lastSampledPhysicsFrame = currentPhysicsFrame;
        }

        while (stopwatch.Elapsed.TotalSeconds < MeasurementSeconds)
        {
            if (!connection.IsServer || !roomLobby.IsMatchActive || _disconnectedPeerIds.Count > 0)
            {
                throw new InvalidOperationException("Host session changed or a peer disconnected during measurement.");
            }

            ulong now = Time.GetTicksUsec();
            if (now >= nextPeerCheckAt)
            {
                AssertRoomCounts(main, roomLobby, expectedConnectedPeers: _expectedRemoteClients);
                nextPeerCheckAt = now + 1_000_000;
            }

            SendMovementInput(movementNetwork, hostPlayer, ref nextInputAt, ref targetRotation);

            double processTimeMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
            if (double.IsFinite(processTimeMs) && processTimeMs >= 0.0)
            {
                processFrameSamples.Add(processTimeMs);
            }

            CaptureLatestPhysicsFrameSample();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // Include a final physics frame that may have completed during the last
        // rendered-frame wait, while keeping the measurement window bounded.
        CaptureLatestPhysicsFrameSample();
        ulong physicsFrameCount = Engine.GetPhysicsFrames() - physicsFramesAtStart;
        stopwatch.Stop();
        AssertRoomCounts(main, roomLobby, expectedConnectedPeers: _expectedRemoteClients);
        if (_disconnectedPeerIds.Count > 0)
        {
            throw new InvalidOperationException(
                $"One or more ENet peers disconnected during measurement: {string.Join(",", _disconnectedPeerIds)}.");
        }
        if (processFrameSamples.Count == 0 || physicsFrameSamples.Count == 0 || physicsFrameCount == 0)
        {
            throw new InvalidOperationException("Godot did not provide process samples or unique physics-frame samples.");
        }

        TimeSpan cpuAfter = process.TotalProcessorTime;
        double elapsedSeconds = stopwatch.Elapsed.TotalSeconds;
        int targetPhysicsTicksPerSecond = Engine.PhysicsTicksPerSecond;
        double physicsFrameBudgetMs = targetPhysicsTicksPerSecond > 0
            ? 1000.0 / targetPhysicsTicksPerSecond
            : 0.0;
        double actualPhysicsTicksPerSecond = physicsFrameCount / elapsedSeconds;
        double physicsMonitorSampleCoveragePercent = physicsFrameCount > 0
            ? physicsFrameSamples.Count / (double)physicsFrameCount * 100.0
            : 0.0;
        double physicsFrameTimeMeanMs = physicsFrameSamples.Average();
        double physicsFrameTimeP95Ms = Percentile(physicsFrameSamples, 0.95);
        double cpuSeconds = Math.Max(0.0, (cpuAfter - cpuBefore).TotalSeconds);
        long allocatedBytes = Math.Max(0, GC.GetTotalAllocatedBytes(false) - allocatedBefore);
        int gen0Collections = Math.Max(0, GC.CollectionCount(0) - gen0Before);
        int movementInputCount = _movementInputCount;

        double bytesSent = PopStatistic(enetHost, 0);
        double packetsSent = PopStatistic(enetHost, 1);
        double bytesReceived = PopStatistic(enetHost, 2);
        double packetsReceived = PopStatistic(enetHost, 3);

        return new Dictionary<string, object>
        {
            ["elapsedSeconds"] = elapsedSeconds,
            ["processFrameSampleCount"] = processFrameSamples.Count,
            ["physicsFrameCount"] = physicsFrameCount,
            ["physicsFrameMonitorSampleCount"] = physicsFrameSamples.Count,
            ["physicsFramesSkippedBetweenSamples"] = physicsFramesSkippedBetweenSamples,
            ["physicsMonitorSampleCoveragePercent"] = physicsMonitorSampleCoveragePercent,
            ["targetPhysicsTicksPerSecond"] = targetPhysicsTicksPerSecond,
            ["actualPhysicsTicksPerSecond"] = actualPhysicsTicksPerSecond,
            ["physicsTickRateOfTargetPercent"] = targetPhysicsTicksPerSecond > 0
                ? actualPhysicsTicksPerSecond / targetPhysicsTicksPerSecond * 100.0
                : 0.0,
            ["physicsFrameBudgetMs"] = physicsFrameBudgetMs,
            ["physicsFrameTimeMeanBudgetRatioPercent"] = physicsFrameBudgetMs > 0.0
                ? physicsFrameTimeMeanMs / physicsFrameBudgetMs * 100.0
                : 0.0,
            ["physicsFrameTimeP95BudgetRatioPercent"] = physicsFrameBudgetMs > 0.0
                ? physicsFrameTimeP95Ms / physicsFrameBudgetMs * 100.0
                : 0.0,
            ["processFrameTimeMeanMs"] = processFrameSamples.Average(),
            ["processFrameTimeP50Ms"] = Percentile(processFrameSamples, 0.50),
            ["processFrameTimeP95Ms"] = Percentile(processFrameSamples, 0.95),
            ["processFrameTimeP99Ms"] = Percentile(processFrameSamples, 0.99),
            ["physicsFrameTimeMeanMs"] = physicsFrameTimeMeanMs,
            ["physicsFrameTimeP50Ms"] = Percentile(physicsFrameSamples, 0.50),
            ["physicsFrameTimeP95Ms"] = physicsFrameTimeP95Ms,
            ["physicsFrameTimeP99Ms"] = Percentile(physicsFrameSamples, 0.99),
            ["hostProcessCpuSeconds"] = cpuSeconds,
            ["hostProcessCpuPercentOfOneLogicalCpu"] = cpuSeconds / elapsedSeconds * 100.0,
            ["managedAllocatedBytes"] = allocatedBytes,
            ["managedAllocatedBytesPerSecond"] = allocatedBytes / elapsedSeconds,
            ["gen0Collections"] = gen0Collections,
            ["hostMovementInputCount"] = movementInputCount,
            ["hostMovementInputRateHz"] = movementInputCount / elapsedSeconds,
            ["enetBytesSent"] = bytesSent,
            ["enetBytesSentPerSecond"] = bytesSent / elapsedSeconds,
            ["enetUdpPacketsSent"] = packetsSent,
            ["enetUdpPacketsSentPerSecond"] = packetsSent / elapsedSeconds,
            ["enetBytesReceived"] = bytesReceived,
            ["enetBytesReceivedPerSecond"] = bytesReceived / elapsedSeconds,
            ["enetUdpPacketsReceived"] = packetsReceived,
            ["enetUdpPacketsReceivedPerSecond"] = packetsReceived / elapsedSeconds,
            ["enetStatisticsScope"] = "Host ENetConnection aggregate counters: 0=total sent data, 1=total sent UDP packets, 2=total received data, 3=total received UDP packets; PopStatistic resets each counter; excludes non-ENet/IP link-layer overhead."
        };
    }

    private async Task DriveClientUntilComplete(
        Node main,
        PlayerMovementNetwork movementNetwork,
        NetworkConnection connection,
        PlayerController? localPlayer)
    {
        ulong nextInputAt = Time.GetTicksUsec();
        ulong measurementStartUsec = 0;
        bool measurementStarted = false;
        float targetRotation = localPlayer?.Rotation ?? 0.0f;
        while (!File.Exists(MarkerPath("scenario-finished")))
        {
            if (!measurementStarted && File.Exists(MarkerPath("measurement-window-start")))
            {
                _movementInputCount = 0;
                measurementStartUsec = Time.GetTicksUsec();
                measurementStarted = true;
            }

            if (!connection.IsConnectionEstablished)
            {
                throw new InvalidOperationException($"Client {_clientId} lost its ENet connection during the workload.");
            }

            if (localPlayer is not null)
            {
                SendMovementInput(movementNetwork, localPlayer, ref nextInputAt, ref targetRotation);
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (measurementStarted)
        {
            double elapsedSeconds = Math.Max(0.001, (Time.GetTicksUsec() - measurementStartUsec) / 1_000_000.0);
            string reportPath = MarkerPath($"client-input-report-{_clientId}.json");
            File.WriteAllText(reportPath, JsonSerializer.Serialize(new
            {
                clientId = _clientId,
                role = _participantRole,
                movementInputCount = _movementInputCount,
                elapsedSeconds,
                movementInputRateHz = _movementInputCount / elapsedSeconds
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private void SendMovementInput(
        PlayerMovementNetwork movementNetwork,
        PlayerController player,
        ref ulong nextInputAt,
        ref float targetRotation)
    {
        ulong now = Time.GetTicksUsec();
        if (now < nextInputAt)
        {
            return;
        }

        targetRotation = Mathf.Wrap(targetRotation + 0.12f, -Mathf.Pi, Mathf.Pi);
        movementNetwork.SubmitInput(player, Vector2.Zero, targetRotation);
        _movementInputCount++;
        nextInputAt = now + InputIntervalMicroseconds;
    }

    private void AssertRoomCounts(Node main, RoomLobby roomLobby, int expectedConnectedPeers)
    {
        List<RoomParticipant> participants = roomLobby.GetParticipantSnapshot();
        int connectedPlayers = participants.Count(participant =>
            participant.IsConnected && participant.Role == RoomRoles.Player);
        int connectedSpectators = participants.Count(participant =>
            participant.IsConnected && participant.Role == RoomRoles.Spectator);
        int connectedPeers = main.Multiplayer.GetPeers().Count();

        if (connectedPeers != expectedConnectedPeers
            || participants.Count != expectedConnectedPeers + 1
            || participants.Any(participant => !participant.IsConnected)
            || connectedPlayers != _expectedPlayers
            || connectedSpectators != _expectedSpectators)
        {
            throw new InvalidOperationException(
                $"Room capacity mismatch. ENet peers={connectedPeers}/{expectedConnectedPeers}, " +
                $"participants={participants.Count}/{expectedConnectedPeers + 1}, " +
                $"Players={connectedPlayers}/{_expectedPlayers}, " +
                $"Spectators={connectedSpectators}/{_expectedSpectators}.");
        }

        if (roomLobby.GetPlayerSnapshot().Count != _expectedPlayers)
        {
            throw new InvalidOperationException("Room Player snapshot did not match the expected connected Player count.");
        }
    }

    private static PlayerController? FindLocalPlayer(Node spawnedPlayers)
    {
        return spawnedPlayers.GetChildren().OfType<PlayerController>()
            .FirstOrDefault(player =>
                GodotObject.IsInstanceValid(player)
                && player.IsInsideTree()
                && player.ControlBinding.IsLocalOwner
                && player.ControlBinding.IsOwnerConnected
                && player.IsAlive);
    }

    private static void PressJoin(Node main)
    {
        Button joinButton = main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        joinButton.EmitSignal(BaseButton.SignalName.Pressed);
        joinButton.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static ENetConnection GetEnetHost(Node main)
    {
        if (main.Multiplayer.MultiplayerPeer is not ENetMultiplayerPeer enetPeer)
        {
            throw new InvalidOperationException("The Host did not create an ENetMultiplayerPeer.");
        }

        return enetPeer.Host;
    }

    private static void DrainHostStatistics(ENetConnection connection)
    {
        for (int statisticValue = 0; statisticValue < 4; statisticValue++)
        {
            PopStatistic(connection, statisticValue);
        }
    }

    private static double PopStatistic(ENetConnection connection, int statisticValue)
    {
        Type statisticType = typeof(ENetConnection).GetNestedType("HostStatistic")
            ?? throw new InvalidOperationException("Godot ENetConnection.HostStatistic enum was not found.");
        MethodInfo popMethod = typeof(ENetConnection).GetMethod("PopStatistic")
            ?? throw new InvalidOperationException("Godot ENetConnection.PopStatistic method was not found.");
        object statistic = Enum.ToObject(statisticType, statisticValue);
        return Convert.ToDouble(popMethod.Invoke(connection, new[] { statistic }));
    }

    private static double Percentile(List<double> samples, double percentile)
    {
        if (samples.Count == 0)
        {
            throw new InvalidOperationException("Cannot calculate a percentile without samples.");
        }

        double[] ordered = samples.ToArray();
        Array.Sort(ordered);
        int index = Math.Clamp((int)Math.Ceiling(percentile * ordered.Length) - 1, 0, ordered.Length - 1);
        return ordered[index];
    }

    private async Task WaitUntil(
        Func<bool> condition,
        string operation,
        int timeoutMilliseconds = 30_000)
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)timeoutMilliseconds;
        while (Time.GetTicksMsec() < deadline)
        {
            if (condition())
            {
                return;
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        throw new TimeoutException($"Timed out waiting for {operation} after {timeoutMilliseconds} ms.");
    }

    private string MarkerPath(string name) => Path.Combine(_readyDirectory, name);

    private void WriteMarker(string name)
    {
        File.WriteAllText(MarkerPath(name), "ready");
    }

    private static string GetUserArgument(string name)
    {
        string prefix = $"{name}=";
        string? argument = OS.GetCmdlineUserArgs().FirstOrDefault(
            item => item.StartsWith(prefix, StringComparison.Ordinal));
        return argument is null ? string.Empty : argument.Substring(prefix.Length);
    }

    private static int ParseIntArgument(string name)
    {
        string value = GetUserArgument(name);
        if (!int.TryParse(value, out int parsed))
        {
            throw new InvalidOperationException($"Required integer argument {name}=... is missing or invalid.");
        }

        return parsed;
    }
}
