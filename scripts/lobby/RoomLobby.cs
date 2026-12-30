using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Coordinates the room's direct child systems and owns Lobby presentation.
/// Player and gameplay lifecycle work is requested from Main through events.
/// </summary>
public partial class RoomLobby : CanvasLayer
{
    private const int MaximumPlayersPerTeam = 6;
    private const int MaximumSpectators = 6;
    private const int MaximumRoomParticipants = 18;
    private const ulong PlayerReservationDurationMilliseconds = 30_000;
    private const ulong PendingResumeTimeoutMilliseconds = 30_000;

    private readonly RoomMembership _membership = new();
    private readonly RoomConfiguration _configuration = new();
    private readonly RoomLifecycle _lifecycle = new();
    private readonly Dictionary<int, (int PeerId, string Role, string Token, ulong ExpiresAt)> _pendingResumeRequests = new();
    private readonly Dictionary<int, bool> _eliminationPresentationByPeerId = new();
    private Func<int, bool>? _isEliminatedResolver;
    private int _teamASpawnCount;
    private int _teamBSpawnCount;
    private string _resumeToken = string.Empty;
    private RoomLobbyView _view = null!;
    private RoomLobbyNetwork _network = null!;

    public event Action<bool>? MatchActiveChanged;
    public event Action? RoomChanged;
    public event Action<IReadOnlyList<RoomParticipant>>? MatchStartRequested;
    public event Action? MatchEndRequested;
    public event Action<int>? SpectatorTargetChangeRequested;
    public event Action<int, int>? PlayerResumed;
    public event Action<int>? PlayerReservationExpired;

    public bool IsMatchActive => _lifecycle.IsMatchActive;
    public bool IsSessionActive => _lifecycle.IsSessionActive;
    public int RoundTimeSeconds => _configuration.Current.RoundTimeSeconds;

