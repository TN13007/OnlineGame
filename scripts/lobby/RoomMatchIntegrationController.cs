using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Coordinates Room lifecycle events with Match, Character, Round, Bomb, Vision and
/// feature-network owners. Main constructs this controller; it does not own the workflow.
/// </summary>
public sealed class RoomMatchIntegrationController : IDisposable
{
    private RoomLobby _roomLobby;
    private NetworkConnection _networkConnection;
    private MatchController _matchController;
    private RoundController _roundController;
    private MatchCharacterManager _characterManager;
    private BombModeController _bombModeController;
    private BombNetwork _bombNetwork;
    private CharacterInventoryNetwork _inventoryNetwork;
    private MatchEconomyNetwork _matchEconomyNetwork;
    private CombatNetwork _combatNetwork;
    private LocalVisionAdapter _localVisionAdapter;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility;
    private Node2D _arenaRoot;
    private VisionMapSettings? _visionMapSettings;
    private Func<int, int, Vector2> _resolveSpawnPosition;
    private Func<int, bool> _isCharacterEliminated;

    private bool _lastMatchActiveState;
    private bool _attached;

    public RoomMatchIntegrationController(
        RoomLobby roomLobby,
        NetworkConnection networkConnection,
        MatchController matchController,
        RoundController roundController,
        MatchCharacterManager characterManager,
        BombModeController bombModeController,
        BombNetwork bombNetwork,
        CharacterInventoryNetwork inventoryNetwork,
        MatchEconomyNetwork matchEconomyNetwork,
        CombatNetwork combatNetwork,
        LocalVisionAdapter localVisionAdapter,
        HostPlayerVisibilityCoordinator hostPlayerVisibility,
        Node2D arenaRoot,
        VisionMapSettings? visionMapSettings,
        Func<int, int, Vector2> resolveSpawnPosition,
        Func<int, bool> isCharacterEliminated)
    {
        _roomLobby = roomLobby;
        _networkConnection = networkConnection;
        _matchController = matchController;
        _roundController = roundController;
        _characterManager = characterManager;
        _bombModeController = bombModeController;
        _bombNetwork = bombNetwork;
        _inventoryNetwork = inventoryNetwork;
        _matchEconomyNetwork = matchEconomyNetwork;
        _combatNetwork = combatNetwork;
        _localVisionAdapter = localVisionAdapter;
        _hostPlayerVisibility = hostPlayerVisibility;
        _arenaRoot = arenaRoot;
        _visionMapSettings = visionMapSettings;
        _resolveSpawnPosition = resolveSpawnPosition;
        _isCharacterEliminated = isCharacterEliminated;
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _roomLobby.MatchStartRequested += HandleMatchStartRequested;
        _roomLobby.MatchEndRequested += OnMatchEndRequested;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
        _roomLobby.MatchStartRequested -= HandleMatchStartRequested;
        _roomLobby.MatchEndRequested -= OnMatchEndRequested;
        _attached = false;

        _roomLobby = null!;
        _networkConnection = null!;
        _matchController = null!;
        _roundController = null!;
        _characterManager = null!;
        _bombModeController = null!;
        _bombNetwork = null!;
        _inventoryNetwork = null!;
        _matchEconomyNetwork = null!;
        _combatNetwork = null!;
        _localVisionAdapter = null!;
        _hostPlayerVisibility = null!;
        _arenaRoot = null!;
        _visionMapSettings = null;
        _resolveSpawnPosition = null!;
        _isCharacterEliminated = null!;
    }

    public void HandleRoomChanged()
    {
        if (_networkConnection.IsServer && _roomLobby.IsMatchActive)
        {
            _roundController.BroadcastCurrentPhase();
            _bombNetwork.BroadcastCurrentSnapshot();
            _inventoryNetwork.BroadcastCurrentMatchEpoch();
        }
    }

