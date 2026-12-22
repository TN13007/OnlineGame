using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Composes the room, round, combat, connection and Player lifecycles.
/// </summary>
public partial class Main : Node2D
{
    private const int ServerPort = 7000;
    private const int MaxRemoteClients = 17;
    private const int MaximumPlayersPerTeam = 6;
    private const string PlayerScenePath = "res://scenes/player/player.tscn";
    private static readonly Color TeamAColor = new(0.2f, 0.72f, 0.92f, 1.0f);
    private static readonly Color TeamBColor = new(0.92f, 0.32f, 0.28f, 1.0f);

    private readonly Dictionary<int, PlayerController> _playersByPeer = new();
    private PackedScene _playerScene = null!;
    private MultiplayerSpawner _playerSpawner = null!;
    private Node2D _spawnedPlayers = null!;
    private CombatNetwork _combatNetwork = null!;
    private RoomLobby _roomLobby = null!;
    private GameState _gameState = null!;
    private RoundController _roundController = null!;
    private MatchController _matchController = null!;
    private NetworkConnection _networkConnection = null!;
    private PlayerMovementNetwork _movementNetwork = null!;
    private int _spectatorTargetPeerId;
    private Marker2D[] _teamASpawnPoints = new Marker2D[MaximumPlayersPerTeam];
    private Marker2D[] _teamBSpawnPoints = new Marker2D[MaximumPlayersPerTeam];

    private PanelContainer _sessionPanel = null!;
    private LineEdit _addressInput = null!;
    private Label _sessionStatus = null!;
    private Button _hostButton = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;
    private OptionButton _joinRoleOption = null!;

    public override void _Ready()
    {
        _sessionPanel = GetNode<PanelContainer>("CanvasLayer/SessionPanel");
        _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");
        _joinRoleOption = GetNode<OptionButton>("CanvasLayer/SessionPanel/Layout/JoinRoleOption");

        PackedScene? playerScene = GD.Load<PackedScene>(PlayerScenePath);
        if (playerScene is null)
        {
            _hostButton.Disabled = true;
            _joinButton.Disabled = true;
            _joinRoleOption.Disabled = true;
            _addressInput.Editable = false;
            _disconnectButton.Disabled = true;
            SetStatus($"Unavailable: could not load player scene {PlayerScenePath}.");
            GD.PushError($"Could not load player scene: {PlayerScenePath}");
            return;
        }

        _playerScene = playerScene;
        _playerSpawner = GetNode<MultiplayerSpawner>("PlayerSpawner");
        _spawnedPlayers = GetNode<Node2D>("TestArena/SpawnedPlayers");
        _combatNetwork = GetNode<CombatNetwork>("CombatNetwork");
        _roomLobby = GetNode<RoomLobby>("RoomLobby");
        _gameState = GetNode<GameState>("GameState");
        _roundController = GetNode<RoundController>("RoundController");
        _matchController = GetNode<MatchController>("MatchController");
        _networkConnection = GetNode<NetworkConnection>("NetworkConnection");
        _movementNetwork = GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");
        _roundController.Initialize(
            _gameState,
            GetNode<StaticBody2D>("TestArena/TeamABarrier"),
            GetNode<StaticBody2D>("TestArena/TeamBBarrier"));
        _roundController.PhaseChanged += OnRoundPhaseChanged;
        _roundController.RoundResolved += OnRoundResolved;
        _combatNetwork.Initialize(ResolvePlayer);
        _movementNetwork.Initialize(ResolvePlayer);
        _roomLobby.Initialize(_teamASpawnPoints.Length, _teamBSpawnPoints.Length);
        _roomLobby.SetEliminationPresentationResolver(IsPlayerEliminatedForPresentation);

        for (int slot = 0; slot < MaximumPlayersPerTeam; slot++)
        {
            _teamASpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamA/Spawn{slot + 1}");
            _teamBSpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamB/Spawn{slot + 1}");
        }

        _playerSpawner.AddSpawnableScene(PlayerScenePath);
        _playerSpawner.SpawnLimit = MaximumPlayersPerTeam * 2;
        _playerSpawner.Spawned += OnPlayerSpawned;
        _playerSpawner.Despawned += OnPlayerDespawned;

        _hostButton.Pressed += OnHostPressed;
        _joinButton.Pressed += OnJoinPressed;
        _disconnectButton.Pressed += OnDisconnectPressed;
        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _roomLobby.MatchStartRequested += OnMatchStartRequested;
        _roomLobby.MatchEndRequested += OnMatchEndRequested;
        _roomLobby.SpectatorTargetChangeRequested += OnSpectatorTargetChangeRequested;
        _roomLobby.PlayerResumed += OnPlayerResumed;
        _roomLobby.PlayerReservationExpired += OnPlayerReservationExpired;
        _networkConnection.StateChanged += OnConnectionStateChanged;
        _networkConnection.StatusChanged += OnConnectionStatusChanged;
        _networkConnection.PeerConnected += OnPeerConnected;
        _networkConnection.PeerDisconnected += OnPeerDisconnected;
        _networkConnection.ConnectedToServer += OnConnectedToServer;
        _networkConnection.ConnectionLost += OnConnectionLost;
        _roomLobby.RoomChanged += OnRoomChanged;

        SetSessionControls(false);
        SetStatus("Disconnected. Host a room or join by IP.");
    }

