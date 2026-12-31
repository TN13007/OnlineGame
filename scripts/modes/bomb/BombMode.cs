using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;

/// <summary>
/// Bomb Mode rules and world integration. Round owns this runtime and calls its lifecycle/tick methods.
/// This class validates Match/Character/map facts, then sends small commands to the Bomb entity.
/// It does not own Round phase, Round time or Round outcome.
/// </summary>
public partial class BombMode : Node
{
    [Export(PropertyHint.Range, "0,32,0.5")]
    public float StationarySpeedThreshold { get; set; } = 4.0f;

    [Export(PropertyHint.Range, "0.1,2,0.05")]
    public double InteractionTimeoutSeconds { get; set; } = 0.35;

    [Export(PropertyHint.Range, "0.05,1,0.05")]
    public double SnapshotIntervalSeconds { get; set; } = 0.1;

    private MatchController? _matchController;
    private MatchCharacterManager? _characterManager;
    private BombSiteArea[] _bombSites = Array.Empty<BombSiteArea>();
    private Marker2D? _bombSpawnPoint;
    private BombWorldObject? _worldObject;
    private BombEntity? _entity;
    private BombModeRuleset? _modeRuleset;
    private readonly BombInteractionInputBuffer _interactionInputBuffer = new();
    private bool _matchActive;
    private bool _roundActive;
    private double _snapshotElapsedSeconds;
    private int _roundIndex;
    private double _roundRemainingSeconds;

    public event Action<BombEntityEvent, int>? SuccessfulActionCompleted;
    public event Action<BombModeSnapshot>? SnapshotReady;

    public BombEntity? ActiveEntity => _entity;
    public bool IsBombPlanted => _entity?.IsPlanted ?? false;