    public void HandleMatchStartRequested(IReadOnlyList<RoomParticipant> participants)
    {
        if (_visionMapSettings is null)
        {
            FailMatchStart("TestArena/VisionSettings is missing.");
            return;
        }

        if (!_visionMapSettings.TryGetProfile(
            out VisionProfile? visionProfile,
            out string visionProfileError)
            || visionProfile is null)
        {
            FailMatchStart($"Invalid map Vision profile. {visionProfileError}");
            return;
        }

        if (!_localVisionAdapter.Initialize(visionProfile, _arenaRoot, out string visionInitError))
        {
            FailMatchStart($"Cannot initialize map Vision: {visionInitError}");
            return;
        }

        if (!_bombModeController.ValidateMapSites(out string mapValidationError))
        {
            FailMatchStart($"Cannot start Bomb Mode: {mapValidationError}");
            return;
        }

        List<MatchPlayerSeed> seeds = new();
        foreach (RoomParticipant participant in participants)
        {
            if (participant.Role == RoomRoles.Player)
            {
                seeds.Add(new MatchPlayerSeed(participant.PeerId, participant.Team, participant.Slot));
            }
        }

        MatchRoster candidateRoster;
        try
        {
            candidateRoster = MatchRoster.CreateCandidate(seeds);
        }
        catch (ArgumentException exception)
        {
            FailMatchStart($"Could not build the candidate MatchRoster: {exception.Message}");
            return;
        }

        BombModeRuleset bombModeRuleset = BombModeRuleset.CreatePreset(
            mapId: "test_arena",
            startingAttackerTeamId: _matchController.StartingAttackerTeamId,
            roomRoundTimeSeconds: Math.Max(1, _roomLobby.RoundTimeSeconds),
            prepareDurationSeconds: _roundController.PrepareDurationSeconds,
            resultDurationSeconds: _roundController.ResultDurationSeconds);

        if (!_matchController.PrepareMatchStart(bombModeRuleset.MatchRules))
        {
            GD.PushError("[Match][Host] A MatchRuntime or MatchRoster is already active during Match start.");
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_hostPlayerVisibility.Initialize(
            _characterManager,
            _roomLobby,
            _arenaRoot,
            visionProfile,
            _isCharacterEliminated,
            out string visibilityInitError))
        {
            GD.PushError($"[Match][Host] Cannot initialize authoritative Player visibility: {visibilityInitError}");
            _localVisionAdapter.ClearObserver();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_characterManager.CreateCharactersForMatch(candidateRoster, participants, _resolveSpawnPosition))
        {
            _hostPlayerVisibility.Clear();
            _characterManager.ReleaseAllCharacters();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_matchController.CommitMatchStart(candidateRoster))
        {
            _hostPlayerVisibility.Clear();
            _characterManager.ReleaseAllCharacters();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        MatchTimingRules timing = bombModeRuleset.MatchRules.Timing;
        _roundController.ConfigureMatchTiming(
            timing.PrepareDurationSeconds,
            timing.RoundDurationSeconds,
            timing.ResultDurationSeconds);
        _bombModeController.ConfigureMatchRules(bombModeRuleset);
        _roomLobby.CompleteMatchStart(true);
    }

    private void FailMatchStart(string reason)
    {
        GD.PushError($"[Match][Host] Cannot start Match: {reason}");
        _matchController.ResetSession();
        _roomLobby.CompleteMatchStart(false);
    }

    private void OnMatchEndRequested()
    {
        _hostPlayerVisibility.Clear();
        _characterManager.ReleaseAllCharacters();
        _localVisionAdapter.ClearObserver();
        _matchController.EndMatch();
        _roomLobby.CompleteMatchEnd(true);
    }

    private void OnMatchActiveChanged(bool active)
    {
        if (_lastMatchActiveState != active)
        {
            _lastMatchActiveState = active;
            _hostPlayerVisibility.SetMatchActive(active);
        }

        _bombModeController.SetMatchActive(active);
        _bombNetwork.SetSessionActive(active);
        _bombNetwork.SetMatchActive(active);
        _inventoryNetwork.SetMatchActive(active);
        _matchEconomyNetwork.SetMatchActive(active);
        _roundController.SetCombatResolutionOwnedExternally(active);
        _roundController.SetMatchActive(
            active,
            active && _networkConnection.IsServer ? _matchController.Roster : null);

        if (active)
        {
            _combatNetwork.SetSessionActive(true);
            ConfigureLocalVisionFromMap();
        }
        else
        {
            _combatNetwork.ResetSession();
            _localVisionAdapter.ClearObserver();
        }

        if (active && _networkConnection.IsServer)
        {
            _matchEconomyNetwork.PublishAllBalances();
        }
    }

    private void ConfigureLocalVisionFromMap()
    {
        if (_visionMapSettings is null)
        {
            GD.PushError("[Match] Cannot initialize local Vision: TestArena/VisionSettings is missing.");
            return;
        }

        if (!_visionMapSettings.TryGetProfile(out VisionProfile? profile, out string profileError)
            || profile is null)
        {
            GD.PushError($"[Match] Cannot initialize local Vision: {profileError}");
            return;
        }

        if (!_localVisionAdapter.Initialize(profile, _arenaRoot, out string setupError))
        {
            GD.PushError($"[Match] Could not initialize local Vision: {setupError}");
        }
    }
}