    public override void _Process(double delta)
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer())
        {
            return;
        }

        if (_lifecycle.IsMatchActive)
        {
            ExpireReservations();
        }

        ExpirePendingResumeRequests();
    }

    public override void _Ready()
    {
        _view = new RoomLobbyView(this);
        _network = new RoomLobbyNetwork(this);
        _view.Initialize();
        _view.JoinRequested += JoinRoom;
        _view.RoleChangeRequested += OnRoleChangeRequested;
        _view.EditConfigurationRequested += OnEditConfigurationRequested;
        _view.ApplyConfigurationRequested += OnApplyConfigurationRequested;
        _view.CancelConfigurationRequested += OnCancelConfigurationRequested;
        _view.LineupLockRequested += OnLineupLockRequested;
        _view.ConfigLockRequested += OnConfigLockRequested;
        _view.StartMatchRequested += OnStartMatchRequested;
        _view.SpectatorTargetChangeRequested += OnSpectatorTargetChangeRequested;
        _view.PlayerMoveRequested += OnPlayerMoveRequested;
        _view.SetPanelVisible(false);
    }

    public override void _ExitTree()
    {
        if (_view is null) return;
        _view.JoinRequested -= JoinRoom;
        _view.RoleChangeRequested -= OnRoleChangeRequested;
        _view.EditConfigurationRequested -= OnEditConfigurationRequested;
        _view.ApplyConfigurationRequested -= OnApplyConfigurationRequested;
        _view.CancelConfigurationRequested -= OnCancelConfigurationRequested;
        _view.LineupLockRequested -= OnLineupLockRequested;
        _view.ConfigLockRequested -= OnConfigLockRequested;
        _view.StartMatchRequested -= OnStartMatchRequested;
        _view.SpectatorTargetChangeRequested -= OnSpectatorTargetChangeRequested;
        _view.PlayerMoveRequested -= OnPlayerMoveRequested;
        _view.Dispose();
    }

    public void Initialize(int teamASpawnCount, int teamBSpawnCount)
    {
        _teamASpawnCount = teamASpawnCount;
        _teamBSpawnCount = teamBSpawnCount;
    }

    public void SetEliminationPresentationResolver(Func<int, bool> resolver)
    {
        _isEliminatedResolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    }

    public void CreateHostRoom(int hostPeerId)
    {
        if (hostPeerId <= 0 || !Multiplayer.IsServer())
        {
            return;
        }

        _lifecycle.CreateHostRoom();
        _view.SetEditingConfiguration(false);
        _resumeToken = string.Empty;
        _pendingResumeRequests.Clear();
        _eliminationPresentationByPeerId.Clear();
        _configuration.Reset();
        _membership.Reset();
        if (!_membership.TryAddHost(hostPeerId))
        {
            _lifecycle.ResetSession();
            return;
        }

        MatchActiveChanged?.Invoke(false);
        BroadcastSnapshot();
    }

    public void JoinRoom(string requestedRole)
    {
        if (!_lifecycle.IsSessionActive)
        {
            _lifecycle.BeginClientSession();
        }

        _view.SetPanelVisible(true);
        if (Multiplayer.IsServer())
        {
            HandleJoinRequest(Multiplayer.GetUniqueId(), requestedRole, _resumeToken);
            return;
        }

        _network.SendJoinRequest(requestedRole, _resumeToken);
        _view.SetStatus($"Requesting {requestedRole} role...");
        RefreshUi();
    }

    public void ResetSession(bool preserveResumeToken = false)
    {
        string resumeToken = preserveResumeToken ? _resumeToken : string.Empty;
        _lifecycle.ResetSession();
        _view.SetEditingConfiguration(false);
        _membership.Reset();
        _pendingResumeRequests.Clear();
        _configuration.Reset();
        _resumeToken = resumeToken;
        _view.SetPanelVisible(false);
        MatchActiveChanged?.Invoke(false);
        RoomChanged?.Invoke();
    }

    public bool RemovePeer(int peerId)
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer())
        {
            return false;
        }

        ExpireReservations();
        RemovePendingResumeForPeer(peerId);

        if (_lifecycle.IsMatchActive
            && _membership.TryReserveDisconnectedPlayer(
                peerId,
                Time.GetTicksMsec(),
                PlayerReservationDurationMilliseconds))
        {
            BroadcastSnapshot();
            CompletePendingResume(peerId);
            return true;
        }

        if (_membership.TryRemove(peerId, out _))
        {
            BroadcastSnapshot();
        }

        CompletePendingResume(peerId);
        return false;
    }

    public void RefreshPresentation()
    {
        RefreshUi();
    }

    public string GetSummary()
    {
        RoomConfigurationData configuration = _configuration.Current;
        int reservedPlayers = _membership.Participants.Count(item =>
            item.Role == RoomRoles.Player && !item.IsConnected);
        string reservationSummary = reservedPlayers > 0 ? $" · {reservedPlayers} reserved" : string.Empty;
        return $"{_lifecycle.Phase} · {_membership.GetPlayerCount()}/{configuration.SlotsPerTeam * 2} Players{reservationSummary} · " +
            $"{_membership.GetSpectatorCount()}/{configuration.SpectatorSlots} Spectators";
    }

    public bool IsLocalSpectator()
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.HasMultiplayerPeer())
        {
            return false;
        }

        return _membership.TryGetParticipant(Multiplayer.GetUniqueId(), out RoomParticipant? participant)
            && participant?.Role == RoomRoles.Spectator;
    }

    public bool IsLocalEliminatedPlayer()
    {
        return _lifecycle.IsMatchActive
            && Multiplayer.HasMultiplayerPeer()
            && _membership.TryGetParticipant(Multiplayer.GetUniqueId(), out RoomParticipant? participant)
            && participant is not null
            && participant.Role == RoomRoles.Player
            && IsEliminatedForPresentation(participant.PeerId);
    }

    public List<RoomParticipant> GetPlayerSnapshot()
    {
        return _membership.GetPlayerSnapshot();
    }

    public List<RoomParticipant> GetParticipantSnapshot()
    {
        return _membership.GetSnapshot();
    }

    public List<int> GetLivingTeammatePeerIds(int peerId)
    {
        return RoomParticipantPresentation.GetLivingTeammatePeerIds(
            _membership.GetPlayerSnapshot(),
            _eliminationPresentationByPeerId,
            peerId);
    }

    public void RefreshEliminationPresentation()
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            BroadcastSnapshot();
        }
        else
        {
            RoomChanged?.Invoke();
            RefreshPresentation();
        }
    }

    private bool IsEliminatedForPresentation(int peerId)
    {
        if (Multiplayer.HasMultiplayerPeer()
            && Multiplayer.IsServer()
            && _isEliminatedResolver is not null)
        {
            return _isEliminatedResolver(peerId);
        }

        return _eliminationPresentationByPeerId.TryGetValue(peerId, out bool isEliminated)
            && isEliminated;
    }

    private void ApplyEliminationPresentation(IEnumerable<RoomParticipantSnapshot> participants)
    {
        _eliminationPresentationByPeerId.Clear();
        foreach (RoomParticipantSnapshot participant in participants)
        {
            _eliminationPresentationByPeerId[participant.PeerId] = participant.IsEliminated;
        }
    }

    private static RoomParticipant ToRoomParticipant(RoomParticipantSnapshot snapshot)
    {
        return new RoomParticipant
        {
            PeerId = snapshot.PeerId,
            Role = snapshot.Role,
            Team = snapshot.Team,
            Slot = snapshot.Slot,
            IsConnected = snapshot.IsConnected
        };
    }

    public void RequestMatchEnd()
    {
        if (_lifecycle.IsMatchActive && Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer())
        {
            HandleEndMatch(Multiplayer.GetUniqueId());
        }
    }

    public List<int> GetPlayerPeerIds()
    {
        return _membership.GetPlayerPeerIds();
    }

    public List<int> GetLivingPlayerPeerIds()
    {
        return _membership.GetPlayerSnapshot()
            .Where(participant => participant.Role == RoomRoles.Player
                && participant.IsConnected
                && !IsEliminatedForPresentation(participant.PeerId))
            .OrderBy(participant => participant.PeerId)
            .Select(participant => participant.PeerId)
            .ToList();
    }

    public void ShowSpectatorTarget(int peerId)
    {
        _view.SetStatus($"Spectating Peer {peerId}.");
    }

    public void CompleteMatchStart(bool succeeded)
    {
        if (!_lifecycle.CompleteStart(succeeded))
        {
            return;
        }

        if (!succeeded)
        {
            SendMessageToPeer(1, "Could not spawn every Player. Match start was cancelled.");
            return;
        }

        _configuration.SetLocked(true);
        MatchActiveChanged?.Invoke(true);
        BroadcastSnapshot();
    }

    public void CompleteMatchEnd(bool succeeded)
    {
        if (!_lifecycle.CompleteEnd(succeeded))
        {
            return;
        }

        if (!succeeded)
        {
            SendMessageToPeer(1, "Could not complete Match cleanup.");
            return;
        }

        _pendingResumeRequests.Clear();
        _membership.ClearDisconnectedReservations();
        _membership.TrySetLineupLocked(
            false,
            _configuration.Current.SlotsPerTeam,
            _teamASpawnCount,
            _teamBSpawnCount,
            out _);
        _configuration.SetLocked(false);
        MatchActiveChanged?.Invoke(false);
        BroadcastSnapshot();
    }

    private void OnRoleChangeRequested(string role)
    {
        if (!_lifecycle.IsSessionActive) return;
        int localPeerId = Multiplayer.GetUniqueId();
        if (Multiplayer.IsServer()) HandleRoleChange(localPeerId, localPeerId, role);
        else _network.SendRoleChangeRequest(localPeerId, role);
    }

    private void OnEditConfigurationRequested()
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer()
            || _lifecycle.Phase != RoomLifecycle.LobbyPhase || _configuration.IsLocked) return;
        _view.SetEditingConfiguration(true);
        RefreshUi();
    }

    private void OnApplyConfigurationRequested(RoomConfigurationData requested)
    {
        if (!_lifecycle.IsSessionActive || !_view.IsEditingConfiguration) return;
        string payload = _network.SerializeConfiguration(requested);
        if (Multiplayer.IsServer())
        {
            if (HandleApplyConfiguration(Multiplayer.GetUniqueId(), payload))
            {
                _view.SetEditingConfiguration(false);
                RefreshUi();
            }
        }
        else _network.SendApplyConfigurationRequest(payload);
    }

    private void OnCancelConfigurationRequested()
    {
        _view.SetEditingConfiguration(false);
        RefreshUi();
    }

    private void OnLineupLockRequested()
    {
        if (!_lifecycle.IsSessionActive) return;
        bool nextValue = !_membership.LineupLocked;
        if (Multiplayer.IsServer()) HandleSetLineupLocked(Multiplayer.GetUniqueId(), nextValue);
        else _network.SendSetLineupLockedRequest(nextValue);
    }

    private void OnConfigLockRequested()
    {
        if (!_lifecycle.IsSessionActive) return;
        bool nextValue = !_configuration.IsLocked;
        if (Multiplayer.IsServer()) HandleSetConfigLocked(Multiplayer.GetUniqueId(), nextValue);
        else _network.SendSetConfigLockedRequest(nextValue);
    }

    private void OnStartMatchRequested()
    {
        if (!_lifecycle.IsSessionActive) return;
        if (Multiplayer.IsServer()) HandleStartMatch(Multiplayer.GetUniqueId());
        else _network.SendStartMatchRequest();
    }

    private void OnSpectatorTargetChangeRequested(int direction) =>
        SpectatorTargetChangeRequested?.Invoke(direction);

    private void OnPlayerMoveRequested(int peerId, int team, int slot)
    {
        if (!_lifecycle.IsSessionActive) return;
        if (Multiplayer.IsServer()) HandleMovePlayer(Multiplayer.GetUniqueId(), peerId, team, slot);
        else _network.SendMovePlayerRequest(peerId, team, slot);
    }

    private RoomLobbyViewState BuildViewState()
    {
        int localPeerId = Multiplayer.HasMultiplayerPeer() ? Multiplayer.GetUniqueId() : 0;
        _membership.TryGetParticipant(localPeerId, out RoomParticipant? localParticipant);
        RoomConfigurationData configuration = _configuration.Current;
        return new RoomLobbyViewState
        {
            IsSessionActive = _lifecycle.IsSessionActive,
            IsMatchActive = _lifecycle.IsMatchActive,
            Phase = _lifecycle.Phase,
            ParticipantCount = _membership.Count,
            LocalPeerId = localPeerId,
            IsHost = Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer(),
            LocalParticipant = localParticipant,
            Configuration = configuration,
            LineupLocked = _membership.LineupLocked,
            ConfigurationLocked = _configuration.IsLocked,
            HasValidLineup = _membership.HasValidLineup(configuration.SlotsPerTeam, _teamASpawnCount, _teamBSpawnCount),
            Participants = _membership.GetSnapshot()
        };
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestJoinRoom(string role, string resumeToken)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleJoinRequest(_network.GetRemoteSenderPeerId(), role, resumeToken);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestRoleChange(int targetPeerId, string role)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleRoleChange(_network.GetRemoteSenderPeerId(), targetPeerId, role);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestMovePlayer(int targetPeerId, int team, int slot)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleMovePlayer(_network.GetRemoteSenderPeerId(), targetPeerId, team, slot);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSetLineupLocked(bool locked)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleSetLineupLocked(_network.GetRemoteSenderPeerId(), locked);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSetConfigLocked(bool locked)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleSetConfigLocked(_network.GetRemoteSenderPeerId(), locked);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestApplyConfiguration(string payload)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleApplyConfiguration(_network.GetRemoteSenderPeerId(), payload);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestStartMatch()
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleStartMatch(_network.GetRemoteSenderPeerId());
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestEndMatch()
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleEndMatch(_network.GetRemoteSenderPeerId());
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveRoomSnapshot(string payload)
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        if (!_network.TryDeserializeSnapshot(payload, out RoomSnapshot? snapshot)
            || snapshot is null)
        {
            GD.PushError("Could not read room snapshot: invalid payload.");
            return;
        }

        _lifecycle.ApplySnapshot(snapshot.Phase);
        _configuration.ApplySnapshot(snapshot.Configuration, snapshot.RoomConfigLocked);
        _membership.Replace(
            snapshot.Participants.Select(ToRoomParticipant),
            snapshot.LineupLocked);
        ApplyEliminationPresentation(snapshot.Participants);

        MatchActiveChanged?.Invoke(IsMatchActive);
        RoomChanged?.Invoke();
        RefreshPresentation();
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveRoomMessage(string message)
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        RefreshUi();
        _view.SetStatus(message);
    }

    private void HandleJoinRequest(int peerId, string requestedRole, string resumeToken)
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer() || peerId <= 0)
        {
            return;
        }

        if (resumeToken is not null && resumeToken.Length > 128)
        {
            SendMessageToPeer(peerId, "Invalid Player resume token.");
            return;
        }

        ExpirePendingResumeRequests();
        ExpireReservations();
        if (!string.IsNullOrWhiteSpace(resumeToken))
        {
            if (_membership.TryGetPeerIdForResumeToken(resumeToken, out int tokenPeerId)
                && _membership.TryGetParticipant(tokenPeerId, out RoomParticipant? tokenParticipant)
                && tokenParticipant is not null
                && tokenParticipant.IsConnected)
            {
                if (tokenPeerId == peerId)
                {
                    SendSnapshotToPeer(peerId);
                    SendResumeToken(peerId, resumeToken);
                }
                else if (_pendingResumeRequests.TryGetValue(tokenPeerId, out var pendingRequest))
                {
                    string message = pendingRequest.PeerId == peerId
                        ? "Waiting for the previous connection to close; reconnect will resume automatically."
                        : "Another reconnect request is already waiting for this Player.";
                    SendMessageToPeer(peerId, message);
                }
                else
                {
                    _pendingResumeRequests[tokenPeerId] = (
                        peerId,
                        requestedRole,
                        resumeToken,
                        Time.GetTicksMsec() + PendingResumeTimeoutMilliseconds);
                    SendMessageToPeer(
                        peerId,
                        "Waiting for the previous connection to close; reconnect will resume automatically.");
                }

                return;
            }

            if (_membership.TryResumePlayer(
                peerId,
                resumeToken,
                Time.GetTicksMsec(),
                out int previousPeerId,
                out _))
            {
                PlayerResumed?.Invoke(previousPeerId, peerId);
                BroadcastSnapshot();
                SendResumeToken(peerId, resumeToken);
                SendMessageToPeer(peerId, "Reconnected to the existing Player.");
                return;
            }
        }

        if (_membership.TryGetParticipant(peerId, out RoomParticipant? existingParticipant)
            && existingParticipant is not null)
        {
            if (!existingParticipant.IsConnected)
            {
                SendMessageToPeer(peerId, "This PeerId is reserved. Reconnect with its valid Player token.");
                return;
            }

            if (_membership.TryGetResumeToken(peerId, out string? existingToken)
                && existingToken is not null)
            {
                SendResumeToken(peerId, existingToken);
            }

            SendSnapshotToPeer(peerId);
            return;
        }

        if (!string.IsNullOrWhiteSpace(resumeToken) && _lifecycle.IsMatchActive)
        {
            if (!_membership.TryAddSpectator(
                peerId,
                _configuration.Current.SpectatorSlots,
                out string spectatorError))
            {
                SendMessageToPeer(peerId, spectatorError);
                return;
            }

            BroadcastSnapshot();
            SendResumeToken(peerId, string.Empty);
            SendMessageToPeer(peerId, "Player reservation expired or invalid. Joined as Spectator.");
            return;
        }

        if (_membership.Count >= MaximumRoomParticipants)
        {
            SendMessageToPeer(peerId, "Room is full (18/18 participants).");
            return;
        }

        if (requestedRole == RoomRoles.Player)
        {
            if (_lifecycle.Phase != RoomLifecycle.LobbyPhase)
            {
                SendMessageToPeer(peerId, "Players cannot join after the match has started.");
                return;
            }

            if (_membership.LineupLocked)
            {
                SendMessageToPeer(peerId, "The lineup is locked. Ask the host to unlock it.");
                return;
            }

            if (!_membership.TryAddPlayer(
                peerId,
                _configuration.Current.SlotsPerTeam,
                out string error))
            {
                SendMessageToPeer(peerId, error);
                return;
            }

            string newToken = CreateResumeToken();
            if (!_membership.TrySetResumeToken(peerId, newToken))
            {
                _membership.TryRemove(peerId, out _);
                SendMessageToPeer(peerId, "Could not create a Player resume reservation.");
                return;
            }

            BroadcastSnapshot();
            SendResumeToken(peerId, newToken);
            SendMessageToPeer(peerId, $"Joined room as {requestedRole}.");
            return;
        }

        if (requestedRole == RoomRoles.Spectator)
        {
            if (!_membership.TryAddSpectator(
                peerId,
                _configuration.Current.SpectatorSlots,
                out string error))
            {
                SendMessageToPeer(peerId, error);
                return;
            }
        }
        else
        {
            SendMessageToPeer(peerId, "Unknown room role.");
            return;
        }

        BroadcastSnapshot();
        SendMessageToPeer(peerId, $"Joined room as {requestedRole}.");
    }

    private void HandleRoleChange(int senderPeerId, int targetPeerId, string requestedRole)
    {
        if (!CanHost(senderPeerId) && senderPeerId != targetPeerId)
        {
            return;
        }

        if (_lifecycle.Phase != RoomLifecycle.LobbyPhase
            || _membership.LineupLocked
            || !_membership.TryGetParticipant(targetPeerId, out RoomParticipant? currentParticipant)
            || currentParticipant is null)
        {
            SendMessageToPeer(senderPeerId, "Role changes are only available while the lineup is unlocked in Lobby.");
            return;
        }

        if (currentParticipant.Role == requestedRole)
        {
            return;
        }

        if (!_membership.TryChangeRole(
            targetPeerId,
            requestedRole,
            _configuration.Current.SlotsPerTeam,
            _configuration.Current.SpectatorSlots,
            out string error))
        {
            if (!string.IsNullOrEmpty(error))
            {
                SendMessageToPeer(senderPeerId, error);
            }

            return;
        }

        CancelPendingResumeForPeer(targetPeerId);
        if (requestedRole == RoomRoles.Player)
        {
            string resumeToken = CreateResumeToken();
            if (!_membership.TrySetResumeToken(targetPeerId, resumeToken))
            {
                _membership.TryChangeRole(
                    targetPeerId,
                    currentParticipant.Role,
                    _configuration.Current.SlotsPerTeam,
                    _configuration.Current.SpectatorSlots,
                    out _);
                SendMessageToPeer(senderPeerId, "Could not create a Player resume reservation.");
                BroadcastSnapshot();
                return;
            }

            SendResumeToken(targetPeerId, resumeToken);
        }
        else if (requestedRole == RoomRoles.Spectator)
        {
            SendResumeToken(targetPeerId, string.Empty);
        }

        BroadcastSnapshot();
    }

    private void HandleMovePlayer(int senderPeerId, int targetPeerId, int team, int slot)
    {
        if ((!CanHost(senderPeerId) && senderPeerId != targetPeerId)
            || _lifecycle.Phase != RoomLifecycle.LobbyPhase
            || _membership.LineupLocked)
        {
            return;
        }

        if (!_membership.TryMovePlayer(
            targetPeerId,
            team,
            slot,
            _configuration.Current.SlotsPerTeam,
            out string error))
        {
            if (!string.IsNullOrEmpty(error))
            {
                SendMessageToPeer(senderPeerId, error);
            }

            return;
        }

        BroadcastSnapshot();
    }

    private void HandleSetLineupLocked(int senderPeerId, bool locked)
    {
        if (!CanHost(senderPeerId) || _lifecycle.Phase != RoomLifecycle.LobbyPhase)
        {
            return;
        }

        if (!_membership.TrySetLineupLocked(
            locked,
            _configuration.Current.SlotsPerTeam,
            _teamASpawnCount,
            _teamBSpawnCount,
            out string error))
        {
            SendMessageToPeer(senderPeerId, error);
            return;
        }

        BroadcastSnapshot();
    }

    private void HandleSetConfigLocked(int senderPeerId, bool locked)
    {
        if (!CanHost(senderPeerId) || _lifecycle.Phase != RoomLifecycle.LobbyPhase)
        {
            return;
        }

        _configuration.SetLocked(locked);
        BroadcastSnapshot();
    }

    private bool HandleApplyConfiguration(int senderPeerId, string payload)
    {
        if (!CanHost(senderPeerId)
            || _lifecycle.Phase != RoomLifecycle.LobbyPhase
            || _configuration.IsLocked)
        {
            SendMessageToPeer(senderPeerId, "Room configuration cannot be changed in the current state.");
            return false;
        }

        if (!_network.TryDeserializeConfiguration(payload, out RoomConfigurationData? requested)
            || requested is null)
        {
            SendMessageToPeer(senderPeerId, "Invalid room configuration.");
            return false;
        }

        if (!_configuration.TryApply(
            requested,
            _membership.Participants,
            _teamASpawnCount,
            _teamBSpawnCount,
            out string error))
        {
            SendMessageToPeer(senderPeerId, error);
            return false;
        }

        BroadcastSnapshot();
        return true;
    }

    private void HandleStartMatch(int senderPeerId)
    {
        if (!CanHost(senderPeerId) || _lifecycle.Phase != RoomLifecycle.LobbyPhase)
        {
            return;
        }

        if (!_membership.LineupLocked
            || !_membership.HasValidLineup(
                _configuration.Current.SlotsPerTeam,
                _teamASpawnCount,
                _teamBSpawnCount))
        {
            SendMessageToPeer(senderPeerId, "Lock a valid lineup before starting the match.");
            return;
        }

        if (!_lifecycle.TryBeginStart())
        {
            return;
        }

        if (MatchStartRequested is null)
        {
            CompleteMatchStart(false);
            return;
        }

        MatchStartRequested.Invoke(_membership.GetPlayerSnapshot());
    }

    private void HandleEndMatch(int senderPeerId)
    {
        if (!CanHost(senderPeerId) || !_lifecycle.TryBeginEnd())
        {
            return;
        }

        if (MatchEndRequested is null)
        {
            CompleteMatchEnd(false);
            return;
        }

        MatchEndRequested.Invoke();
    }

    private bool CanHost(int peerId)
    {
        return _lifecycle.IsSessionActive && Multiplayer.IsServer() && peerId == 1;
    }

    private RoomSnapshot CreateSnapshot()
    {
        return new RoomSnapshot
        {
            Phase = _lifecycle.Phase,
            Configuration = _configuration.Current,
            LineupLocked = _membership.LineupLocked,
            RoomConfigLocked = _configuration.IsLocked,
            Participants = _membership.GetSnapshot()
                .Select(participant => new RoomParticipantSnapshot
                {
                    PeerId = participant.PeerId,
                    Role = participant.Role,
                    Team = participant.Team,
                    Slot = participant.Slot,
                    IsConnected = participant.IsConnected,
                    IsEliminated = IsEliminatedForPresentation(participant.PeerId)
                })
                .ToList()
        };
    }

    private void BroadcastSnapshot()
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        RoomSnapshot snapshot = CreateSnapshot();
        ApplyEliminationPresentation(snapshot.Participants);
        _network.BroadcastSnapshot(snapshot);
        RoomChanged?.Invoke();
        RefreshPresentation();
    }

    private void SendSnapshotToPeer(int peerId)
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        RoomSnapshot snapshot = CreateSnapshot();
        ApplyEliminationPresentation(snapshot.Participants);
        _network.SendSnapshotToPeer(peerId, snapshot);

        // Let Main send the current Match phase and Bomb objective snapshot after this
        // peer's Room snapshot, including same-PeerId reconnects during an active Match.
        RoomChanged?.Invoke();
    }

    private void SendMessageToPeer(int peerId, string message)
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        if (peerId == Multiplayer.GetUniqueId())
        {
            _view.SetStatus(message);
            return;
        }

        if (peerId > 0)
        {
            _network.SendMessageToPeer(peerId, message);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveResumeToken(string token)
    {
        if (_lifecycle.IsSessionActive && !Multiplayer.IsServer() && token is not null && token.Length <= 128)
        {
            _resumeToken = token;
        }
    }

    private void CancelPendingResumeForPeer(int previousPeerId)
    {
        if (_pendingResumeRequests.Remove(previousPeerId, out var pendingRequest))
        {
            SendMessageToPeer(
                pendingRequest.PeerId,
                "The Player role changed before reconnect completed. Retry Join.");
        }
    }

    private void ExpirePendingResumeRequests()
    {
        ulong nowMilliseconds = Time.GetTicksMsec();
        List<int> expiredPreviousPeerIds = _pendingResumeRequests
            .Where(item => nowMilliseconds >= item.Value.ExpiresAt)
            .Select(item => item.Key)
            .ToList();

        foreach (int previousPeerId in expiredPreviousPeerIds)
        {
            if (_pendingResumeRequests.Remove(previousPeerId, out var pendingRequest))
            {
                SendMessageToPeer(
                    pendingRequest.PeerId,
                    "The previous connection did not close in time. Retry Join.");
            }
        }
    }

    private void RemovePendingResumeForPeer(int peerId)
    {
        List<int> previousPeerIds = _pendingResumeRequests
            .Where(item => item.Value.PeerId == peerId)
            .Select(item => item.Key)
            .ToList();

        foreach (int previousPeerId in previousPeerIds)
        {
            _pendingResumeRequests.Remove(previousPeerId);
        }
    }

    private void CompletePendingResume(int previousPeerId)
    {
        if (!_pendingResumeRequests.Remove(previousPeerId, out var pendingRequest))
        {
            return;
        }

        if (Time.GetTicksMsec() >= pendingRequest.ExpiresAt)
        {
            SendMessageToPeer(pendingRequest.PeerId, "The previous connection did not close in time. Retry Join.");
            return;
        }

        HandleJoinRequest(
            pendingRequest.PeerId,
            pendingRequest.Role,
            pendingRequest.Token);
    }

    private void ExpireReservations()
    {
        List<int> expiredPeerIds = _membership.ExpireReservations(Time.GetTicksMsec());
        if (expiredPeerIds.Count == 0)
        {
            return;
        }

        foreach (int peerId in expiredPeerIds)
        {
            PlayerReservationExpired?.Invoke(peerId);
        }

        BroadcastSnapshot();
    }

    private void SendResumeToken(int peerId, string token)
    {
        if (!_lifecycle.IsSessionActive || !Multiplayer.IsServer() || peerId <= 0)
        {
            return;
        }

        if (peerId == Multiplayer.GetUniqueId())
        {
            _resumeToken = token;
            return;
        }

        _network.SendResumeToken(peerId, token);
    }

    private static string CreateResumeToken()
    {
        return Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    }

    private void RefreshUi() => _view.Refresh(BuildViewState());



}
