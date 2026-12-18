using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

/// <summary>
/// Owns authoritative room configuration, participant roles, lineup, match phase and lobby UI.
/// Main supplies the Player lifecycle callbacks; this node never owns the ENet peer.
/// </summary>
public partial class RoomLobby : CanvasLayer
{
    private const int MaximumPlayersPerTeam = 6;
    private const int MaximumSpectators = 6;
    private const int MaximumRoomParticipants = 18;
    private const string SupportedMapId = "test_arena";
    private const string SupportedGameModeId = "bomb";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<int, RoomParticipant> _participants = new();
    private readonly List<LobbySlot> _teamASlots = new();
    private readonly List<LobbySlot> _teamBSlots = new();

    private Func<RoomParticipant, bool>? _spawnPlayer;
    private Action<int>? _despawnPlayer;
    private Func<int, PlayerController?>? _resolvePlayer;
    private int _teamASpawnCount;
    private int _teamBSpawnCount;
    private bool _sessionActive;
    private string _phase = "Lobby";
    private RoomConfiguration _configuration = new();
    private bool _lineupLocked;
    private bool _roomConfigLocked;
    private int _spectatorTargetPeerId;

    private PanelContainer _panel = null!;
    private Control _configurationContainer = null!;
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
    private OptionButton _mapOption = null!;
    private OptionButton _modeOption = null!;
    private SpinBox _roundTimeInput = null!;
    private SpinBox _roundCountInput = null!;
    private SpinBox _slotsPerTeamInput = null!;
    private SpinBox _spectatorSlotsInput = null!;
    private Button _applyConfigButton = null!;
    private Button _lineupLockButton = null!;
    private Button _configLockButton = null!;
    private Button _startMatchButton = null!;
    private Button _endMatchButton = null!;
    private HBoxContainer _spectatorControls = null!;
    private Button _previousSpectatorButton = null!;
    private Button _nextSpectatorButton = null!;

    public event Action<bool>? MatchActiveChanged;
    public event Action? RoomChanged;

    public bool IsMatchActive => _sessionActive && _phase == "Match";

