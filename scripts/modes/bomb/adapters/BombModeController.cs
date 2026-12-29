using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;

/// <summary>
/// Host-side Godot adapter that feeds trusted Player and Arena facts into the engine-independent
/// Bomb/Round runtimes. It owns no Avatar or network identity; stable MatchPlayerIds stay internal.
/// </summary>
public partial class BombModeController : Node
{
    [Export(PropertyHint.Range, "0,32,0.5")]
    public float StationarySpeedThreshold { get; set; } = 4.0f;

    [Export(PropertyHint.Range, "0.1,2,0.05")]
    public double InteractionTimeoutSeconds { get; set; } = 0.35;

    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public double SnapshotIntervalSeconds { get; set; } = 0.1;

    private sealed class InteractionState
    {
        public bool IsHeld { get; set; }
        public ulong LastUpdatedTicks { get; set; }
    }

    private MatchController? _matchController;
    private RoundController? _roundController;
    private MatchAvatarManager? _avatarManager;
    private BombSiteArea[] _bombSites = Array.Empty<BombSiteArea>();
    private Marker2D? _bombSpawnPoint;
    private BombWorldObject? _worldObject;
    private BombObjectiveRuntime? _objective;
    private BombRoundRuntime? _roundRuntime;
    private BombModeRuleset? _modeRuleset;
    private readonly Dictionary<int, InteractionState> _interactionStates = new();
    private bool _matchActive;
    private bool _roundEnded;
    private double _snapshotElapsedSeconds;

    public event Action<BombObjectiveEvent, int>? SuccessfulActionCompleted;
    public event Action<BombModeSnapshot>? SnapshotReady;

    public int CurrentRoundIndex =>
        _roundRuntime?.Result?.RoundIndex ?? _matchController?.PlayedRounds + 1 ?? 0;

    public bool Initialize(
        MatchController matchController,
        RoundController roundController,
        MatchAvatarManager avatarManager,
        IEnumerable<BombSiteArea> bombSites,
        Marker2D? bombSpawnPoint,
        BombWorldObject worldObject)
    {
        if (_matchController is not null)
        {
            throw new InvalidOperationException("BombModeController is already initialized.");
        }

        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _avatarManager = avatarManager ?? throw new ArgumentNullException(nameof(avatarManager));
        _bombSpawnPoint = bombSpawnPoint;
        _worldObject = worldObject ?? throw new ArgumentNullException(nameof(worldObject));
        _worldObject.PickupCandidateDetected += OnPickupCandidateDetected;
        _bombSites = (bombSites ?? throw new ArgumentNullException(nameof(bombSites)))
            .Where(site => site is not null && GodotObject.IsInstanceValid(site))
            .OrderBy(site => site.SiteId, StringComparer.Ordinal)
            .ToArray();

        return ValidateMapSites(out _);
    }

