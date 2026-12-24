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
    private readonly RoomReplication _replication = new();
    private readonly List<LobbySlot> _teamASlots = new();
    private readonly List<LobbySlot> _teamBSlots = new();
    private readonly Dictionary<int, (int PeerId, string Role, string Token, ulong ExpiresAt)> _pendingResumeRequests = new();
    private readonly Dictionary<int, bool> _eliminationPresentationByPeerId = new();
    private Func<int, bool>? _isEliminatedResolver;

    private int _teamASpawnCount;
    private int _teamBSpawnCount;
    private string _resumeToken = string.Empty;
    private bool _isEditingConfiguration;

    private PanelContainer _panel = null!;
    private Control _configurationContainer = null!;
    private Label _configurationSummaryLabel = null!;
    private Control _configurationEditor = null!;
    private Control _settingsActionsContainer = null!;
    private Control _hostActionsContainer = null!;
    private Control _teamsContainer = null!;
    private Control _spectatorsContainer = null!;
    private Label _headerLabel = null!;
    private Label _statusLabel = null!;
    private Label _spectatorListLabel = null!;
    private HBoxContainer _joinControls = null!;
    private OptionButton _joinRoleOption = null!;
    private Button _joinRoomButton = null!;
    private HBoxContainer _roleControls = null!;
    private OptionButton _roleOption = null!;
    private Button _changeRoleButton = null!;
    private SpinBox _roundTimeInput = null!;
    private SpinBox _roundCountInput = null!;
    private SpinBox _slotsPerTeamInput = null!;
    private SpinBox _spectatorSlotsInput = null!;
    private Button _editConfigButton = null!;
    private Button _applyConfigButton = null!;
    private Button _cancelConfigButton = null!;
    private Button _lineupLockButton = null!;
    private Button _configLockButton = null!;
    private Button _startMatchButton = null!;
    private Button _endMatchButton = null!;
    private HBoxContainer _spectatorControls = null!;
    private Button _previousSpectatorButton = null!;
    private Button _nextSpectatorButton = null!;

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
        _panel = GetNode<PanelContainer>("LobbyPanel");
        _configurationContainer = GetNode<Control>("LobbyPanel/Layout/Configuration");
        _configurationSummaryLabel = GetNode<Label>("LobbyPanel/Layout/Configuration/Summary");
        _configurationEditor = GetNode<Control>("LobbyPanel/Layout/Configuration/Editor");
        _settingsActionsContainer = GetNode<Control>("LobbyPanel/Layout/Actions/SettingsActions");
        _hostActionsContainer = GetNode<Control>("LobbyPanel/Layout/Actions/HostActions");
        _teamsContainer = GetNode<Control>("LobbyPanel/Layout/Teams");
        _spectatorsContainer = GetNode<Control>("LobbyPanel/Layout/Spectators");
        _headerLabel = GetNode<Label>("LobbyPanel/Layout/Header");
        _statusLabel = GetNode<Label>("LobbyPanel/Layout/Status");
        _spectatorListLabel = GetNode<Label>("LobbyPanel/Layout/Spectators/SpectatorList");
        _joinControls = GetNode<HBoxContainer>("LobbyPanel/Layout/JoinControls");
        _joinRoleOption = GetNode<OptionButton>("LobbyPanel/Layout/JoinControls/JoinRoleOption");
        _joinRoomButton = GetNode<Button>("LobbyPanel/Layout/JoinControls/JoinRoomButton");
        _roleControls = GetNode<HBoxContainer>("LobbyPanel/Layout/RoleControls");
        _roleOption = GetNode<OptionButton>("LobbyPanel/Layout/RoleControls/RoleOption");
        _changeRoleButton = GetNode<Button>("LobbyPanel/Layout/RoleControls/ChangeRoleButton");
        _roundTimeInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/RoundTimeInput");
        _roundCountInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/RoundCountInput");
        _slotsPerTeamInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/SlotsPerTeamInput");
        _spectatorSlotsInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/SpectatorSlotsInput");
        _editConfigButton = GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/EditConfigButton");
        _applyConfigButton = GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/ApplyConfigButton");
        _cancelConfigButton = GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/CancelConfigButton");
        _lineupLockButton = GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
        _configLockButton = GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/RoomActions/ConfigLockButton");
        _startMatchButton = GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");
        _endMatchButton = GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/MatchActions/EndMatchButton");
        _spectatorControls = GetNode<HBoxContainer>("LobbyPanel/Layout/SpectatorControls");
        _previousSpectatorButton = GetNode<Button>("LobbyPanel/Layout/SpectatorControls/PreviousButton");
        _nextSpectatorButton = GetNode<Button>("LobbyPanel/Layout/SpectatorControls/NextButton");

        _joinRoleOption.AddItem(RoomRoles.Player);
        _joinRoleOption.AddItem(RoomRoles.Spectator);
        _roleOption.AddItem(RoomRoles.Player);
        _roleOption.AddItem(RoomRoles.Spectator);
        _joinRoleOption.Select(0);
        _roleOption.Select(0);

        _roundTimeInput.MinValue = 30;
        _roundTimeInput.MaxValue = 300;
        _roundTimeInput.Step = 15;
        _roundCountInput.MinValue = 1;
        _roundCountInput.MaxValue = 30;
        _roundCountInput.Step = 1;
        _slotsPerTeamInput.MinValue = 1;
        _slotsPerTeamInput.MaxValue = MaximumPlayersPerTeam;
        _slotsPerTeamInput.Step = 1;
        _spectatorSlotsInput.MinValue = 0;
        _spectatorSlotsInput.MaxValue = MaximumSpectators;
        _spectatorSlotsInput.Step = 1;

        CreateTeamSlots(0, GetNode<VBoxContainer>("LobbyPanel/Layout/Teams/TeamA/Slots"), _teamASlots);
        CreateTeamSlots(1, GetNode<VBoxContainer>("LobbyPanel/Layout/Teams/TeamB/Slots"), _teamBSlots);

        _joinRoomButton.Pressed += OnJoinRoomPressed;
        _changeRoleButton.Pressed += OnChangeRolePressed;
        _editConfigButton.Pressed += OnEditConfigPressed;
        _applyConfigButton.Pressed += OnApplyConfigPressed;
        _cancelConfigButton.Pressed += OnCancelConfigPressed;
        _lineupLockButton.Pressed += OnLineupLockPressed;
        _configLockButton.Pressed += OnConfigLockPressed;
        _startMatchButton.Pressed += OnStartMatchPressed;
        _endMatchButton.Pressed += OnEndMatchPressed;
        _previousSpectatorButton.Pressed += OnPreviousSpectatorPressed;
        _nextSpectatorButton.Pressed += OnNextSpectatorPressed;

        _panel.Visible = false;
    }

    public override void _ExitTree()
    {
        _joinRoomButton.Pressed -= OnJoinRoomPressed;
        _changeRoleButton.Pressed -= OnChangeRolePressed;
        _editConfigButton.Pressed -= OnEditConfigPressed;
        _applyConfigButton.Pressed -= OnApplyConfigPressed;
        _cancelConfigButton.Pressed -= OnCancelConfigPressed;
        _lineupLockButton.Pressed -= OnLineupLockPressed;
        _configLockButton.Pressed -= OnConfigLockPressed;
        _startMatchButton.Pressed -= OnStartMatchPressed;
        _endMatchButton.Pressed -= OnEndMatchPressed;
        _previousSpectatorButton.Pressed -= OnPreviousSpectatorPressed;
        _nextSpectatorButton.Pressed -= OnNextSpectatorPressed;

        foreach (LobbySlot slot in _teamASlots.Concat(_teamBSlots))
        {
            slot.PlayerDropped -= OnPlayerDropped;
        }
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
        _isEditingConfiguration = false;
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

        _panel.Visible = true;
        if (Multiplayer.IsServer())
        {
            HandleJoinRequest(Multiplayer.GetUniqueId(), requestedRole, _resumeToken);
            return;
        }

        RpcId(1, MethodName.RequestJoinRoom, requestedRole, _resumeToken);
        _statusLabel.Text = $"Requesting {requestedRole} role...";
        RefreshUi();
    }

    public void ResetSession(bool preserveResumeToken = false)
    {
        string resumeToken = preserveResumeToken ? _resumeToken : string.Empty;
        _lifecycle.ResetSession();
        _isEditingConfiguration = false;
        _membership.Reset();
        _pendingResumeRequests.Clear();
        _configuration.Reset();
        _resumeToken = resumeToken;
        _panel.Visible = false;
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

    public void ShowSpectatorTarget(int peerId)
    {
        _statusLabel.Text = $"Spectating Peer {peerId}.";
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

    private void CreateTeamSlots(int teamId, VBoxContainer container, List<LobbySlot> slots)
    {
        for (int slotIndex = 0; slotIndex < MaximumPlayersPerTeam; slotIndex++)
        {
            LobbySlot slot = new();
            slot.Initialize(teamId, slotIndex);
            slot.PlayerDropped += OnPlayerDropped;
            container.AddChild(slot);
            slots.Add(slot);
        }
    }

    private void OnJoinRoomPressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        string role = _joinRoleOption.Selected == 1
            ? RoomRoles.Spectator
            : RoomRoles.Player;
        JoinRoom(role);
    }

    private void OnChangeRolePressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        string role = _roleOption.Selected == 1
            ? RoomRoles.Spectator
            : RoomRoles.Player;
        int localPeerId = Multiplayer.GetUniqueId();

        if (Multiplayer.IsServer())
        {
            HandleRoleChange(localPeerId, localPeerId, role);
        }
        else
        {
            RpcId(1, MethodName.RequestRoleChange, localPeerId, role);
        }
    }

    private void OnEditConfigPressed()
    {
        if (!_lifecycle.IsSessionActive
            || !Multiplayer.IsServer()
            || _lifecycle.Phase != RoomLifecycle.LobbyPhase
            || _configuration.IsLocked)
        {
            return;
        }

        _isEditingConfiguration = true;
        RefreshUi();
    }

    private void OnApplyConfigPressed()
    {
        if (!_lifecycle.IsSessionActive || !_isEditingConfiguration)
        {
            return;
        }

        RoomConfigurationData requested = new()
        {
            MapId = "test_arena",
            GameModeId = "bomb",
            RoundTimeSeconds = (int)_roundTimeInput.Value,
            RoundCount = (int)_roundCountInput.Value,
            SlotsPerTeam = (int)_slotsPerTeamInput.Value,
            SpectatorSlots = (int)_spectatorSlotsInput.Value
        };

        string payload = _replication.SerializeConfiguration(requested);
        if (Multiplayer.IsServer())
        {
            if (HandleApplyConfiguration(Multiplayer.GetUniqueId(), payload))
            {
                _isEditingConfiguration = false;
                RefreshUi();
            }
        }
        else
        {
            RpcId(1, MethodName.RequestApplyConfiguration, payload);
        }
    }

    private void OnCancelConfigPressed()
    {
        _isEditingConfiguration = false;
        RefreshUi();
    }

    private void OnLineupLockPressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        bool nextValue = !_membership.LineupLocked;
        if (Multiplayer.IsServer())
        {
            HandleSetLineupLocked(Multiplayer.GetUniqueId(), nextValue);
        }
        else
        {
            RpcId(1, MethodName.RequestSetLineupLocked, nextValue);
        }
    }

    private void OnConfigLockPressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        bool nextValue = !_configuration.IsLocked;
        if (Multiplayer.IsServer())
        {
            HandleSetConfigLocked(Multiplayer.GetUniqueId(), nextValue);
        }
        else
        {
            RpcId(1, MethodName.RequestSetConfigLocked, nextValue);
        }
    }

    private void OnStartMatchPressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            HandleStartMatch(Multiplayer.GetUniqueId());
        }
        else
        {
            RpcId(1, MethodName.RequestStartMatch);
        }
    }

    private void OnEndMatchPressed()
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            HandleEndMatch(Multiplayer.GetUniqueId());
        }
        else
        {
            RpcId(1, MethodName.RequestEndMatch);
        }
    }

    private void OnPreviousSpectatorPressed()
    {
        SpectatorTargetChangeRequested?.Invoke(-1);
    }

    private void OnNextSpectatorPressed()
    {
        SpectatorTargetChangeRequested?.Invoke(1);
    }

    private void OnPlayerDropped(int peerId, int team, int slot)
    {
        if (!_lifecycle.IsSessionActive)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            HandleMovePlayer(Multiplayer.GetUniqueId(), peerId, team, slot);
        }
        else
        {
            RpcId(1, MethodName.RequestMovePlayer, peerId, team, slot);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestJoinRoom(string role, string resumeToken)
    {
        if (_lifecycle.IsSessionActive && Multiplayer.IsServer())
        {
            HandleJoinRequest(Multiplayer.GetRemoteSenderId(), role, resumeToken);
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
            HandleRoleChange(Multiplayer.GetRemoteSenderId(), targetPeerId, role);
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
            HandleMovePlayer(Multiplayer.GetRemoteSenderId(), targetPeerId, team, slot);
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
            HandleSetLineupLocked(Multiplayer.GetRemoteSenderId(), locked);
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
            HandleSetConfigLocked(Multiplayer.GetRemoteSenderId(), locked);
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
            HandleApplyConfiguration(Multiplayer.GetRemoteSenderId(), payload);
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
            HandleStartMatch(Multiplayer.GetRemoteSenderId());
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
            HandleEndMatch(Multiplayer.GetRemoteSenderId());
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

        if (!_replication.TryDeserializeSnapshot(payload, out RoomSnapshot? snapshot)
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
        _statusLabel.Text = message;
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

        if (!_replication.TryDeserializeConfiguration(payload, out RoomConfigurationData? requested)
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
        string payload = _replication.SerializeSnapshot(snapshot);
        Rpc(MethodName.ReceiveRoomSnapshot, payload);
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
        string payload = _replication.SerializeSnapshot(snapshot);
        RpcId(peerId, MethodName.ReceiveRoomSnapshot, payload);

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
            _statusLabel.Text = message;
            return;
        }

        if (peerId > 0)
        {
            RpcId(peerId, MethodName.ReceiveRoomMessage, message);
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

        RpcId(peerId, MethodName.ReceiveResumeToken, token);
    }

    private static string CreateResumeToken()
    {
        return Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    }

    private void RefreshUi()
    {
        if (!_lifecycle.IsSessionActive)
        {
            _panel.Visible = false;
            _isEditingConfiguration = false;
            return;
        }

        int localPeerId = Multiplayer.GetUniqueId();
        _membership.TryGetParticipant(localPeerId, out RoomParticipant? localParticipant);
        RoomConfigurationData configuration = _configuration.Current;
        bool isHost = Multiplayer.IsServer();
        bool inLobby = _lifecycle.Phase == RoomLifecycle.LobbyPhase;
        bool inMatch = _lifecycle.Phase == RoomLifecycle.MatchPhase;
        bool localIsSpectator = localParticipant?.Role == RoomRoles.Spectator;
        bool localIsEliminatedPlayer = localParticipant?.Role == RoomRoles.Player
            && IsEliminatedForPresentation(localPeerId);
        bool canSpectate = localIsSpectator || localIsEliminatedPlayer;
        bool canEditLineup = inLobby && !_membership.LineupLocked;
        bool canEditConfig = isHost && inLobby && !_configuration.IsLocked;

        if (inMatch
            && localParticipant?.Role == RoomRoles.Player
            && !isHost
            && !localIsEliminatedPlayer)
        {
            _panel.Visible = false;
            return;
        }

        _isEditingConfiguration = _isEditingConfiguration && canEditConfig;
        bool isEditingConfiguration = _isEditingConfiguration;

        _panel.Visible = true;
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        _panel.AnchorLeft = 1.0f;
        _panel.AnchorRight = 1.0f;
        _panel.AnchorTop = inMatch ? 1.0f : 0.0f;
        _panel.AnchorBottom = 1.0f;
        _panel.OffsetLeft = inMatch
            ? -376.0f
            : -Mathf.Min(436.0f, viewportSize.X * 0.5f);
        _panel.OffsetTop = inMatch ? -180.0f : 16.0f;
        _panel.OffsetRight = -16.0f;
        _panel.OffsetBottom = -16.0f;

        _headerLabel.Text = $"Room · {_lifecycle.Phase} · {_membership.Count}/{MaximumRoomParticipants}";
        string mapName = configuration.MapId == "test_arena" ? "Test Arena" : configuration.MapId;
        string modeName = configuration.GameModeId == "bomb" ? "Bomb Objective" : configuration.GameModeId;
        _configurationSummaryLabel.Text =
            $"{mapName} · {modeName}\n" +
            $"{configuration.RoundTimeSeconds}s / round · {configuration.RoundCount} rounds · " +
            $"{configuration.SlotsPerTeam} slots / team · {configuration.SpectatorSlots} spectator slots";
        _configurationSummaryLabel.Visible = inLobby && !isEditingConfiguration;
        _configurationContainer.Visible = inLobby;
        _configurationEditor.Visible = isEditingConfiguration;

        _joinControls.Visible = !isHost && localParticipant is null;
        _roleControls.Visible = localParticipant is not null
            && inLobby
            && !_membership.LineupLocked
            && !isEditingConfiguration;
        _teamsContainer.Visible = inLobby && !isEditingConfiguration;
        _spectatorsContainer.Visible = inLobby && !isEditingConfiguration;
        _spectatorControls.Visible = inMatch && canSpectate;

        _roundTimeInput.Editable = canEditConfig;
        _roundCountInput.Editable = canEditConfig;
        _slotsPerTeamInput.Editable = canEditConfig;
        _spectatorSlotsInput.Editable = canEditConfig;

        _settingsActionsContainer.Visible = isHost
            && inLobby
            && (isEditingConfiguration || !_configuration.IsLocked);
        _editConfigButton.Visible = !isEditingConfiguration && !_configuration.IsLocked;
        _editConfigButton.Disabled = !canEditConfig;
        _applyConfigButton.Visible = isEditingConfiguration;
        _applyConfigButton.Disabled = !canEditConfig;
        _cancelConfigButton.Visible = isEditingConfiguration;

        _hostActionsContainer.Visible = isHost
            && ((inLobby && !isEditingConfiguration) || inMatch);
        _lineupLockButton.Visible = isHost && inLobby;
        _lineupLockButton.Text = _membership.LineupLocked ? "Unlock lineup" : "Lock lineup";
        _configLockButton.Visible = isHost && inLobby;
        _configLockButton.Text = _configuration.IsLocked ? "Unlock settings" : "Lock settings";
        _startMatchButton.Visible = isHost && inLobby && _membership.LineupLocked;
        _startMatchButton.Disabled = !_membership.HasValidLineup(
            configuration.SlotsPerTeam,
            _teamASpawnCount,
            _teamBSpawnCount);
        _endMatchButton.Visible = isHost && inMatch;

        _roundTimeInput.Value = configuration.RoundTimeSeconds;
        _roundCountInput.Value = configuration.RoundCount;
        _slotsPerTeamInput.Value = configuration.SlotsPerTeam;
        _spectatorSlotsInput.Value = configuration.SpectatorSlots;

        RefreshTeamSlots(_teamASlots, 0, localPeerId, isHost, canEditLineup, configuration.SlotsPerTeam);
        RefreshTeamSlots(_teamBSlots, 1, localPeerId, isHost, canEditLineup, configuration.SlotsPerTeam);

        string[] spectators = _membership.Participants
            .Where(item => item.Role == RoomRoles.Spectator)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId == 1 ? "Host" : $"Peer {item.PeerId}")
            .ToArray();
        _spectatorListLabel.Text = spectators.Length == 0
            ? "No Spectators"
            : string.Join(", ", spectators);

        if (localParticipant is not null)
        {
            _roleOption.Select(localParticipant.Role == RoomRoles.Spectator ? 1 : 0);
            if (inMatch)
            {
                _statusLabel.Text = canSpectate
                    ? localIsEliminatedPlayer
                        ? "Eliminated. Spectating a living teammate. Use Previous/Next to change target."
                        : "Spectating an active Player. Use Previous/Next to change target."
                    : "Match in progress. The host can end the match.";
            }
            else if (isEditingConfiguration)
            {
                _statusLabel.Text = "Edit room settings. Other lobby controls are hidden.";
            }
            else
            {
                _statusLabel.Text = _membership.LineupLocked
                    ? "Lineup locked. The host can still adjust room settings."
                    : "Drag your Player slot to an empty slot. The host can start when ready.";
            }
        }
    }

    private void RefreshTeamSlots(
        List<LobbySlot> slots,
        int team,
        int localPeerId,
        bool isHost,
        bool canEditLineup,
        int slotsPerTeam)
    {
        for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
        {
            LobbySlot slotControl = slots[slotIndex];
            slotControl.Visible = slotIndex < slotsPerTeam;

            RoomParticipant? occupant = _membership.Participants.FirstOrDefault(item =>
                item.Role == RoomRoles.Player
                && item.Team == team
                && item.Slot == slotIndex);

            int peerId = occupant?.PeerId ?? 0;
            bool canDrag = peerId > 0 && canEditLineup && (isHost || peerId == localPeerId);
            bool canDrop = canEditLineup && peerId == 0;
            string displayName = peerId == 1 ? "Host" : $"Peer {peerId}";
            slotControl.SetSlot(peerId, displayName, canDrag, canDrop);
        }
    }
}