    public override void _Ready()
    {
        _panel = GetNode<PanelContainer>("LobbyPanel");
        _configurationContainer = GetNode<Control>("LobbyPanel/Layout/Configuration");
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
        _mapOption = GetNode<OptionButton>("LobbyPanel/Layout/Configuration/MapOption");
        _modeOption = GetNode<OptionButton>("LobbyPanel/Layout/Configuration/ModeOption");
        _roundTimeInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/RoundTimeInput");
        _roundCountInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/RoundCountInput");
        _slotsPerTeamInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/SlotsPerTeamInput");
        _spectatorSlotsInput = GetNode<SpinBox>("LobbyPanel/Layout/Configuration/SpectatorSlotsInput");
        _applyConfigButton = GetNode<Button>("LobbyPanel/Layout/Actions/ApplyConfigButton");
        _lineupLockButton = GetNode<Button>("LobbyPanel/Layout/Actions/LineupLockButton");
        _configLockButton = GetNode<Button>("LobbyPanel/Layout/Actions/ConfigLockButton");
        _startMatchButton = GetNode<Button>("LobbyPanel/Layout/Actions/StartMatchButton");
        _endMatchButton = GetNode<Button>("LobbyPanel/Layout/Actions/EndMatchButton");
        _spectatorControls = GetNode<HBoxContainer>("LobbyPanel/Layout/SpectatorControls");
        _previousSpectatorButton = GetNode<Button>("LobbyPanel/Layout/SpectatorControls/PreviousButton");
        _nextSpectatorButton = GetNode<Button>("LobbyPanel/Layout/SpectatorControls/NextButton");

        _joinRoleOption.AddItem(RoomRoles.Player);
        _joinRoleOption.AddItem(RoomRoles.Spectator);
        _roleOption.AddItem(RoomRoles.Player);
        _roleOption.AddItem(RoomRoles.Spectator);
        _mapOption.AddItem("Test Arena");
        _modeOption.AddItem("Bomb objective (draft)");
        _joinRoleOption.Select(0);
        _roleOption.Select(0);
        _mapOption.Select(0);
        _modeOption.Select(0);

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
        _applyConfigButton.Pressed += OnApplyConfigPressed;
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
        _applyConfigButton.Pressed -= OnApplyConfigPressed;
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

    public void Initialize(
        Func<RoomParticipant, bool> spawnPlayer,
        Action<int> despawnPlayer,
        Func<int, PlayerController?> resolvePlayer,
        int teamASpawnCount,
        int teamBSpawnCount)
    {
        _spawnPlayer = spawnPlayer ?? throw new ArgumentNullException(nameof(spawnPlayer));
        _despawnPlayer = despawnPlayer ?? throw new ArgumentNullException(nameof(despawnPlayer));
        _resolvePlayer = resolvePlayer ?? throw new ArgumentNullException(nameof(resolvePlayer));
        _teamASpawnCount = teamASpawnCount;
        _teamBSpawnCount = teamBSpawnCount;
    }

    public void CreateHostRoom(int hostPeerId)
    {
        if (hostPeerId <= 0 || !Multiplayer.IsServer())
        {
            return;
        }

        _sessionActive = true;
        _phase = "Lobby";
        _configuration = new RoomConfiguration();
        _lineupLocked = false;
        _roomConfigLocked = false;
        _participants.Clear();
        _participants[hostPeerId] = new RoomParticipant
        {
            PeerId = hostPeerId,
            Role = RoomRoles.Player,
            Team = 0,
            Slot = 0
        };

        MatchActiveChanged?.Invoke(false);
        BroadcastSnapshot();
    }

    public void JoinRoom(string requestedRole)
    {
        _sessionActive = true;
        _panel.Visible = true;
        if (Multiplayer.IsServer())
        {
            HandleJoinRequest(Multiplayer.GetUniqueId(), requestedRole);
            return;
        }

        RpcId(1, MethodName.RequestJoinRoom, requestedRole);
        _statusLabel.Text = $"Requesting {requestedRole} role...";
        RefreshUi();
    }

    public void ResetSession()
    {
        _sessionActive = false;
        _phase = "Lobby";
        _participants.Clear();
        _configuration = new RoomConfiguration();
        _lineupLocked = false;
        _roomConfigLocked = false;
        _spectatorTargetPeerId = 0;
        _panel.Visible = false;
        MatchActiveChanged?.Invoke(false);
        RoomChanged?.Invoke();
        RefreshSpectatorCamera();
    }

    public void RemovePeer(int peerId)
    {
        if (!_sessionActive || !Multiplayer.IsServer()
            || !_participants.Remove(peerId, out RoomParticipant? participant))
        {
            return;
        }

        if (participant.Role == RoomRoles.Player && IsMatchActive)
        {
            _despawnPlayer?.Invoke(peerId);
        }

        if (_spectatorTargetPeerId == peerId)
        {
            _spectatorTargetPeerId = 0;
        }

        BroadcastSnapshot();
    }

    public void RefreshPresentation()
    {
        RefreshUi();
        RefreshSpectatorCamera();
    }

    public string GetSummary()
    {
        int players = _participants.Values.Count(item => item.Role == RoomRoles.Player);
        int spectators = _participants.Values.Count(item => item.Role == RoomRoles.Spectator);
        return $"{_phase} · {players}/{_configuration.SlotsPerTeam * 2} Players · " +
            $"{spectators}/{_configuration.SpectatorSlots} Spectators";
    }

    private void CreateTeamSlots(
        int teamId,
        VBoxContainer container,
        List<LobbySlot> slots)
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
        if (!_sessionActive)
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
        if (!_sessionActive)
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

    private void OnApplyConfigPressed()
    {
        if (!_sessionActive)
        {
            return;
        }


        RoomConfiguration requested = new()
        {
            MapId = SupportedMapId,
            GameModeId = SupportedGameModeId,
            RoundTimeSeconds = (int)_roundTimeInput.Value,
            RoundCount = (int)_roundCountInput.Value,
            SlotsPerTeam = (int)_slotsPerTeamInput.Value,
            SpectatorSlots = (int)_spectatorSlotsInput.Value
        };

        string payload = JsonSerializer.Serialize(requested, JsonOptions);
        if (Multiplayer.IsServer())
        {
            HandleApplyConfiguration(Multiplayer.GetUniqueId(), payload);
        }
        else
        {
            RpcId(1, MethodName.RequestApplyConfiguration, payload);
        }
    }

    private void OnLineupLockPressed()
    {
        if (!_sessionActive)
        {
            return;
        }


        bool nextValue = !_lineupLocked;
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
        if (!_sessionActive)
        {
            return;
        }


        bool nextValue = !_roomConfigLocked;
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
        if (!_sessionActive)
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
        if (!_sessionActive)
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
        CycleSpectatorTarget(-1);
    }

    private void OnNextSpectatorPressed()
    {
        CycleSpectatorTarget(1);
    }

    private void OnPlayerDropped(int peerId, int team, int slot)
    {
        if (!_sessionActive)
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
    private void RequestJoinRoom(string role)
    {
        if (_sessionActive && Multiplayer.IsServer())
        {
            HandleJoinRequest(Multiplayer.GetRemoteSenderId(), role);
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestRoleChange(int targetPeerId, string role)
    {
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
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
        if (_sessionActive && Multiplayer.IsServer())
        {
            HandleEndMatch(Multiplayer.GetRemoteSenderId());
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveRoomSnapshot(string payload)
    {
        if (!_sessionActive)
        {
            return;
        }

        try
        {
            RoomSnapshot? snapshot = JsonSerializer.Deserialize<RoomSnapshot>(payload, JsonOptions);
            if (snapshot is null || snapshot.Configuration is null || snapshot.Participants is null)
            {
                return;
            }

            _sessionActive = true;
            _phase = snapshot.Phase;
            _configuration = snapshot.Configuration;
            _lineupLocked = snapshot.LineupLocked;
            _roomConfigLocked = snapshot.RoomConfigLocked;
            _participants.Clear();

            foreach (RoomParticipant participant in snapshot.Participants)
            {
                if (participant.PeerId > 0)
                {
                    _participants[participant.PeerId] = participant;
                }
            }

            MatchActiveChanged?.Invoke(IsMatchActive);
            RoomChanged?.Invoke();
            RefreshPresentation();
        }
        catch (JsonException exception)
        {
            GD.PushError($"Could not read room snapshot: {exception.Message}");
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveRoomMessage(string message)
    {
        if (!_sessionActive)
        {
            return;
        }

        RefreshUi();
        _statusLabel.Text = message;
    }

    private void HandleJoinRequest(int peerId, string requestedRole)
    {
        if (!_sessionActive || !Multiplayer.IsServer() || peerId <= 0)
        {
            return;
        }

        if (_participants.ContainsKey(peerId))
        {
            SendSnapshotToPeer(peerId);
            return;
        }

        if (_participants.Count >= MaximumRoomParticipants)
        {
            SendMessageToPeer(peerId, "Room is full (18/18 connections).");
            return;
        }

        if (requestedRole == RoomRoles.Player)
        {
            if (_phase != "Lobby")
            {
                SendMessageToPeer(peerId, "Players cannot join after the match has started.");
                return;
            }

            if (_lineupLocked)
            {
                SendMessageToPeer(peerId, "The lineup is locked. Ask the host to unlock it.");
                return;
            }

            if (!TryFindAvailablePlayerSlot(out int team, out int slot))
            {
                SendMessageToPeer(peerId, "No Player slot is available. Try joining as Spectator.");
                return;
            }

            _participants[peerId] = new RoomParticipant
            {
                PeerId = peerId,
                Role = RoomRoles.Player,
                Team = team,
                Slot = slot
            };
        }
        else if (requestedRole == RoomRoles.Spectator)
        {
            if (GetSpectatorCount() >= _configuration.SpectatorSlots)
            {
                SendMessageToPeer(peerId, "No Spectator slot is available.");
                return;
            }

            _participants[peerId] = new RoomParticipant
            {
                PeerId = peerId,
                Role = RoomRoles.Spectator
            };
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

        if (_phase != "Lobby" || _lineupLocked
            || !_participants.TryGetValue(targetPeerId, out RoomParticipant? participant))
        {
            SendMessageToPeer(senderPeerId, "Role changes are only available while the lineup is unlocked in Lobby.");
            return;
        }

        if (requestedRole == participant.Role)
        {
            return;
        }

        if (requestedRole == RoomRoles.Spectator)
        {
            if (GetSpectatorCount() >= _configuration.SpectatorSlots)
            {
                SendMessageToPeer(senderPeerId, "No Spectator slot is available.");
                return;
            }

            participant.Role = RoomRoles.Spectator;
            participant.Team = -1;
            participant.Slot = -1;
        }
        else if (requestedRole == RoomRoles.Player)
        {
            if (!TryFindAvailablePlayerSlot(out int team, out int slot))
            {
                SendMessageToPeer(senderPeerId, "No Player slot is available.");
                return;
            }

            participant.Role = RoomRoles.Player;
            participant.Team = team;
            participant.Slot = slot;
        }
        else
        {
            return;
        }

        BroadcastSnapshot();
    }

    private void HandleMovePlayer(int senderPeerId, int targetPeerId, int team, int slot)
    {
        if ((!CanHost(senderPeerId) && senderPeerId != targetPeerId)
            || _phase != "Lobby"
            || _lineupLocked
            || team is < 0 or > 1
            || slot < 0
            || slot >= _configuration.SlotsPerTeam
            || !_participants.TryGetValue(targetPeerId, out RoomParticipant? participant)
            || participant.Role != RoomRoles.Player)
        {
            return;
        }

        bool occupied = _participants.Values.Any(item =>
            item.PeerId != targetPeerId
            && item.Role == RoomRoles.Player
            && item.Team == team
            && item.Slot == slot);

        if (occupied)
        {
            SendMessageToPeer(senderPeerId, "That Player slot is already occupied.");
            return;
        }

        participant.Team = team;
        participant.Slot = slot;
        BroadcastSnapshot();
    }

    private void HandleSetLineupLocked(int senderPeerId, bool locked)
    {
        if (!CanHost(senderPeerId) || _phase != "Lobby")
        {
            return;
        }

        if (locked && !HasValidLineup())
        {
            SendMessageToPeer(senderPeerId, "Cannot lock lineup: assign at least one Player to a valid slot.");
            return;
        }

        _lineupLocked = locked;
        BroadcastSnapshot();
    }

    private void HandleSetConfigLocked(int senderPeerId, bool locked)
    {
        if (!CanHost(senderPeerId) || _phase != "Lobby")
        {
            return;
        }

        _roomConfigLocked = locked;
        BroadcastSnapshot();
    }

    private void HandleApplyConfiguration(int senderPeerId, string payload)
    {
        if (!CanHost(senderPeerId) || _phase != "Lobby" || _roomConfigLocked)
        {
            SendMessageToPeer(senderPeerId, "Room configuration cannot be changed in the current state.");
            return;
        }

        RoomConfiguration? requested;
        try
        {
            requested = JsonSerializer.Deserialize<RoomConfiguration>(payload, JsonOptions);
        }
        catch (JsonException)
        {
            SendMessageToPeer(senderPeerId, "Invalid room configuration.");
            return;
        }

        if (requested is null
            || requested.MapId != SupportedMapId
            || requested.GameModeId != SupportedGameModeId
            || requested.RoundTimeSeconds is < 30 or > 300
            || requested.RoundCount is < 1 or > 30
            || requested.SlotsPerTeam is < 1 or > MaximumPlayersPerTeam
            || requested.SpectatorSlots is < 0 or > MaximumSpectators
            || requested.SlotsPerTeam > _teamASpawnCount
            || requested.SlotsPerTeam > _teamBSpawnCount)
        {
            SendMessageToPeer(senderPeerId, "Invalid settings or the selected map lacks enough team spawn points.");
            return;
        }

        bool removesOccupiedSlot = _participants.Values.Any(item =>
            item.Role == RoomRoles.Player && item.Slot >= requested.SlotsPerTeam);

        if (GetSpectatorCount() > requested.SpectatorSlots)
        {
            SendMessageToPeer(senderPeerId, "Remove excess Spectators before reducing spectator capacity.");
            return;
        }

        if (removesOccupiedSlot)
        {
            SendMessageToPeer(senderPeerId, "Move Players out of the slots being removed before reducing team capacity.");
            return;
        }

        _configuration = requested;
        BroadcastSnapshot();
    }

    private void HandleStartMatch(int senderPeerId)
    {
        if (!CanHost(senderPeerId) || _phase != "Lobby")
        {
            return;
        }

        if (!_lineupLocked || !HasValidLineup())
        {
            SendMessageToPeer(senderPeerId, "Lock a valid lineup before starting the match.");
            return;
        }

        List<int> spawnedPeerIds = new();
        foreach (RoomParticipant participant in _participants.Values
            .Where(item => item.Role == RoomRoles.Player)
            .OrderBy(item => item.PeerId))
        {
            if (_spawnPlayer is null || !_spawnPlayer(participant))
            {
                foreach (int peerId in spawnedPeerIds)
                {
                    _despawnPlayer?.Invoke(peerId);
                }

                SendMessageToPeer(senderPeerId, "Could not spawn every Player. Match start was cancelled.");
                return;
            }

            spawnedPeerIds.Add(participant.PeerId);
        }

        _phase = "Match";
        _roomConfigLocked = true;
        MatchActiveChanged?.Invoke(true);
        BroadcastSnapshot();
    }

    private void HandleEndMatch(int senderPeerId)
    {
        if (!CanHost(senderPeerId) || _phase != "Match")
        {
            return;
        }

        foreach (RoomParticipant participant in _participants.Values)
        {
            if (participant.Role == RoomRoles.Player)
            {
                _despawnPlayer?.Invoke(participant.PeerId);
            }
        }

        _phase = "Lobby";
        _lineupLocked = false;
        _roomConfigLocked = false;
        _spectatorTargetPeerId = 0;
        MatchActiveChanged?.Invoke(false);
        BroadcastSnapshot();
    }

    private bool CanHost(int peerId)
    {
        return _sessionActive && Multiplayer.IsServer() && peerId == 1;
    }

    private bool TryFindAvailablePlayerSlot(out int team, out int slot)
    {
        int teamACount = _participants.Values.Count(item =>
            item.Role == RoomRoles.Player && item.Team == 0);
        int teamBCount = _participants.Values.Count(item =>
            item.Role == RoomRoles.Player && item.Team == 1);

        int firstTeam = teamACount <= teamBCount ? 0 : 1;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int candidateTeam = attempt == 0 ? firstTeam : 1 - firstTeam;
            for (int candidateSlot = 0; candidateSlot < _configuration.SlotsPerTeam; candidateSlot++)
            {
                bool occupied = _participants.Values.Any(item =>
                    item.Role == RoomRoles.Player
                    && item.Team == candidateTeam
                    && item.Slot == candidateSlot);

                if (!occupied)
                {
                    team = candidateTeam;
                    slot = candidateSlot;
                    return true;
                }
            }
        }

        team = -1;
        slot = -1;
        return false;
    }

    private bool HasValidLineup()
    {
        HashSet<string> occupiedSlots = new();
        int playerCount = 0;

        foreach (RoomParticipant participant in _participants.Values)
        {
            if (participant.Role != RoomRoles.Player)
            {
                continue;
            }

            playerCount++;
            if (participant.Team is < 0 or > 1
                || participant.Slot < 0
                || participant.Slot >= _configuration.SlotsPerTeam)
            {
                return false;
            }

            string key = $"{participant.Team}:{participant.Slot}";
            if (!occupiedSlots.Add(key))
            {
                return false;
            }
        }

        return playerCount > 0
            && playerCount <= _configuration.SlotsPerTeam * 2
            && _configuration.SlotsPerTeam <= _teamASpawnCount
            && _configuration.SlotsPerTeam <= _teamBSpawnCount;
    }

    private int GetSpectatorCount()
    {
        return _participants.Values.Count(item => item.Role == RoomRoles.Spectator);
    }

    private void BroadcastSnapshot()
    {
        if (!_sessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        RoomSnapshot snapshot = new()
        {
            Phase = _phase,
            Configuration = _configuration,
            LineupLocked = _lineupLocked,
            RoomConfigLocked = _roomConfigLocked,
            Participants = _participants.Values
                .OrderBy(item => item.PeerId)
                .Select(item => new RoomParticipant
                {
                    PeerId = item.PeerId,
                    Role = item.Role,
                    Team = item.Team,
                    Slot = item.Slot
                })
                .ToList()
        };

        Rpc(MethodName.ReceiveRoomSnapshot, JsonSerializer.Serialize(snapshot, JsonOptions));
        RoomChanged?.Invoke();
    }

    private void SendSnapshotToPeer(int peerId)
    {
        if (!_sessionActive || !Multiplayer.IsServer())
        {
            return;
        }

        RoomSnapshot snapshot = new()
        {
            Phase = _phase,
            Configuration = _configuration,
            LineupLocked = _lineupLocked,
            RoomConfigLocked = _roomConfigLocked,
            Participants = _participants.Values
                .OrderBy(item => item.PeerId)
                .Select(item => new RoomParticipant
                {
                    PeerId = item.PeerId,
                    Role = item.Role,
                    Team = item.Team,
                    Slot = item.Slot
                })
                .ToList()
        };

        RpcId(peerId, MethodName.ReceiveRoomSnapshot, JsonSerializer.Serialize(snapshot, JsonOptions));
    }

    private void SendMessageToPeer(int peerId, string message)
    {
        if (!_sessionActive)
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

    private void RefreshUi()
    {
        if (!_sessionActive)
        {
            _panel.Visible = false;
            return;
        }

        int localPeerId = Multiplayer.GetUniqueId();
        _participants.TryGetValue(localPeerId, out RoomParticipant? localParticipant);
        bool isHost = Multiplayer.IsServer();
        bool inLobby = _phase == "Lobby";
        bool inMatch = _phase == "Match";
        bool localIsSpectator = localParticipant?.Role == RoomRoles.Spectator;
        bool canEditLineup = inLobby && !_lineupLocked;
        bool canEditConfig = isHost && inLobby && !_roomConfigLocked;

        if (inMatch && localParticipant?.Role == RoomRoles.Player && !isHost)
        {
            _panel.Visible = false;
            RefreshSpectatorCamera();
            return;
        }

        _panel.Visible = true;
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        _panel.OffsetLeft = 340.0f;
        _panel.OffsetTop = 16.0f;
        _panel.OffsetRight = inMatch ? 700.0f - viewportSize.X : -16.0f;
        _panel.OffsetBottom = inMatch ? 180.0f - viewportSize.Y : -16.0f;
        _headerLabel.Text = $"Room · {_phase} · {_participants.Count}/{MaximumRoomParticipants} connections";
        _joinControls.Visible = !isHost && localParticipant is null;
        _roleControls.Visible = localParticipant is not null && inLobby && !_lineupLocked;
        _configurationContainer.Visible = inLobby;
        _teamsContainer.Visible = inLobby;
        _spectatorsContainer.Visible = inLobby;
        _spectatorControls.Visible = inMatch && localIsSpectator;

        _mapOption.Disabled = !canEditConfig;
        _modeOption.Disabled = !canEditConfig;
        _roundTimeInput.Editable = canEditConfig;
        _roundCountInput.Editable = canEditConfig;
        _slotsPerTeamInput.Editable = canEditConfig;
        _spectatorSlotsInput.Editable = canEditConfig;
        _applyConfigButton.Visible = isHost && inLobby;
        _applyConfigButton.Disabled = !canEditConfig;
        _lineupLockButton.Visible = isHost && inLobby;
        _lineupLockButton.Text = _lineupLocked ? "Unlock lineup" : "Lock lineup";
        _configLockButton.Visible = isHost && inLobby;
        _configLockButton.Text = _roomConfigLocked ? "Unlock room config" : "Lock room config";
        _startMatchButton.Visible = isHost && inLobby;
        _startMatchButton.Disabled = !_lineupLocked || !HasValidLineup();
        _endMatchButton.Visible = isHost && inMatch;

        _roundTimeInput.Value = _configuration.RoundTimeSeconds;
        _roundCountInput.Value = _configuration.RoundCount;
        _slotsPerTeamInput.Value = _configuration.SlotsPerTeam;
        _spectatorSlotsInput.Value = _configuration.SpectatorSlots;

        RefreshTeamSlots(_teamASlots, 0, localPeerId, isHost, canEditLineup);
        RefreshTeamSlots(_teamBSlots, 1, localPeerId, isHost, canEditLineup);

        string[] spectators = _participants.Values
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
                _statusLabel.Text = localIsSpectator
                    ? "Spectating an active Player. Use Previous/Next to change target."
                    : "Match in progress. The host can end the match.";
            }
            else
            {
                _statusLabel.Text = _lineupLocked
                    ? "Lineup locked. The host can still adjust room settings."
                    : "Drag your Player slot to an empty slot. The host can start when ready.";
            }
        }

        RefreshSpectatorCamera();
    }

    private void RefreshTeamSlots(
        List<LobbySlot> slots,
        int team,
        int localPeerId,
        bool isHost,
        bool canEditLineup)
    {
        for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
        {
            LobbySlot slotControl = slots[slotIndex];
            slotControl.Visible = slotIndex < _configuration.SlotsPerTeam;

            RoomParticipant? occupant = _participants.Values.FirstOrDefault(item =>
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

    private void RefreshSpectatorCamera()
    {
        if (!_sessionActive || _resolvePlayer is null)
        {
            return;
        }

        int localPeerId = Multiplayer.HasMultiplayerPeer() ? Multiplayer.GetUniqueId() : 0;
        bool localIsSpectator = _participants.TryGetValue(localPeerId, out RoomParticipant? local)
            && local.Role == RoomRoles.Spectator;

        List<int> availableTargets = _participants.Values
            .Where(item => item.Role == RoomRoles.Player && _resolvePlayer(item.PeerId) is not null)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId)
            .ToList();

        if (!localIsSpectator || availableTargets.Count == 0)
        {
            foreach (int peerId in _participants.Keys)
            {
                _resolvePlayer(peerId)?.SetSpectatorCameraActive(false);
            }

            return;
        }

        if (!availableTargets.Contains(_spectatorTargetPeerId))
        {
            _spectatorTargetPeerId = availableTargets[0];
        }

        foreach (int peerId in availableTargets)
        {
            _resolvePlayer(peerId)?.SetSpectatorCameraActive(peerId == _spectatorTargetPeerId);
        }
    }

    private void CycleSpectatorTarget(int direction)
    {
        List<int> availableTargets = _participants.Values
            .Where(item => item.Role == RoomRoles.Player && _resolvePlayer?.Invoke(item.PeerId) is not null)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId)
            .ToList();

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
        _statusLabel.Text = $"Spectating Peer {_spectatorTargetPeerId}.";
    }
}