    public override void _ExitTree()
    {
        if (_playerSpawner is not null)
        {
            _playerSpawner.Spawned -= OnPlayerSpawned;
            _playerSpawner.Despawned -= OnPlayerDespawned;
        }

        if (_hostButton is not null)
        {
            _hostButton.Pressed -= OnHostPressed;
            _joinButton.Pressed -= OnJoinPressed;
            _disconnectButton.Pressed -= OnDisconnectPressed;
        }

        if (_roundController is not null)
        {
            _roundController.PhaseChanged -= OnRoundPhaseChanged;
            _roundController.RoundResolved -= OnRoundResolved;
        }

        if (_roomLobby is not null)
        {
            _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
            _roomLobby.MatchStartRequested -= OnMatchStartRequested;
            _roomLobby.MatchEndRequested -= OnMatchEndRequested;
            _roomLobby.SpectatorTargetChangeRequested -= OnSpectatorTargetChangeRequested;
            _roomLobby.PlayerResumed -= OnPlayerResumed;
            _roomLobby.PlayerReservationExpired -= OnPlayerReservationExpired;
            _roomLobby.RoomChanged -= OnRoomChanged;
        }

        ResetLocalSession();

        if (_networkConnection is not null)
        {
            _networkConnection.StateChanged -= OnConnectionStateChanged;
            _networkConnection.StatusChanged -= OnConnectionStatusChanged;
            _networkConnection.PeerConnected -= OnPeerConnected;
            _networkConnection.PeerDisconnected -= OnPeerDisconnected;
            _networkConnection.ConnectedToServer -= OnConnectedToServer;
            _networkConnection.ConnectionLost -= OnConnectionLost;
            _networkConnection.Disconnect();
        }
    }

    private void OnHostPressed()
    {
        if (!_networkConnection.StartHost(ServerPort, MaxRemoteClients, out Error error))
        {
            SetStatus($"Could not host: {error}");
            return;
        }

        _roomLobby.CreateHostRoom(Multiplayer.GetUniqueId());
        UpdateSessionStatus();
    }

    private void OnJoinPressed()
    {
        if (_networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
        {
            return;
        }

        string address = _addressInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            SetStatus("Enter the host's Radmin VPN IPv4 address.");
            return;
        }

        if (!_networkConnection.StartClient(address, ServerPort))
        {
            SetStatus("Could not start the connection.");
        }
    }

    private void OnDisconnectPressed()
    {
        CloseSession("Disconnected.");
    }

