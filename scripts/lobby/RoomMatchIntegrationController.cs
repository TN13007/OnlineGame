using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Coordinates Room lifecycle events with Match, Avatar, Round, Bomb, Vision and
/// feature-network owners. Main constructs this controller; it does not own the workflow.
/// </summary>
public sealed class RoomMatchIntegrationController : IDisposable
{
    private readonly RoomLobby _roomLobby;
    private readonly NetworkConnection _networkConnection;
    private readonly MatchController _matchController;
    private readonly RoundController _roundController;
    private readonly MatchAvatarManager _avatarManager;
    private readonly BombModeController _bombModeController;
    private readonly BombNetwork _bombNetwork;
    private readonly PlayerInventoryNetwork _inventoryNetwork;
    private readonly MatchEconomyNetwork _matchEconomyNetwork;
    private readonly CombatNetwork _combatNetwork;
    private readonly LocalVisionAdapter _localVisionAdapter;
    private readonly HostPlayerVisibilityCoordinator _hostPlayerVisibility;
    private readonly Node2D _arenaRoot;
    private readonly VisionMapSettings? _visionMapSettings;
    private readonly Func<int, int, Vector2> _resolveSpawnPosition;

    private bool _lastMatchActiveState;
    private bool _attached;

    public RoomMatchIntegrationController(
        RoomLobby roomLobby,
        NetworkConnection networkConnection,
        MatchController matchController,
        RoundController roundController,
        MatchAvatarManager avatarManager,
        BombModeController bombModeController,
        BombNetwork bombNetwork,
        PlayerInventoryNetwork inventoryNetwork,
        MatchEconomyNetwork matchEconomyNetwork,
        CombatNetwork combatNetwork,
        LocalVisionAdapter localVisionAdapter,
        HostPlayerVisibilityCoordinator hostPlayerVisibility,
        Node2D arenaRoot,
        VisionMapSettings? visionMapSettings,
        Func<int, int, Vector2> resolveSpawnPosition)
    {
        _roomLobby = roomLobby;
        _networkConnection = networkConnection;
        _matchController = matchController;
        _roundController = roundController;
        _avatarManager = avatarManager;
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
        _roomLobby.PlayerResumed += OnPlayerResumed;
        _roomLobby.PlayerReservationExpired += HandlePlayerReservationExpired;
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
        _roomLobby.PlayerResumed -= OnPlayerResumed;
        _roomLobby.PlayerReservationExpired -= HandlePlayerReservationExpired;
        _attached = false;
    }

    public bool IsPlayerEliminatedForPresentation(int peerId)
    {
        return _matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId)
            && _roundController.IsEliminated(matchPlayerId);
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

    private void OnPlayerResumed(int previousPeerId, int newPeerId)
    {
        if (!_roomLobby.IsMatchActive)
        {
            return;
        }

        _hostPlayerVisibility.RemovePeer(previousPeerId);
        _hostPlayerVisibility.RemovePeer(newPeerId);
        if (!_matchController.TryGetMatchPlayerId(previousPeerId, out int matchPlayerId)
            || !_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out _)
            || !_matchController.TryRebindPeerId(previousPeerId, newPeerId))
        {
            GD.PushError(
                $"[Match][Host] Could not rebind the reserved MatchPlayer {previousPeerId} -> {newPeerId}; its Avatar or identity binding is missing.");
            return;
        }

        // The same Avatar is rebound even when the Player was eliminated; Player Domain state blocks gameplay.
        if (!_avatarManager.TryRebind(matchPlayerId, newPeerId, ownerConnected: true))
        {
            GD.PushError(
                $"[Match][Host] MatchPlayerId {matchPlayerId} could not rebind its existing Avatar to PeerId {newPeerId}.");
        }
        else
        {
            _matchEconomyNetwork.PublishBalanceForMatchPlayer(matchPlayerId);
        }
    }

    public void HandlePlayerReservationExpired(int peerId)
    {
        _hostPlayerVisibility.RemovePeer(peerId);
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || !_matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId))
        {
            _avatarManager.ReleaseByPeerId(peerId);
            return;
        }

        if (!_matchController.TryMarkForfeited(matchPlayerId))
        {
            return;
        }

        if (_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player)
            && player is not null)
        {
            _bombModeController.NotifyParticipantUnavailable(matchPlayerId, player.GlobalPosition);
        }

        _bombNetwork.ForgetPeer(peerId);
        // Release before Round can synchronously resolve Combat and end the Match.
        _avatarManager.ReleaseMatchPlayer(matchPlayerId);
        _roundController.TryMarkEliminated(matchPlayerId);
        _roomLobby.RefreshEliminationPresentation();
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
            _avatarManager,
            _roomLobby,
            _arenaRoot,
            visionProfile,
            IsPlayerEliminatedForPresentation,
            out string visibilityInitError))
        {
            GD.PushError($"[Match][Host] Cannot initialize authoritative Player visibility: {visibilityInitError}");
            _localVisionAdapter.ClearObserver();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_avatarManager.CreateForMatch(candidateRoster, participants, _resolveSpawnPosition))
        {
            _hostPlayerVisibility.Clear();
            _avatarManager.ReleaseAll();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_matchController.CommitMatchStart(candidateRoster))
        {
            _hostPlayerVisibility.Clear();
            _avatarManager.ReleaseAll();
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
        _avatarManager.ReleaseAll();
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