    public bool ValidateMapSites(out string error)
    {
        if (_bombSpawnPoint is null || !GodotObject.IsInstanceValid(_bombSpawnPoint))
        {
            error = "The active Bomb map must contain exactly one Marker2D named BombSpawnPoint.";
            return false;
        }

        if (_bombSites.Length == 0)
        {
            error = "The active map must contain at least one BombSiteArea under its BombSites container.";
            return false;
        }

        HashSet<string> siteIds = new(StringComparer.Ordinal);
        foreach (BombSiteArea site in _bombSites)
        {
            if (string.IsNullOrWhiteSpace(site.SiteId))
            {
                error = $"Bomb Site '{site.Name}' has an empty SiteId.";
                return false;
            }

            if (!siteIds.Add(site.SiteId))
            {
                error = $"Bomb Site SiteId '{site.SiteId}' is duplicated in this map.";
                return false;
            }

            if (site.SiteShape is null)
            {
                error = $"Bomb Site '{site.Name}' has no SiteShape resource.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    public void ConfigureMatchRules(BombModeRuleset modeRuleset)
    {
        if (_matchActive)
        {
            throw new InvalidOperationException("Bomb Mode rules cannot change during an active Match.");
        }

        _modeRuleset = modeRuleset ?? throw new ArgumentNullException(nameof(modeRuleset));
    }

    public void SetMatchActive(bool active)
    {
        _matchActive = active;
        _worldObject?.ConfigureAuthority(active && IsServer());
        if (!active)
        {
            ResetSession();
        }
    }

    public void OnRoundPhaseChanged(GameState.RoundPhase phase)
    {
        if (!_matchActive || !IsServer())
        {
            return;
        }

        if (phase == GameState.RoundPhase.Prepare)
        {
            ResetRoundObjective();
            _roundEnded = false;
            PublishSnapshot();
        }
        else if (phase == GameState.RoundPhase.Combat)
        {
            StartRoundObjective();
        }
        else if (phase == GameState.RoundPhase.Result)
        {
            SetPhysicsProcess(false);
            ClearInteractionStates();
            _roundEnded = true;
            PublishSnapshot();
        }
        else if (phase == GameState.RoundPhase.Inactive)
        {
            ResetSession();
        }
    }

    public void SetInteractionHeld(int matchPlayerId, bool isHeld)
    {
        if (matchPlayerId <= 0)
        {
            return;
        }

        if (!isHeld)
        {
            _interactionStates.Remove(matchPlayerId);
            return;
        }

        if (!_matchActive
            || !IsServer()
            || _roundController?.CurrentPhase != GameState.RoundPhase.Combat
            || _matchController is null
            || _matchController.IsForfeited(matchPlayerId)
            || !_matchController.TryGetPeerId(matchPlayerId, out _))
        {
            return;
        }

        if (!_interactionStates.TryGetValue(matchPlayerId, out InteractionState? state))
        {
            state = new InteractionState();
            _interactionStates.Add(matchPlayerId, state);
        }

        state.IsHeld = true;
        state.LastUpdatedTicks = Time.GetTicksMsec();
    }

    /// <summary>
    /// Clears an actor's input and immediately cancels their active objective interaction.
    /// Call before releasing a forfeited Avatar; normal disconnects keep the Avatar alive.
    /// </summary>
    public void NotifyParticipantUnavailable(int matchPlayerId, Vector2 lastAuthoritativePosition)
    {
        _interactionStates.Remove(matchPlayerId);
        if (_objective is null)
        {
            return;
        }

        if (_objective.State.CarrierMatchPlayerId == matchPlayerId
            && _avatarManager is not null
            && _avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? carrier)
            && carrier is not null)
        {
            _worldObject?.SuppressPickupUntilExit(carrier);
            carrier.Inventory.RemoveBombItem();
        }

        NumericsVector2 position = new(lastAuthoritativePosition.X, lastAuthoritativePosition.Y);
        _objective.NotifyParticipantUnavailable(matchPlayerId, position);
    }

    public BombModeSnapshot CreateSnapshot()
    {
        BombObjectiveState? state = _objective?.State;
        int roundIndex = _roundRuntime is not null
            ? _roundRuntime.Result?.RoundIndex ?? _matchController?.PlayedRounds + 1 ?? 0
            : _matchController?.PlayedRounds + 1 ?? 0;

        if (_roundEnded)
        {
            return BombModeSnapshot.Inactive(roundIndex);
        }

        if (state is null)
        {
            return BombModeSnapshot.Inactive(roundIndex);
        }

        Vector2 position = new(state.BombPosition.X, state.BombPosition.Y);
        int carrierPeerId = ResolvePeerId(state.CarrierMatchPlayerId);
        int interactorPeerId = ResolvePeerId(state.ActiveInteractorMatchPlayerId);
        float roundRemaining = (float)(_roundRuntime?.RemainingRoundSeconds ?? 0.0);

        return new BombModeSnapshot(
            roundIndex,
            state.Phase,
            position,
            carrierPeerId,
            interactorPeerId,
            (float)state.PlantProgressSeconds,
            (float)state.DefuseProgressSeconds,
            (float)state.FuseRemainingSeconds,
            roundRemaining);
    }

    /// <summary>
    /// Applies a Host-created snapshot to presentation only. Client replicas never mutate the
    /// BombObjectiveRuntime or derive their own zone/range/role facts.
    /// </summary>
    public void ApplyReplicatedSnapshot(BombModeSnapshot snapshot)
    {
        ApplySnapshot(snapshot);
    }

    public void ResetSession()
    {
        _matchActive = false;
        _roundEnded = false;
        _modeRuleset = null;
        SetPhysicsProcess(false);
        if (_objective is not null)
        {
            _objective.EventEmitted -= OnObjectiveEventEmitted;
            _objective.SuccessfulActionCompleted -= OnSuccessfulActionCompleted;
            _objective.ResetForRound();
        }

        _objective = null;
        _roundRuntime = null;
        _interactionStates.Clear();
        _snapshotElapsedSeconds = 0.0;
        _worldObject?.ConfigureAuthority(false);
        _worldObject?.ResetPickupRestrictions();
        _worldObject?.ApplySnapshot(BombModeSnapshot.Inactive());
        ClearAllBombItems();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_matchActive
            || !IsServer()
            || _roundController?.CurrentPhase != GameState.RoundPhase.Combat
            || _objective is null
            || _roundRuntime is null
            || !double.IsFinite(delta)
            || delta < 0.0)
        {
            return;
        }

        ExpireStaleInteractionInputs();

        List<BombActorSnapshot> actors = BuildActorSnapshots();
        Dictionary<int, BombActorSnapshot> actorsById =
            actors.ToDictionary(actor => actor.MatchPlayerId);

        CancelUnavailableParticipants(actorsById);

        BombActorSnapshot? interactingActor = SelectInteractingActor(actorsById);
        RoundResult? result = _roundRuntime.TickBombRound(
            delta,
            interactingActor,
            _roundController!.CanTeamContinue(0),
            _roundController.CanTeamContinue(1));

        if (result is not null)
        {
            if (!_roundController.TryCommitRoundResult(result))
            {
                GD.PushError(
                    $"[Bomb][Host] Round {result.RoundIndex} resolved by Bomb runtime but RoundController rejected its result.");
            }
        }

        if (_objective is not null && _worldObject is not null)
        {
            _worldObject.GlobalPosition = new Vector2(_objective.State.BombPosition.X, _objective.State.BombPosition.Y);
        }

        _snapshotElapsedSeconds += delta;
        if (_snapshotElapsedSeconds >= SnapshotIntervalSeconds)
        {
            _snapshotElapsedSeconds = 0.0;
            PublishSnapshot();
        }
    }

    private void StartRoundObjective()
    {
        MatchRuntime? matchRuntime = _matchController?.Runtime;
        BombModeRuleset? modeRuleset = _modeRuleset;
        if (matchRuntime is null
            || modeRuleset is null
            || !ReferenceEquals(matchRuntime.Ruleset, modeRuleset.MatchRules)
            || !string.Equals(matchRuntime.Ruleset.GameModeId, BombModeRuleset.GameModeId, StringComparison.Ordinal))
        {
            GD.PushError("[Bomb][Host] Cannot start Bomb Round without its matching frozen BombModeRuleset and MatchRuleset.");
            SetPhysicsProcess(false);
            return;
        }

        BombObjectiveRules bombRules = modeRuleset.ObjectiveRules;

        if (!ValidateMapSites(out string validationError))
        {
            GD.PushError($"[Bomb][Host] Invalid map Bomb Sites: {validationError}");
            SetPhysicsProcess(false);
            return;
        }

        ResetRoundObjective();

        _objective = new BombObjectiveRuntime(bombRules);
        _objective.EventEmitted += OnObjectiveEventEmitted;
        _objective.SuccessfulActionCompleted += OnSuccessfulActionCompleted;
        _roundRuntime = new BombRoundRuntime(
            roundIndex: matchRuntime.PlayedRounds + 1,
            playedRoundsBeforeRound: matchRuntime.PlayedRounds,
            roleAssignment: matchRuntime.Ruleset.RoleAssignment,
            bombObjective: _objective,
            roundDurationSeconds: matchRuntime.Ruleset.Timing.RoundDurationSeconds);

        Vector2 spawnPosition = _bombSpawnPoint!.GlobalPosition;
        if (!_objective.SpawnAt(new NumericsVector2(spawnPosition.X, spawnPosition.Y)))
        {
            GD.PushError("[Bomb][Host] Could not spawn the Bomb at the map-authored BombSpawnPoint.");
            _objective.EventEmitted -= OnObjectiveEventEmitted;
            _objective = null;
            _roundRuntime = null;
            SetPhysicsProcess(false);
            return;
        }

        _snapshotElapsedSeconds = 0.0;
        SetPhysicsProcess(true);
        PublishSnapshot();
    }

    private void ResetRoundObjective()
    {
        SetPhysicsProcess(false);
        if (_objective is not null)
        {
            _objective.EventEmitted -= OnObjectiveEventEmitted;
            _objective.SuccessfulActionCompleted -= OnSuccessfulActionCompleted;
            _objective.ResetForRound();
        }

        _objective = null;
        _roundRuntime = null;
        ClearInteractionStates();
        ClearAllBombItems();
        _worldObject?.ResetPickupRestrictions();
        _worldObject?.ApplySnapshot(BombModeSnapshot.Inactive(CurrentRoundIndex));
        _snapshotElapsedSeconds = 0.0;
    }

    private List<BombActorSnapshot> BuildActorSnapshots()
    {
        List<BombActorSnapshot> actors = new();
        MatchController? matchController = _matchController;
        MatchAvatarManager? avatarManager = _avatarManager;
        MatchRoster? roster = matchController?.Roster;
        MatchRuntime? matchRuntime = matchController?.Runtime;
        if (matchController is null
            || avatarManager is null
            || roster is null
            || matchRuntime is null)
        {
            return actors;
        }

        foreach (MatchPlayer matchPlayer in roster.Players.OrderBy(player => player.MatchPlayerId))
        {
            int matchPlayerId = matchPlayer.MatchPlayerId;
            if (roster.IsForfeited(matchPlayerId)
                || !avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player)
                || player is null)
            {
                continue;
            }

            Vector2 worldPosition = player.GlobalPosition;
            bool nearBomb = _worldObject?.IsBodyInsideDefuseArea(player) == true;
            bool insideSite = _bombSites.Any(site => site.ContainsBody(player));
            bool stationary = player.Velocity.LengthSquared()
                <= StationarySpeedThreshold * StationarySpeedThreshold;

            actors.Add(new BombActorSnapshot(
                matchPlayerId,
                matchController.GetCombatRole(matchPlayer.Team),
                player.IsAlive,
                player.ControlBinding.IsOwnerConnected,
                new NumericsVector2(worldPosition.X, worldPosition.Y),
                stationary,
                insideSite,
                nearBomb,
                IsInteractionHeld(matchPlayerId)));
        }

        return actors;
    }