    public bool Initialize(
        MatchController matchController,
        MatchCharacterManager characterManager,
        IEnumerable<BombSiteArea> bombSites,
        Marker2D? bombSpawnPoint,
        BombWorldObject worldObject)
    {
        if (_matchController is not null)
        {
            throw new InvalidOperationException("BombMode is already initialized.");
        }

        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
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

    /// <summary>Called by the owning Round when Match activation changes.</summary>
    public void SetMatchActive(bool active)
    {
        _matchActive = active;
        _worldObject?.ConfigureAuthority(active && IsServer());
        if (!active)
        {
            ResetSession();
        }
    }

    /// <summary>Creates the one Bomb entity owned by this Mode for a new Combat Round.</summary>
    public BombEntity? BeginRound(int roundIndex, double roundRemainingSeconds)
    {
        if (!_matchActive || !IsServer() || _modeRuleset is null || _matchController?.Runtime is null)
        {
            return null;
        }

        if (!ReferenceEquals(_matchController.Runtime.Ruleset, _modeRuleset.MatchRules)
            || !string.Equals(_modeRuleset.MatchRules.GameModeId, BombModeRuleset.GameModeId, StringComparison.Ordinal))
        {
            GD.PushError("[Bomb][Host] Cannot start Bomb Mode without its matching frozen BombModeRuleset.");
            return null;
        }

        if (!ValidateMapSites(out string validationError))
        {
            GD.PushError($"[Bomb][Host] Invalid map Bomb Sites: {validationError}");
            return null;
        }

        EndRound();
        _roundIndex = roundIndex;
        _roundRemainingSeconds = roundRemainingSeconds;
        _snapshotElapsedSeconds = 0.0;
        _entity = new BombEntity(_modeRuleset.EntityRules);
        _entity.EventEmitted += OnEntityEventEmitted;
        _roundActive = true;

        Vector2 spawnPosition = _bombSpawnPoint!.GlobalPosition;
        if (!_entity.SpawnAt(new NumericsVector2(spawnPosition.X, spawnPosition.Y)))
        {
            GD.PushError("[Bomb][Host] Could not spawn the Bomb at the map-authored BombSpawnPoint.");
            _entity.EventEmitted -= OnEntityEventEmitted;
            _entity = null;
            _roundActive = false;
            return null;
        }

        return _entity;
    }

    /// <summary>Advances only Bomb entity state. Round decides whether the Match/Round may tick.</summary>
    public void Tick(double deltaSeconds, int roundIndex, double roundRemainingSeconds)
    {
        if (!_matchActive || !_roundActive || !IsServer() || _entity is null
            || !double.IsFinite(deltaSeconds) || deltaSeconds <= 0.0)
        {
            return;
        }

        _roundIndex = roundIndex;
        _roundRemainingSeconds = Math.Max(0.0, roundRemainingSeconds);
        ExpireStaleInteractionInputs();

        BombEntityState state = _entity.State;
        if (state.Phase is BombEntityPhase.Carried or BombEntityPhase.Planting)
        {
            AdvanceCarrier(state, deltaSeconds);
        }
        else if (state.Phase is BombEntityPhase.Planted or BombEntityPhase.Defusing)
        {
            int? defuserId = SelectEligibleDefuser(state.ActiveInteractorMatchPlayerId);
            _entity.TickDefuse(defuserId, deltaSeconds);
        }

        if (_entity is not null && _worldObject is not null)
        {
            Vector2 position = new(_entity.State.BombPosition.X, _entity.State.BombPosition.Y);
            _worldObject.GlobalPosition = position;
            if (!_entity.IsPlanted)
            {
                _roundRemainingSeconds = Math.Max(0.0, _roundRemainingSeconds - deltaSeconds);
            }
        }

        _snapshotElapsedSeconds += deltaSeconds;
        if (_snapshotElapsedSeconds >= SnapshotIntervalSeconds)
        {
            _snapshotElapsedSeconds = 0.0;
            PublishSnapshot();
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
            _interactionInputBuffer.Remove(matchPlayerId);
            return;
        }

        if (!_matchActive
            || !_roundActive
            || !IsServer()
            || _matchController is null
            || _matchController.IsForfeited(matchPlayerId)
            || !_matchController.TryGetPeerId(matchPlayerId, out _))
        {
            return;
        }

        _interactionInputBuffer.Refresh(matchPlayerId, Time.GetTicksMsec());
    }

    public void NotifyParticipantUnavailable(int matchPlayerId, Vector2 lastAuthoritativePosition)
    {
        _interactionInputBuffer.Remove(matchPlayerId);
        if (_entity is null)
        {
            return;
        }

        if (_entity.State.CarrierMatchPlayerId == matchPlayerId
            && _characterManager is not null
            && _characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? carrier)
            && carrier is not null)
        {
            _worldObject?.SuppressPickupUntilExit(carrier);
            carrier.Inventory.RemoveBombItem();
        }

        _entity.NotifyParticipantUnavailable(
            matchPlayerId,
            new NumericsVector2(lastAuthoritativePosition.X, lastAuthoritativePosition.Y));
    }

    public bool TryDropBomb(int matchPlayerId)
    {
        if (!_matchActive
            || !_roundActive
            || !IsServer()
            || _entity is null
            || _characterManager is null
            || _entity.State.CarrierMatchPlayerId != matchPlayerId
            || !_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character)
            || character is null
            || !character.IsAlive
            || !character.ControlBinding.IsOwnerConnected
            || !character.Inventory.HasBombItem
            || !character.Inventory.IsBombSelected)
        {
            return false;
        }

        Vector2 position = character.GlobalPosition;
        bool dropped = _entity.TryDrop(
            matchPlayerId,
            new NumericsVector2(position.X, position.Y));
        if (!dropped)
        {
            return false;
        }