    private void OnPeerConnected(long peerId)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        // A peer is not a room participant until the server accepts its role request.
        UpdateSessionStatus();
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        // This is one remote participant leaving the host; it must not tear down the host session.
        bool playerReserved = _roomLobby.RemovePeer((int)peerId);
        if (playerReserved)
        {
            SetPlayerControllable((int)peerId, false);
        }
        else
        {
            RemovePlayer((int)peerId);
        }
        UpdateSessionStatus();
    }

    private void OnConnectedToServer()
    {
        if (!_networkConnection.IsConnectionEstablished)
        {
            return;
        }

        string requestedRole = _joinRoleOption.Selected == 1
            ? RoomRoles.Spectator
            : RoomRoles.Player;
        _roomLobby.JoinRoom(requestedRole);
        SetStatus($"Connected as peer {Multiplayer.GetUniqueId()}. Requesting room access...");
    }

    private void OnConnectionLost(string reason)
    {
        ResetLocalSession(preserveResumeToken: true);
        SetStatus(reason);
    }

    private void OnConnectionStateChanged(NetworkConnection.ConnectionState state)
    {
        SetSessionControls(
            state is not NetworkConnection.ConnectionState.Disconnected
                and not NetworkConnection.ConnectionState.Stopping);
    }

    private void OnConnectionStatusChanged(string message)
    {
        SetStatus(message);
    }

    private bool SpawnPlayer(RoomParticipant participant)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.IsServer
            || !_networkConnection.HasPeer
            || participant.Role != RoomRoles.Player
            || participant.PeerId <= 0
            || participant.Team is < 0 or > 1
            || participant.Slot < 0
            || participant.Slot >= MaximumPlayersPerTeam)
        {
            return false;
        }

        if (_playersByPeer.TryGetValue(participant.PeerId, out PlayerController? existingPlayer))
        {
            if (GodotObject.IsInstanceValid(existingPlayer))
            {
                return true;
            }

            _playersByPeer.Remove(participant.PeerId);
        }

        Marker2D spawnPoint = GetSpawnPoint(participant.Team, participant.Slot);

        PlayerController player = _playerScene.Instantiate<PlayerController>();
        player.Name = $"Player_{participant.PeerId}";
        player.OwnerPeerId = participant.PeerId;
        player.TeamId = participant.Team;
        player.BodyColor = participant.Team == 0 ? TeamAColor : TeamBColor;
        player.Position = spawnPoint.Position;
        player.IsControllable = participant.IsConnected;

        _spawnedPlayers.AddChild(player);
        RegisterPlayer(player);
        return true;
    }

    private void OnPlayerSpawned(Node node)
    {
        if (node is PlayerController player)
        {
            RegisterPlayer(player);
            _roomLobby?.RefreshPresentation();
            RefreshSpectatorCamera();
        }
    }

    private void OnPlayerDespawned(Node node)
    {
        if (node is not PlayerController player)
        {
            return;
        }

        UnregisterPlayer(player);
        if (_playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? registeredPlayer)
            && registeredPlayer == player)
        {
            _playersByPeer.Remove(player.OwnerPeerId);
        }

        _roomLobby?.RefreshPresentation();
        RefreshSpectatorCamera();
        UpdateSessionStatus();
    }

    private void RegisterPlayer(PlayerController player)
    {
        // PeerId is a changing transport binding. Keep this subscription until the Player
        // is unregistered so replicated owner changes can update this process's local index.
        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.OwnerPeerIdChanged += OnPlayerOwnerPeerIdChanged;

        if (player.OwnerPeerId <= 0)
        {
            player.InputUpdated -= OnPlayerInputUpdated;
            player.ShotRequested -= OnPlayerShotRequested;
            player.Eliminated -= OnPlayerEliminated;
            return;
        }

        if (_playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? existingPlayer))
        {
            if (existingPlayer == player)
            {
                return;
            }

            UnregisterPlayer(existingPlayer);
        }

        _playersByPeer[player.OwnerPeerId] = player;
        player.InputUpdated -= OnPlayerInputUpdated;
        player.InputUpdated += OnPlayerInputUpdated;
        player.ShotRequested -= OnPlayerShotRequested;
        player.ShotRequested += OnPlayerShotRequested;
        player.Eliminated -= OnPlayerEliminated;
        player.Eliminated += OnPlayerEliminated;

        _roomLobby?.RefreshPresentation();
        RefreshSpectatorCamera();
        UpdateSessionStatus();
    }

    private void OnPlayerOwnerPeerIdChanged(PlayerController player)
    {
        // Remove every old key for this exact replica before indexing its current PeerId.
        // This also handles the unowned (PeerId 0) state without leaving stale RPC lookups.
        List<int> previousPeerIds = new();
        foreach (KeyValuePair<int, PlayerController> entry in _playersByPeer)
        {
            if (entry.Value == player)
            {
                previousPeerIds.Add(entry.Key);
            }
        }

        foreach (int previousPeerId in previousPeerIds)
        {
            _playersByPeer.Remove(previousPeerId);
            _combatNetwork?.ForgetPlayer(previousPeerId);
        }

        RegisterPlayer(player);
    }

    private void SetPlayerControllable(int peerId, bool controllable)
    {
        if (_playersByPeer.TryGetValue(peerId, out PlayerController? player)
            && GodotObject.IsInstanceValid(player)
            && player.OwnerPeerId == peerId)
        {
            player.RetainAvatarUntilRoundReset = !controllable;
            player.IsControllable = controllable;
        }
    }

    private void OnPlayerEliminated(PlayerController player)
    {
        if (_networkConnection.IsServer
            && _roomLobby.IsMatchActive
            && player.OwnerPeerId > 0
            && _matchController.TryGetMatchPlayerId(player.OwnerPeerId, out int matchPlayerId)
            && _roundController.TryMarkEliminated(matchPlayerId))
        {
            _roomLobby.RefreshEliminationPresentation();
        }
    }

    private bool IsPlayerEliminatedForPresentation(int peerId)
    {
        return _matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId)
            && _roundController.IsEliminated(matchPlayerId);
    }

    private void OnPlayerResumed(int previousPeerId, int newPeerId)
    {
        // RoomLobby emits this only after validating the resume token and reservation.
        // Rebind Match identity even when an eliminated Player no longer has an Avatar node.
        if (_roomLobby.IsMatchActive
            && !_matchController.TryRebindPeerId(previousPeerId, newPeerId))
        {
            GD.PushError(
                $"[Match][Host] Could not rebind MatchPlayerId from PeerId {previousPeerId} to {newPeerId}.");
            return;
        }

        if (!_playersByPeer.TryGetValue(previousPeerId, out PlayerController? player))
        {
            return;
        }

        _playersByPeer.Remove(previousPeerId);
        if (!GodotObject.IsInstanceValid(player))
        {
            _combatNetwork?.ForgetPlayer(previousPeerId);
            return;
        }

        UnregisterPlayer(player);
        bool stillEliminated = _roomLobby.IsMatchActive
            && _matchController.TryGetMatchPlayerId(newPeerId, out int matchPlayerId)
            && _roundController.IsEliminated(matchPlayerId);
        player.OwnerPeerId = newPeerId;
        player.RetainAvatarUntilRoundReset = stillEliminated;
        player.IsControllable = !stillEliminated;
        RegisterPlayer(player);
    }

    private void OnPlayerReservationExpired(int peerId)
    {
        if (_networkConnection.IsServer
            && _matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId))
        {
            _matchController.TryMarkForfeited(matchPlayerId);
        }

        if (!_playersByPeer.Remove(peerId, out PlayerController? player))
        {
            return;
        }

        if (!GodotObject.IsInstanceValid(player))
        {
            _combatNetwork?.ForgetPlayer(peerId);
            return;
        }

        UnregisterPlayer(player);
        player.RetainAvatarUntilRoundReset = false;
        player.IsControllable = false;
        // Keep a living forfeited character in the world, but remove its old network identity.
        player.OwnerPeerId = 0;
        if (!player.IsAlive)
        {
            // A dead reservation Avatar is retained only until its reservation expires.
            player.StopSessionProcessing();
            player.QueueFree();
        }
    }

    private void RemovePlayer(int peerId)
    {
        if (!_playersByPeer.Remove(peerId, out PlayerController? player))
        {
            return;
        }

        RemovePlayer(player);
    }

    private void RemovePlayer(PlayerController player)
    {
        if (!GodotObject.IsInstanceValid(player))
        {
            return;
        }

        if (_playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? registeredPlayer)
            && registeredPlayer == player)
        {
            _playersByPeer.Remove(player.OwnerPeerId);
        }

        UnregisterPlayer(player);
        player.StopSessionProcessing();
        player.QueueFree();
    }

    private void OnPlayerInputUpdated(
        PlayerController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (!_networkConnection.IsConnectionEstablished || !player.IsLocalPlayer)
        {
            return;
        }

        _movementNetwork.SubmitInput(player, localDirection, targetRotation);
    }

    private void OnMatchStartRequested(IReadOnlyList<RoomParticipant> participants)
    {
        List<MatchPlayerSeed> rosterSeeds = new();
        foreach (RoomParticipant participant in participants)
        {
            if (participant.Role == RoomRoles.Player)
            {
                rosterSeeds.Add(new MatchPlayerSeed(
                    participant.PeerId,
                    participant.Team,
                    participant.Slot));
            }
        }

        MatchRoster candidateRoster;
        try
        {
            candidateRoster = MatchRoster.CreateCandidate(rosterSeeds);
        }
        catch (ArgumentException exception)
        {
            GD.PushError($"[Match][Host] Could not build the candidate MatchRoster: {exception.Message}");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        // Reset side rotation before spawning, but do not publish the roster as active yet.
        if (!_matchController.PrepareMatchStart())
        {
            GD.PushError("[Match][Host] A MatchRoster is already active during Match start.");
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        _roundController.CombatDurationSeconds = Math.Max(1, _roomLobby.RoundTimeSeconds);
        List<int> spawnedPeerIds = new();
        foreach (RoomParticipant participant in participants)
        {
            if (participant.Role != RoomRoles.Player)
            {
                continue;
            }

            if (!SpawnPlayer(participant))
            {
                foreach (int peerId in spawnedPeerIds)
                {
                    RemovePlayer(peerId);
                }

                _matchController.ResetSession();
                _roomLobby.CompleteMatchStart(false);
                return;
            }

            spawnedPeerIds.Add(participant.PeerId);
        }

        // Commit identity only after every Player Avatar has spawned successfully.
        if (!_matchController.CommitMatchStart(candidateRoster))
        {
            foreach (int peerId in spawnedPeerIds)
            {
                RemovePlayer(peerId);
            }

            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        _roomLobby.CompleteMatchStart(true);
    }

    private void OnMatchEndRequested()
    {
        foreach (Node node in _spawnedPlayers.GetChildren())
        {
            if (node is PlayerController player)
            {
                RemovePlayer(player);
            }
        }

        _matchController.EndMatch();
        _roomLobby.CompleteMatchEnd(true);
    }

    private Marker2D GetSpawnPoint(int teamId, int slot)
    {
        int spawnSide = _matchController.GetSpawnSide(teamId);
        return spawnSide == 0 ? _teamASpawnPoints[slot] : _teamBSpawnPoints[slot];
    }

    private void OnRoundPhaseChanged(GameState.RoundPhase phase)
    {
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || phase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        MatchRoster? roster = _matchController.Roster;
        if (roster is null)
        {
            GD.PushError("[Round][Host] Prepare started without a committed MatchRoster.");
            return;
        }

        List<RoomParticipant> participants = _roomLobby.GetPlayerSnapshot();
        foreach (MatchPlayer matchPlayer in roster.Players)
        {
            if (roster.IsForfeited(matchPlayer.MatchPlayerId)
                || !_matchController.TryGetPeerId(matchPlayer.MatchPlayerId, out int peerId))
            {
                continue;
            }

            RoomParticipant? participant = participants.Find(item => item.PeerId == peerId);
            if (participant is null)
            {
                continue;
            }

            Marker2D spawnPoint = GetSpawnPoint(matchPlayer.Team, matchPlayer.Slot);
            PlayerController? player = ResolvePlayer(peerId);
            if (player is not null && GodotObject.IsInstanceValid(player))
            {
                player.RetainAvatarUntilRoundReset = !participant.IsConnected;
                _roundController.ResetPlayerForRound(
                    player,
                    matchPlayer.Team,
                    spawnPoint.Position,
                    participant.IsConnected);
                continue;
            }

            // Only a connected participant may receive a new Avatar. A disconnected
            // reservation must reuse its retained server-side Avatar, never create a duplicate.
            if (participant.IsConnected
                && SpawnPlayer(participant)
                && ResolvePlayer(peerId) is PlayerController respawnedPlayer
                && GodotObject.IsInstanceValid(respawnedPlayer))
            {
                respawnedPlayer.RetainAvatarUntilRoundReset = false;
                _roundController.ResetPlayerForRound(
                    respawnedPlayer,
                    matchPlayer.Team,
                    spawnPoint.Position,
                    controllable: true);
            }
        }

        _roomLobby.RefreshEliminationPresentation();
        RefreshSpectatorCamera();
    }

    private void OnRoundResolved(int winnerTeam)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        bool matchFinished = _matchController.RecordRoundResult(winnerTeam);
        GD.Print(
            $"[Match][Host] Team A {_matchController.TeamAScore} - " +
            $"{_matchController.TeamBScore} Team B. Round winner: " +
            (winnerTeam < 0 ? "Draw" : $"Team {winnerTeam + 1}"));

        if (matchFinished)
        {
            _roomLobby.RequestMatchEnd();
        }
    }

    private void OnMatchActiveChanged(bool active)
    {
        _spectatorTargetPeerId = 0;
        _roundController.SetMatchActive(
            active,
            active && _networkConnection.IsServer ? _matchController.Roster : null);

        if (active)
        {
            _combatNetwork.SetSessionActive(true);
        }
        else
        {
            _combatNetwork.ResetSession();
        }

        RefreshSpectatorCamera();
    }

    private void OnSpectatorTargetChangeRequested(int direction)
    {
        if (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer())
        {
            return;
        }

        List<int> availableTargets = GetAvailableSpectatorTargets();
        if (availableTargets.Count == 0)
        {
            return;
        }

        int currentIndex = availableTargets.IndexOf(_spectatorTargetPeerId);
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int nextIndex = (currentIndex + direction + availableTargets.Count) % availableTargets.Count;
        _spectatorTargetPeerId = availableTargets[nextIndex];
        RefreshSpectatorCamera();
        _roomLobby.ShowSpectatorTarget(_spectatorTargetPeerId);
    }

    private void RefreshSpectatorCamera()
    {
        if (_roomLobby is null)
        {
            return;
        }

        if (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer())
        {
            DisableSpectatorCameras();
            _spectatorTargetPeerId = 0;
            return;
        }

        List<int> availableTargets = GetAvailableSpectatorTargets();
        if (availableTargets.Count == 0)
        {
            DisableSpectatorCameras();
            _spectatorTargetPeerId = 0;
            return;
        }

        if (!availableTargets.Contains(_spectatorTargetPeerId))
        {
            _spectatorTargetPeerId = availableTargets[0];
        }

        foreach (PlayerController player in _playersByPeer.Values)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.SetSpectatorCameraActive(player.OwnerPeerId == _spectatorTargetPeerId);
            }
        }
    }

    private List<int> GetAvailableSpectatorTargets()
    {
        List<int> candidatePeerIds = _roomLobby.IsLocalEliminatedPlayer()
            ? _roomLobby.GetLivingTeammatePeerIds(Multiplayer.GetUniqueId())
            : _roomLobby.GetPlayerPeerIds();

        return candidatePeerIds.FindAll(peerId => ResolvePlayer(peerId) is not null);
    }

    private void DisableSpectatorCameras()
    {
        foreach (PlayerController player in _playersByPeer.Values)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.SetSpectatorCameraActive(false);
            }
        }
    }

    private void OnRoomChanged()
    {
        RefreshSpectatorCamera();

        if (_networkConnection.IsServer && _roomLobby.IsMatchActive)
        {
            _roundController.BroadcastCurrentPhase();
        }

        UpdateSessionStatus();
    }

    private void UpdateSessionStatus()
    {
        if (!_networkConnection.IsConnectionEstablished || !_networkConnection.HasPeer)
        {
            return;
        }

        string role = _networkConnection.IsServer ? "Hosting" : "Connected";
        SetStatus($"{role} · {_roomLobby.GetSummary()}.");
    }

    private void CloseSession(string status)
    {
        ResetLocalSession(preserveResumeToken: _roomLobby.IsMatchActive);
        _networkConnection.Disconnect();
        SetSessionControls(false);
        SetStatus(status);
    }

    private void ResetLocalSession(bool preserveResumeToken = false)
    {
        StopSpawnedPlayerProcessing();

        RunCleanupStep(
            "RoomLobby.ResetSession",
            () => _roomLobby?.ResetSession(preserveResumeToken));
        RunCleanupStep("RoundController.ResetSession", () => _roundController?.ResetSession());
        RunCleanupStep("CombatNetwork.ResetSession", () => _combatNetwork?.ResetSession());
        RunCleanupStep("MatchController.ResetSession", () => _matchController?.ResetSession());

        ReleaseSpawnedPlayers();
        _playersByPeer.Clear();
    }

    private void StopSpawnedPlayerProcessing()
    {
        if (_spawnedPlayers is null)
        {
            return;
        }

        foreach (Node node in _spawnedPlayers.GetChildren())
        {
            if (node is not PlayerController player || !GodotObject.IsInstanceValid(player))
            {
                continue;
            }

            RunCleanupStep($"stop Player {player.Name}", player.StopSessionProcessing);
        }
    }

    private void ReleaseSpawnedPlayers()
    {
        if (_spawnedPlayers is null)
        {
            return;
        }

        foreach (Node node in _spawnedPlayers.GetChildren())
        {
            if (node is not PlayerController player)
            {
                continue;
            }

            bool isValid = GodotObject.IsInstanceValid(player);
            RunCleanupStep($"unregister Player {player.OwnerPeerId}", () => UnregisterPlayer(player));
            if (isValid)
            {
                RunCleanupStep($"queue Player {player.Name} for deletion", player.QueueFree);
            }
        }
    }

    private static void RunCleanupStep(string operation, Action cleanup)
    {
        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            GD.PushWarning(
                $"Session cleanup step '{operation}' failed; continuing teardown. {exception}");
        }
    }

    private void UnregisterPlayer(PlayerController player)
    {
        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;
        player.ShotRequested -= OnPlayerShotRequested;
        player.Eliminated -= OnPlayerEliminated;
        _combatNetwork?.ForgetPlayer(player.OwnerPeerId);
    }

    private PlayerController? ResolvePlayer(int peerId)
    {
        _playersByPeer.TryGetValue(peerId, out PlayerController? player);
        return player;
    }

    private void OnPlayerShotRequested(PlayerController player, long shotId, float aimRotation)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_roomLobby.IsMatchActive)
        {
            player.RejectShot(shotId);
            return;
        }

        _combatNetwork.SubmitShot(player, shotId, aimRotation);
    }

    private void SetSessionControls(bool sessionActive)
    {
        _addressInput.Visible = !sessionActive;
        _joinRoleOption.Visible = !sessionActive;
        _hostButton.Visible = !sessionActive;
        _joinButton.Visible = !sessionActive;
        _hostButton.Disabled = sessionActive;
        _joinButton.Disabled = sessionActive;
        _joinRoleOption.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive;
        _disconnectButton.Visible = sessionActive;
        _disconnectButton.Disabled = !sessionActive;
        _sessionPanel.OffsetBottom = sessionActive ? 150.0f : 300.0f;
        _disconnectButton.Text = _networkConnection.State is NetworkConnection.ConnectionState.Connecting or NetworkConnection.ConnectionState.Reconnecting
            ? "Cancel"
            : "Disconnect";
    }

    private void SetStatus(string message)
    {
        _sessionStatus.Text = message;
    }
}