    private void CancelUnavailableParticipants(
        IReadOnlyDictionary<int, BombActorSnapshot> actorsById)
    {
        if (_objective is null)
        {
            return;
        }

        int? carrierId = _objective.State.CarrierMatchPlayerId;
        if (carrierId is int carrier)
        {
            if (!actorsById.TryGetValue(carrier, out BombActorSnapshot carrierActor))
            {
                Vector2 bombPosition = new(
                    _objective.State.BombPosition.X,
                    _objective.State.BombPosition.Y);
                NotifyParticipantUnavailable(carrier, bombPosition);
            }
            else if (!carrierActor.IsAlive || !carrierActor.IsConnected)
            {
                NotifyParticipantUnavailable(
                    carrier,
                    new Vector2(carrierActor.Position.X, carrierActor.Position.Y));
            }
        }

        int? interactorId = _objective.State.ActiveInteractorMatchPlayerId;
        if (interactorId is int interactor)
        {
            if (!actorsById.TryGetValue(interactor, out BombActorSnapshot interactorActor))
            {
                Vector2 bombPosition = new(
                    _objective.State.BombPosition.X,
                    _objective.State.BombPosition.Y);
                NotifyParticipantUnavailable(interactor, bombPosition);
            }
            else if (!interactorActor.IsAlive || !interactorActor.IsConnected)
            {
                NotifyParticipantUnavailable(
                    interactor,
                    new Vector2(interactorActor.Position.X, interactorActor.Position.Y));
            }
        }
    }

