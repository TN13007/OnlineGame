using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed class RoomLobbyView
{
    private const int MaximumPlayersPerTeam = 6;
    private const int MaximumRoomParticipants = 18;
    private Node _owner;
    private readonly List<LobbySlot> _teamASlots = new();
    private readonly List<LobbySlot> _teamBSlots = new();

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
    private HBoxContainer _spectatorControls = null!;
    private Button _previousSpectatorButton = null!;
    private Button _nextSpectatorButton = null!;
    private bool _isEditingConfiguration;
    private bool _initialized;

    public event Action<string>? JoinRequested;
    public event Action<string>? RoleChangeRequested;
    public event Action? EditConfigurationRequested;
    public event Action<RoomConfigurationData>? ApplyConfigurationRequested;
    public event Action? CancelConfigurationRequested;
    public event Action? LineupLockRequested;
    public event Action? ConfigLockRequested;
    public event Action? StartMatchRequested;
    public event Action<int>? SpectatorTargetChangeRequested;
    public event Action<int, int, int>? PlayerMoveRequested;
    public bool IsEditingConfiguration => _isEditingConfiguration;

    public RoomLobbyView(Node owner) => _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    public void Initialize()
    {
        if (_initialized) return;
        _panel = _owner.GetNode<PanelContainer>("LobbyPanel");
        _configurationContainer = _owner.GetNode<Control>("LobbyPanel/Layout/Configuration");
        _configurationSummaryLabel = _owner.GetNode<Label>("LobbyPanel/Layout/Configuration/Summary");
        _configurationEditor = _owner.GetNode<Control>("LobbyPanel/Layout/Configuration/Editor");
        _settingsActionsContainer = _owner.GetNode<Control>("LobbyPanel/Layout/Actions/SettingsActions");
        _hostActionsContainer = _owner.GetNode<Control>("LobbyPanel/Layout/Actions/HostActions");
        _teamsContainer = _owner.GetNode<Control>("LobbyPanel/Layout/Teams");
        _spectatorsContainer = _owner.GetNode<Control>("LobbyPanel/Layout/Spectators");
        _headerLabel = _owner.GetNode<Label>("LobbyPanel/Layout/Header");
        _statusLabel = _owner.GetNode<Label>("LobbyPanel/Layout/Status");
        _spectatorListLabel = _owner.GetNode<Label>("LobbyPanel/Layout/Spectators/SpectatorList");
        _joinControls = _owner.GetNode<HBoxContainer>("LobbyPanel/Layout/JoinControls");
        _joinRoleOption = _owner.GetNode<OptionButton>("LobbyPanel/Layout/JoinControls/JoinRoleOption");
        _joinRoomButton = _owner.GetNode<Button>("LobbyPanel/Layout/JoinControls/JoinRoomButton");
        _roleControls = _owner.GetNode<HBoxContainer>("LobbyPanel/Layout/RoleControls");
        _roleOption = _owner.GetNode<OptionButton>("LobbyPanel/Layout/RoleControls/RoleOption");
        _changeRoleButton = _owner.GetNode<Button>("LobbyPanel/Layout/RoleControls/ChangeRoleButton");
        _roundTimeInput = _owner.GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/RoundTimeInput");
        _roundCountInput = _owner.GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/RoundCountInput");
        _slotsPerTeamInput = _owner.GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/SlotsPerTeamInput");
        _spectatorSlotsInput = _owner.GetNode<SpinBox>("LobbyPanel/Layout/Configuration/Editor/SpectatorSlotsInput");
        _editConfigButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/EditConfigButton");
        _applyConfigButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/ApplyConfigButton");
        _cancelConfigButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/SettingsActions/CancelConfigButton");
        _lineupLockButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
        _configLockButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/RoomActions/ConfigLockButton");
        _startMatchButton = _owner.GetNode<Button>("LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");
        _spectatorControls = _owner.GetNode<HBoxContainer>("LobbyPanel/Layout/SpectatorControls");
        _previousSpectatorButton = _owner.GetNode<Button>("LobbyPanel/Layout/SpectatorControls/PreviousButton");
        _nextSpectatorButton = _owner.GetNode<Button>("LobbyPanel/Layout/SpectatorControls/NextButton");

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
        _spectatorSlotsInput.MaxValue = 6;
        _spectatorSlotsInput.Step = 1;

        CreateTeamSlots(0, _owner.GetNode<VBoxContainer>("LobbyPanel/Layout/Teams/TeamA/Slots"), _teamASlots);
        CreateTeamSlots(1, _owner.GetNode<VBoxContainer>("LobbyPanel/Layout/Teams/TeamB/Slots"), _teamBSlots);

        _joinRoomButton.Pressed += OnJoinRoomPressed;
        _changeRoleButton.Pressed += OnChangeRolePressed;
        _editConfigButton.Pressed += OnEditConfigPressed;
        _applyConfigButton.Pressed += OnApplyConfigPressed;
        _cancelConfigButton.Pressed += OnCancelConfigPressed;
        _lineupLockButton.Pressed += OnLineupLockPressed;
        _configLockButton.Pressed += OnConfigLockPressed;
        _startMatchButton.Pressed += OnStartMatchPressed;
        _previousSpectatorButton.Pressed += OnPreviousSpectatorPressed;
        _nextSpectatorButton.Pressed += OnNextSpectatorPressed;
        _panel.Visible = false;
        _initialized = true;
    }

    public void Dispose()
    {
        if (!_initialized) return;
        _joinRoomButton.Pressed -= OnJoinRoomPressed;
        _changeRoleButton.Pressed -= OnChangeRolePressed;
        _editConfigButton.Pressed -= OnEditConfigPressed;
        _applyConfigButton.Pressed -= OnApplyConfigPressed;
        _cancelConfigButton.Pressed -= OnCancelConfigPressed;
        _lineupLockButton.Pressed -= OnLineupLockPressed;
        _configLockButton.Pressed -= OnConfigLockPressed;
        _startMatchButton.Pressed -= OnStartMatchPressed;
        _previousSpectatorButton.Pressed -= OnPreviousSpectatorPressed;
        _nextSpectatorButton.Pressed -= OnNextSpectatorPressed;
        foreach (LobbySlot slot in _teamASlots.Concat(_teamBSlots))
            slot.PlayerDropped -= OnPlayerDropped;
        _initialized = false;

        _teamASlots.Clear();
        _teamBSlots.Clear();
        _owner = null!;
        _panel = null!;
        _configurationContainer = null!;
        _configurationSummaryLabel = null!;
        _configurationEditor = null!;
        _settingsActionsContainer = null!;
        _hostActionsContainer = null!;
        _teamsContainer = null!;
        _spectatorsContainer = null!;
        _headerLabel = null!;
        _statusLabel = null!;
        _spectatorListLabel = null!;
        _joinControls = null!;
        _joinRoleOption = null!;
        _joinRoomButton = null!;
        _roleControls = null!;
        _roleOption = null!;
        _changeRoleButton = null!;
        _roundTimeInput = null!;
        _roundCountInput = null!;
        _slotsPerTeamInput = null!;
        _spectatorSlotsInput = null!;
        _editConfigButton = null!;
        _applyConfigButton = null!;
        _cancelConfigButton = null!;
        _lineupLockButton = null!;
        _configLockButton = null!;
        _startMatchButton = null!;
        _spectatorControls = null!;
        _previousSpectatorButton = null!;
        _nextSpectatorButton = null!;
    }

    public void SetPanelVisible(bool visible)
    {
        if (_initialized)
        {
            _panel.Visible = visible;
        }
    }
    public void SetStatus(string message) => _statusLabel.Text = message;
    public void SetEditingConfiguration(bool editing) => _isEditingConfiguration = editing;

    public void Refresh(RoomLobbyViewState state)
    {
        if (!state.IsSessionActive || state.IsMatchActive)
        {
            _panel.Visible = false;
            _isEditingConfiguration = false;
            return;
        }

        RoomParticipant? localParticipant = state.LocalParticipant;
        RoomConfigurationData configuration = state.Configuration;
        bool inLobby = state.Phase == RoomLifecycle.LobbyPhase;
        bool canEditLineup = inLobby && !state.LineupLocked;
        bool canEditConfig = state.IsHost && inLobby && !state.ConfigurationLocked;
        _isEditingConfiguration &= canEditConfig;
        bool editing = _isEditingConfiguration;

        _panel.Visible = true;
        Vector2 viewportSize = _owner.GetViewport().GetVisibleRect().Size;
        _panel.AnchorLeft = 1.0f;
        _panel.AnchorRight = 1.0f;
        _panel.AnchorTop = 0.0f;
        _panel.AnchorBottom = 1.0f;
        _panel.OffsetLeft = -Mathf.Min(436.0f, viewportSize.X * 0.5f);
        _panel.OffsetTop = 16.0f;
        _panel.OffsetRight = -16.0f;
        _panel.OffsetBottom = -16.0f;

        _headerLabel.Text = $"Room · {state.Phase} · {state.ParticipantCount}/{MaximumRoomParticipants}";
        string mapName = configuration.MapId == "test_arena" ? "Test Arena" : configuration.MapId;
        string modeName = configuration.GameModeId == "bomb" ? "Bomb Objective" : configuration.GameModeId;
        _configurationSummaryLabel.Text =
            $"{mapName} · {modeName}\n" +
            $"{configuration.RoundTimeSeconds}s / round · {configuration.RoundCount} rounds · " +
            $"{configuration.SlotsPerTeam} slots / team · {configuration.SpectatorSlots} spectator slots";
        _configurationSummaryLabel.Visible = inLobby && !editing;
        _configurationContainer.Visible = inLobby;
        _configurationEditor.Visible = editing;
        _joinControls.Visible = !state.IsHost && localParticipant is null;
        _roleControls.Visible = localParticipant is not null && inLobby && !state.LineupLocked && !editing;
        _teamsContainer.Visible = inLobby && !editing;
        _spectatorsContainer.Visible = inLobby && !editing;
        _spectatorControls.Visible = false;

        _roundTimeInput.Editable = canEditConfig;
        _roundCountInput.Editable = canEditConfig;
        _slotsPerTeamInput.Editable = canEditConfig;
        _spectatorSlotsInput.Editable = canEditConfig;
        _settingsActionsContainer.Visible = state.IsHost && inLobby
            && (editing || !state.ConfigurationLocked);
        _editConfigButton.Visible = !editing && !state.ConfigurationLocked;
        _editConfigButton.Disabled = !canEditConfig;
        _applyConfigButton.Visible = editing;
        _applyConfigButton.Disabled = !canEditConfig;
        _cancelConfigButton.Visible = editing;
        _hostActionsContainer.Visible = state.IsHost && inLobby && !editing;
        _lineupLockButton.Visible = state.IsHost && inLobby;
        _lineupLockButton.Text = state.LineupLocked ? "Unlock lineup" : "Lock lineup";
        _configLockButton.Visible = state.IsHost && inLobby;
        _configLockButton.Text = state.ConfigurationLocked ? "Unlock settings" : "Lock settings";
        _startMatchButton.Visible = state.IsHost && inLobby && state.LineupLocked;
        _startMatchButton.Disabled = !state.HasValidLineup;

        _roundTimeInput.Value = configuration.RoundTimeSeconds;
        _roundCountInput.Value = configuration.RoundCount;
        _slotsPerTeamInput.Value = configuration.SlotsPerTeam;
        _spectatorSlotsInput.Value = configuration.SpectatorSlots;
        RefreshTeamSlots(state, 0, _teamASlots, canEditLineup, configuration.SlotsPerTeam);
        RefreshTeamSlots(state, 1, _teamBSlots, canEditLineup, configuration.SlotsPerTeam);

        string[] spectators = state.Participants.Where(item => item.Role == RoomRoles.Spectator)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId == 1 ? "Host" : $"Peer {item.PeerId}")
            .ToArray();
        _spectatorListLabel.Text = spectators.Length == 0 ? "No Spectators" : string.Join(", ", spectators);

        if (localParticipant is not null)
        {
            _roleOption.Select(localParticipant.Role == RoomRoles.Spectator ? 1 : 0);
            _statusLabel.Text = editing
                ? "Edit room settings. Other lobby controls are hidden."
                : state.LineupLocked
                    ? "Lineup locked. The host can still adjust room settings."
                    : "Drag your Player slot to an empty slot. The host can start when ready.";
        }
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

    private void OnJoinRoomPressed() =>
        JoinRequested?.Invoke(_joinRoleOption.Selected == 1 ? RoomRoles.Spectator : RoomRoles.Player);
    private void OnChangeRolePressed() =>
        RoleChangeRequested?.Invoke(_roleOption.Selected == 1 ? RoomRoles.Spectator : RoomRoles.Player);
    private void OnEditConfigPressed() => EditConfigurationRequested?.Invoke();

    private void OnApplyConfigPressed()
    {
        ApplyConfigurationRequested?.Invoke(new RoomConfigurationData
        {
            MapId = "test_arena",
            GameModeId = "bomb",
            RoundTimeSeconds = (int)_roundTimeInput.Value,
            RoundCount = (int)_roundCountInput.Value,
            SlotsPerTeam = (int)_slotsPerTeamInput.Value,
            SpectatorSlots = (int)_spectatorSlotsInput.Value
        });
    }

    private void OnCancelConfigPressed() => CancelConfigurationRequested?.Invoke();
    private void OnLineupLockPressed() => LineupLockRequested?.Invoke();
    private void OnConfigLockPressed() => ConfigLockRequested?.Invoke();
    private void OnStartMatchPressed() => StartMatchRequested?.Invoke();
    private void OnPreviousSpectatorPressed() => SpectatorTargetChangeRequested?.Invoke(-1);
    private void OnNextSpectatorPressed() => SpectatorTargetChangeRequested?.Invoke(1);
    private void OnPlayerDropped(int peerId, int team, int slot) => PlayerMoveRequested?.Invoke(peerId, team, slot);

    private void RefreshTeamSlots(RoomLobbyViewState state, int team, List<LobbySlot> slots, bool canEditLineup, int slotsPerTeam)
    {
        for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
        {
            LobbySlot slotControl = slots[slotIndex];
            slotControl.Visible = slotIndex < slotsPerTeam;
            RoomParticipant? occupant = state.Participants.FirstOrDefault(item =>
                item.Role == RoomRoles.Player && item.Team == team && item.Slot == slotIndex);
            int peerId = occupant?.PeerId ?? 0;
            bool canDrag = peerId > 0 && canEditLineup && (state.IsHost || peerId == state.LocalPeerId);
            bool canDrop = canEditLineup && peerId == 0;
            string displayName = peerId == 1 ? "Host" : $"Peer {peerId}";
            slotControl.SetSlot(peerId, displayName, canDrag, canDrop);
        }
    }
}

public sealed class RoomLobbyViewState
{
    public bool IsSessionActive { get; init; }
    public bool IsMatchActive { get; init; }
    public string Phase { get; init; } = RoomLifecycle.LobbyPhase;
    public int ParticipantCount { get; init; }
    public int LocalPeerId { get; init; }
    public bool IsHost { get; init; }
    public RoomParticipant? LocalParticipant { get; init; }
    public RoomConfigurationData Configuration { get; init; } = new();
    public bool LineupLocked { get; init; }
    public bool ConfigurationLocked { get; init; }
    public bool HasValidLineup { get; init; }
    public IReadOnlyList<RoomParticipant> Participants { get; init; } = Array.Empty<RoomParticipant>();
}