        _worldObject?.SuppressPickupUntilExit(character);
        return true;
    }

    public BombModeSnapshot CreateSnapshot(int roundIndex, double roundRemainingSeconds)
    {
        if (!_roundActive || _entity is null)
        {
            return BombModeSnapshot.Inactive(roundIndex);
        }

        BombEntityState state = _entity.State;
        Vector2 position = new(state.BombPosition.X, state.BombPosition.Y);
        return new BombModeSnapshot(
            roundIndex,
            state.Phase,
            position,
            ResolvePeerId(state.CarrierMatchPlayerId),
            ResolvePeerId(state.ActiveInteractorMatchPlayerId),
            (float)state.PlantProgressSeconds,
            (float)state.DefuseProgressSeconds,
            (float)state.FuseRemainingSeconds,
            (float)Math.Max(0.0, roundRemainingSeconds));
    }

    public void ApplyReplicatedSnapshot(BombModeSnapshot snapshot)
    {
        ApplySnapshot(snapshot);
    }

    public void EndRound()
    {
        _roundActive = false;
        ClearInteractionStates();
        if (_entity is not null)
        {
            _entity.EventEmitted -= OnEntityEventEmitted;
            _entity.ResetForRound();
            _entity = null;
        }

        _snapshotElapsedSeconds = 0.0;
        _worldObject?.ResetPickupRestrictions();
        BombModeSnapshot inactive = BombModeSnapshot.Inactive(_roundIndex);
        _worldObject?.ApplySnapshot(inactive);
        ClearAllBombItems();
        SnapshotReady?.Invoke(inactive);
    }

    public void ResetSession()
    {
        _matchActive = false;
        _roundIndex = 0;
        _roundRemainingSeconds = 0.0;
        _modeRuleset = null;
        EndRound();
        _worldObject?.ConfigureAuthority(false);
    }

    private void AdvanceCarrier(BombEntityState state, double deltaSeconds)
    {
        if (state.CarrierMatchPlayerId is not int carrierId)
        {
            return;
        }

        if (!TryGetRegisteredCharacter(carrierId, out CharacterController? carrier)
            || carrier is null
            || !carrier.IsAlive
            || !carrier.ControlBinding.IsOwnerConnected)
        {
            NotifyParticipantUnavailable(
                carrierId,
                new Vector2(state.BombPosition.X, state.BombPosition.Y));
            return;
        }

        Vector2 position = carrier.GlobalPosition;
        bool isStationary = carrier.Velocity.LengthSquared()
            <= StationarySpeedThreshold * StationarySpeedThreshold;
        bool insideSite = _bombSites.Any(site => site.ContainsBody(carrier));
        bool isHoldingInteract = IsInteractionHeld(carrierId);
        bool canPlant = GetCombatRole(carrierId) == CombatRole.Attacker
            && isStationary
            && insideSite
            && isHoldingInteract;

        _entity?.TickPlant(
            carrierId,
            new NumericsVector2(position.X, position.Y),
            canPlant,
            deltaSeconds);
    }

    private int? SelectEligibleDefuser(int? activeDefuserId)
    {
        if (activeDefuserId is int activeId
            && TryGetEligibleDefuser(activeId, out _))
        {
            return activeId;
        }

        if (_worldObject is null)
        {
            return null;
        }

        List<(int MatchPlayerId, CharacterController Character)> candidates = new();
        foreach (Node2D body in _worldObject.GetBodiesInsideDefuseArea())
        {
            if (body is CharacterController character
                && _characterManager is not null
                && _characterManager.TryGetMatchPlayerId(character, out int matchPlayerId)
                && TryGetEligibleDefuser(matchPlayerId, out CharacterController? eligible)
                && eligible is not null)
            {
                candidates.Add((matchPlayerId, eligible));
            }
        }

        return candidates.Count == 0
            ? null
            : candidates.OrderBy(candidate => candidate.MatchPlayerId).First().MatchPlayerId;
    }

    private bool TryGetEligibleDefuser(int matchPlayerId, out CharacterController? character)
    {
        character = null;
        if (!TryGetRegisteredCharacter(matchPlayerId, out CharacterController? resolved)
            || resolved is null
            || !resolved.IsAlive
            || !resolved.ControlBinding.IsOwnerConnected
            || GetCombatRole(matchPlayerId) != CombatRole.Defender
            || !IsInteractionHeld(matchPlayerId)
            || _worldObject?.IsBodyInsideDefuseArea(resolved) != true)
        {
            return false;
        }

        character = resolved;
        return true;
    }

    private void OnPickupCandidateDetected(Node2D body)
    {
        if (body is not CharacterController character
            || !_matchActive
            || !_roundActive
            || !IsServer()
            || _entity?.State.Phase != BombEntityPhase.Dropped
            || _matchController is null
            || _characterManager is null
            || !_characterManager.TryGetMatchPlayerId(character, out int matchPlayerId)
            || !_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? registered)
            || registered != character
            || _matchController.IsForfeited(matchPlayerId)
            || GetCombatRole(matchPlayerId) != CombatRole.Attacker
            || !character.IsAlive
            || !character.ControlBinding.IsOwnerConnected
            || !character.Inventory.HasFreeSlot)
        {
            return;
        }

        Vector2 position = character.GlobalPosition;
        _entity?.TryPickup(matchPlayerId, new NumericsVector2(position.X, position.Y));
    }

    private bool TryGetRegisteredCharacter(int matchPlayerId, out CharacterController? character)
    {
        character = null;
        return _matchController is not null
            && !_matchController.IsForfeited(matchPlayerId)
            && _matchController.TryGetPeerId(matchPlayerId, out _)
            && _characterManager is not null
            && _characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out character)
            && character is not null
            && GodotObject.IsInstanceValid(character);
    }

    private CombatRole GetCombatRole(int matchPlayerId)
    {
        if (_matchController?.Roster is not MatchRoster roster
            || !roster.TryGetMatchPlayer(matchPlayerId, out MatchPlayer? player)
            || player is null)
        {
            return CombatRole.Defender;
        }

        return _matchController.GetCombatRole(player.Team);
    }

    private void ApplySnapshot(BombModeSnapshot snapshot)
    {
        _worldObject?.ApplySnapshot(snapshot);
        if (_characterManager is null)
        {
            return;
        }

        foreach (CharacterController character in _characterManager.Characters)
        {
            if (!GodotObject.IsInstanceValid(character))
            {
                continue;
            }

            bool carriesBomb = (snapshot.Phase is BombEntityPhase.Carried or BombEntityPhase.Planting)
                && snapshot.CarrierPeerId > 0
                && character.ControlBinding.OwnerPeerId == snapshot.CarrierPeerId;
            if (carriesBomb)
            {
                if (!character.Inventory.HasBombItem && !character.Inventory.AddBombItem())
                {
                    GD.PushError($"[Bomb] Snapshot assigns the Bomb to Character {character.GetPath()}, but its Inventory has no free slot.");
                }
            }
            else
            {
                character.Inventory.RemoveBombItem();
            }
        }
    }

    private void ClearAllBombItems()
    {
        if (_characterManager is null)
        {
            return;
        }

        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character))
            {
                character.Inventory.RemoveBombItem();
            }
        }
    }

    private ulong InteractionTimeoutMilliseconds =>
        (ulong)Math.Max(1.0, InteractionTimeoutSeconds * 1000.0);

    private void ExpireStaleInteractionInputs()
    {
        _interactionInputBuffer.Expire(Time.GetTicksMsec(), InteractionTimeoutMilliseconds);
    }

    private bool IsInteractionHeld(int matchPlayerId)
    {
        return _interactionInputBuffer.IsHeld(
            matchPlayerId,
            Time.GetTicksMsec(),
            InteractionTimeoutMilliseconds);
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
        _interactionInputBuffer.Clear();
    }

    private void OnEntityEventEmitted(BombEntityEvent entityEvent, int actorMatchPlayerId)
    {
        if (!_matchActive || !IsServer() || entityEvent == BombEntityEvent.None)
        {
            return;
        }

        if (entityEvent is BombEntityEvent.BombPlanted or BombEntityEvent.BombDefused)
        {
            SuccessfulActionCompleted?.Invoke(entityEvent, actorMatchPlayerId);
        }

        PublishSnapshot();
    }

    private void PublishSnapshot()
    {
        BombModeSnapshot snapshot = CreateSnapshot(_roundIndex, _roundRemainingSeconds);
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