    private void OnPickupCandidateDetected(Node2D body)
    {
        if (body is not PlayerController player
            || !_matchActive
            || !IsServer()
            || _roundController?.CurrentPhase != GameState.RoundPhase.Combat
            || _objective?.State.Phase != BombObjectivePhase.Dropped
            || _avatarManager is null
            || !_avatarManager.TryGetMatchPlayerId(player, out int matchPlayerId)
            || !_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? registered)
            || registered != player)
        {
            return;
        }

        foreach (BombActorSnapshot actor in BuildActorSnapshots())
        {
            if (actor.MatchPlayerId == matchPlayerId
                && player.Inventory.HasFreeSlot
                && _objective.TryPickup(actor))
            {
                return;
            }
        }
    }

    public bool TryDropBomb(int matchPlayerId)
    {
        if (!_matchActive
            || !IsServer()
            || _roundController?.CurrentPhase != GameState.RoundPhase.Combat
            || _objective is null
            || _avatarManager is null
            || _objective.State.CarrierMatchPlayerId != matchPlayerId
            || !_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player)
            || player is null
            || !player.IsAlive
            || !player.ControlBinding.IsOwnerConnected
            || !player.Inventory.HasBombItem
            || !player.Inventory.IsBombSelected)
        {
            return false;
        }

        Vector2 position = player.GlobalPosition;
        if (_objective.TryDrop(matchPlayerId, new NumericsVector2(position.X, position.Y))
            != BombObjectiveEvent.BombDropped)
        {
            return false;
        }

        // TryDrop emits synchronously; its snapshot projects the updated Inventory.
        _worldObject?.SuppressPickupUntilExit(player);
        return true;
    }

    private void ApplySnapshot(BombModeSnapshot snapshot)
    {
        _worldObject?.ApplySnapshot(snapshot);
        if (_avatarManager is null)
        {
            return;
        }

        foreach (PlayerController player in _avatarManager.Avatars)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                bool carriesBomb = (snapshot.Phase is BombObjectivePhase.Carried or BombObjectivePhase.Planting)
                    && snapshot.CarrierPeerId > 0
                    && player.ControlBinding.OwnerPeerId == snapshot.CarrierPeerId;
                if (carriesBomb)
                {
                    if (!player.Inventory.AddBombItem())
                    {
                        GD.PushError($"[Bomb] Snapshot assigns the Bomb to Player {player.GetPath()}, but its Inventory has no free slot.");
                    }
                }
                else
                {
                    player.Inventory.RemoveBombItem();
                }
            }
        }
    }

    private void ClearAllBombItems()
    {
        if (_avatarManager is null)
        {
            return;
        }

        foreach (PlayerController player in _avatarManager.Avatars)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.Inventory.RemoveBombItem();
            }
        }
    }

    private BombActorSnapshot? SelectInteractingActor(
        IReadOnlyDictionary<int, BombActorSnapshot> actorsById)
    {
        if (_objective is null)
        {
            return null;
        }

        BombObjectiveState state = _objective.State;
        if (state.Phase is BombObjectivePhase.Carried or BombObjectivePhase.Planting)
        {
            return state.CarrierMatchPlayerId is int carrierId
                && actorsById.TryGetValue(carrierId, out BombActorSnapshot carrier)
                    ? carrier
                    : null;
        }

        if (state.Phase is BombObjectivePhase.Planted or BombObjectivePhase.Defusing)
        {
            if (state.ActiveInteractorMatchPlayerId is int activeDefuserId
                && actorsById.TryGetValue(activeDefuserId, out BombActorSnapshot activeDefuser)
                && activeDefuser.Role == CombatRole.Defender
                && activeDefuser.IsAlive
                && activeDefuser.IsConnected
                && activeDefuser.IsNearBomb
                && activeDefuser.IsHoldingInteract)
            {
                return activeDefuser;
            }

            foreach (BombActorSnapshot actor in actorsById.Values.OrderBy(item => item.MatchPlayerId))
            {
                if (actor.Role == CombatRole.Defender
                    && actor.IsAlive
                    && actor.IsConnected
                    && actor.IsNearBomb
                    && actor.IsHoldingInteract)
                {
                    return actor;
                }
            }
        }

        return null;
    }

    private void ExpireStaleInteractionInputs()
    {
        ulong now = Time.GetTicksMsec();
        ulong timeoutMilliseconds = (ulong)Math.Max(1.0, InteractionTimeoutSeconds * 1000.0);

        List<int> stalePlayers = new();
        foreach (KeyValuePair<int, InteractionState> entry in _interactionStates)
        {
            if (entry.Value.IsHeld
                && now >= entry.Value.LastUpdatedTicks
                && now - entry.Value.LastUpdatedTicks > timeoutMilliseconds)
            {
                stalePlayers.Add(entry.Key);
            }
        }

        foreach (int matchPlayerId in stalePlayers)
        {
            _interactionStates.Remove(matchPlayerId);
        }
    }

    private bool IsInteractionHeld(int matchPlayerId)
    {
        return _interactionStates.TryGetValue(matchPlayerId, out InteractionState? state)
            && state.IsHeld
            && Time.GetTicksMsec() >= state.LastUpdatedTicks
            && Time.GetTicksMsec() - state.LastUpdatedTicks
                <= (ulong)Math.Max(1.0, InteractionTimeoutSeconds * 1000.0);
    }

    private int ResolvePeerId(int? matchPlayerId)
    {
        return matchPlayerId is int id
            && _matchController is not null
            && _matchController.TryGetPeerId(id, out int peerId)
                ? peerId
                : 0;
    }

    private void ClearInteractionStates()
    {
        _interactionStates.Clear();
    }

    private void OnSuccessfulActionCompleted(BombObjectiveEvent objectiveEvent, int actorMatchPlayerId)
    {
        if (_matchActive && IsServer() && actorMatchPlayerId > 0
            && (objectiveEvent is BombObjectiveEvent.BombPlanted or BombObjectiveEvent.BombDefused))
        {
            SuccessfulActionCompleted?.Invoke(objectiveEvent, actorMatchPlayerId);
        }
    }

    private void OnObjectiveEventEmitted(BombObjectiveEvent objectiveEvent)
    {
        if (_matchActive && IsServer() && objectiveEvent != BombObjectiveEvent.None)
        {
            PublishSnapshot();
        }
    }

    private void PublishSnapshot()
    {
        BombModeSnapshot snapshot = CreateSnapshot();
        ApplySnapshot(snapshot);
        SnapshotReady?.Invoke(snapshot);
    }

    public override void _ExitTree()
    {
        if (_worldObject is not null)
        {
            _worldObject.PickupCandidateDetected -= OnPickupCandidateDetected;
        }
    }

    private bool IsServer()
    {
        return Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    }
}
