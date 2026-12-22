using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

/// <summary>
/// Engine-independent Bomb objective use cases. The Host adapter supplies validated actor/world
/// snapshots and calls Tick before advancing the generic Round clock.
/// </summary>
public sealed class BombObjectiveRuntime
{
    private readonly BombObjectiveRules _rules;
    private readonly Random _random;

    public BombObjectiveState State { get; } = new();

    public BombObjectiveRuntime(BombObjectiveRules rules, Random? random = null)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _random = random ?? new Random();
    }

    public bool TryStartRound(IEnumerable<BombActorSnapshot> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);

        if (State.Phase != BombObjectivePhase.Inactive)
        {
            return false;
        }

        List<BombActorSnapshot> playerList = participants.ToList();
        if (playerList.Any(player => !player.HasValidIdentity || !player.HasFinitePosition)
            || playerList.Select(player => player.MatchPlayerId).Distinct().Count() != playerList.Count)
        {
            return false;
        }

        List<BombActorSnapshot> eligibleAttackers = playerList
            .Where(player =>
                player.Role == CombatRole.Attacker
                && player.IsAlive
                && player.IsConnected)
            .OrderBy(player => player.MatchPlayerId)
            .ToList();

        if (eligibleAttackers.Count == 0)
        {
            return false;
        }

        BombActorSnapshot carrier = eligibleAttackers[_random.Next(eligibleAttackers.Count)];
        State.Phase = BombObjectivePhase.Carried;
        State.CarrierMatchPlayerId = carrier.MatchPlayerId;
        State.BombPosition = carrier.Position;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = 0.0;
        State.SuccessfulPlantCount = 0;
        return true;
    }

    /// <summary>
    /// A carrier killed or disconnected before planting drops the bomb at its last authoritative position.
    /// A defuser becoming unavailable cancels and resets defuse progress.
    /// </summary>
    public BombObjectiveEvent NotifyParticipantUnavailable(
        int matchPlayerId,
        Vector2 lastKnownPosition)
    {
        if (matchPlayerId <= 0
            || !IsFinite(lastKnownPosition))
        {
            return BombObjectiveEvent.None;
        }

        if (State.CarrierMatchPlayerId == matchPlayerId
            && State.Phase is BombObjectivePhase.Carried or BombObjectivePhase.Planting)
        {
            State.BombPosition = lastKnownPosition;
            State.CarrierMatchPlayerId = null;
            State.ActiveInteractorMatchPlayerId = null;
            State.PlantProgressSeconds = 0.0;
            State.Phase = BombObjectivePhase.Dropped;
            return BombObjectiveEvent.BombDropped;
        }

        if (State.ActiveInteractorMatchPlayerId == matchPlayerId
            && State.Phase == BombObjectivePhase.Defusing)
        {
            CancelDefuse();
            return BombObjectiveEvent.DefuseCancelled;
        }

        return BombObjectiveEvent.None;
    }

    /// <summary>
    /// Pickup overlap is calculated by the authoritative Arena adapter. Only a connected,
    /// living Attacker may recover a dropped bomb.
    /// </summary>
    public bool TryPickup(BombActorSnapshot actor)
    {
        if (State.Phase != BombObjectivePhase.Dropped
            || !actor.HasValidIdentity
            || !actor.HasFinitePosition
            || actor.Role != CombatRole.Attacker
            || !actor.IsAlive
            || !actor.IsConnected
            || !actor.IsOverDroppedBomb)
        {
            return false;
        }

        State.CarrierMatchPlayerId = actor.MatchPlayerId;
        State.BombPosition = actor.Position;
        State.PlantProgressSeconds = 0.0;
        State.ActiveInteractorMatchPlayerId = null;
        State.Phase = BombObjectivePhase.Carried;
        return true;
    }

    /// <summary>
    /// Advances the current plant or defuse interaction. The defuse is resolved before the fuse
    /// advances, so a defuse completing exactly at the deadline wins. Call this before the generic
    /// Round clock so a plant completing at that deadline transitions to BombPlanted first.
    /// </summary>
    public BombObjectiveEvent Tick(BombActorSnapshot? interactingActor, double deltaSeconds)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds < 0.0)
        {
            return BombObjectiveEvent.None;
        }

        if (deltaSeconds == 0.0)
        {
            return BombObjectiveEvent.None;
        }

        if (State.Phase is BombObjectivePhase.Carried or BombObjectivePhase.Planting)
        {
            return AdvancePlant(interactingActor, deltaSeconds);
        }

        if (State.Phase is BombObjectivePhase.Planted or BombObjectivePhase.Defusing)
        {
            return AdvanceDefuseAndFuse(interactingActor, deltaSeconds);
        }

        return BombObjectiveEvent.None;
    }

    public void ResetForRound()
    {
        State.Reset();
    }

    private BombObjectiveEvent AdvancePlant(
        BombActorSnapshot? interactingActor,
        double deltaSeconds)
    {
        if (interactingActor is BombActorSnapshot carrier
            && carrier.MatchPlayerId == State.CarrierMatchPlayerId
            && carrier.HasFinitePosition)
        {
            if (!carrier.IsAlive || !carrier.IsConnected)
            {
                return NotifyParticipantUnavailable(carrier.MatchPlayerId, carrier.Position);
            }

            // Keep the carried Bomb anchored to the Host-simulated carrier even when they
            // are not currently holding Interact or are moving between sites.
            State.BombPosition = carrier.Position;
        }

        bool canPlant = interactingActor is BombActorSnapshot actor
            && actor.MatchPlayerId == State.CarrierMatchPlayerId
            && actor.HasValidIdentity
            && actor.HasFinitePosition
            && actor.Role == CombatRole.Attacker
            && actor.IsAlive
            && actor.IsConnected
            && actor.IsStationary
            && actor.IsInsideBombSite
            && actor.IsHoldingInteract
            && !actor.IsSwitchingWeapon;

        if (!canPlant)
        {
            if (State.Phase == BombObjectivePhase.Planting)
            {
                State.Phase = BombObjectivePhase.Carried;
                State.PlantProgressSeconds = 0.0;
                State.ActiveInteractorMatchPlayerId = null;
                return BombObjectiveEvent.PlantCancelled;
            }

            return BombObjectiveEvent.None;
        }

        BombActorSnapshot validCarrier = interactingActor!.Value;
        State.BombPosition = validCarrier.Position;
        State.ActiveInteractorMatchPlayerId = validCarrier.MatchPlayerId;
        State.Phase = BombObjectivePhase.Planting;
        State.PlantProgressSeconds += deltaSeconds;

        if (State.PlantProgressSeconds < _rules.PlantDurationSeconds)
        {
            return BombObjectiveEvent.PlantProgressed;
        }

        // Plant completion is applied before the caller advances the generic Round clock.
        State.Phase = BombObjectivePhase.Planted;
        State.SuccessfulPlantCount++;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = _rules.FuseDurationSeconds;
        return BombObjectiveEvent.BombPlanted;
    }

    private BombObjectiveEvent AdvanceDefuseAndFuse(
        BombActorSnapshot? interactingActor,
        double deltaSeconds)
    {
        bool canDefuse = interactingActor is BombActorSnapshot actor
            && actor.HasValidIdentity
            && actor.HasFinitePosition
            && actor.Role == CombatRole.Defender
            && actor.IsAlive
            && actor.IsConnected
            && actor.IsNearBomb
            && actor.IsHoldingInteract;

        BombObjectiveEvent progressEvent = BombObjectiveEvent.None;
        if (!canDefuse)
        {
            if (State.Phase == BombObjectivePhase.Defusing)
            {
                CancelDefuse();
                progressEvent = BombObjectiveEvent.DefuseCancelled;
            }
        }
        else
        {
            BombActorSnapshot defuser = interactingActor!.Value;
            if (State.ActiveInteractorMatchPlayerId is int activeDefuserId
                && activeDefuserId != defuser.MatchPlayerId)
            {
                // A different Defender cannot inherit another Player's partial progress.
                CancelDefuse();
                progressEvent = BombObjectiveEvent.DefuseCancelled;
            }

            if (State.ActiveInteractorMatchPlayerId is null)
            {
                State.ActiveInteractorMatchPlayerId = defuser.MatchPlayerId;
                State.DefuseProgressSeconds = 0.0;
            }

            State.Phase = BombObjectivePhase.Defusing;
            State.DefuseProgressSeconds += deltaSeconds;
            progressEvent = BombObjectiveEvent.DefuseProgressed;

            if (State.DefuseProgressSeconds >= _rules.DefuseDurationSeconds)
            {
                State.Phase = BombObjectivePhase.Defused;
                State.ActiveInteractorMatchPlayerId = null;
                State.DefuseProgressSeconds = 0.0;
                State.FuseRemainingSeconds = 0.0;
                return BombObjectiveEvent.BombDefused;
            }
        }

        // The fuse runs while Defenders are attempting a defuse. It advances only after
        // checking defuse completion, preserving the exact-deadline Defender priority.
        State.FuseRemainingSeconds = Math.Max(0.0, State.FuseRemainingSeconds - deltaSeconds);
        if (State.FuseRemainingSeconds <= 0.0)
        {
            State.Phase = BombObjectivePhase.Detonated;
            State.ActiveInteractorMatchPlayerId = null;
            State.DefuseProgressSeconds = 0.0;
            return BombObjectiveEvent.BombDetonated;
        }

        return progressEvent;
    }

    private void CancelDefuse()
    {
        State.Phase = BombObjectivePhase.Planted;
        State.ActiveInteractorMatchPlayerId = null;
        State.DefuseProgressSeconds = 0.0;
    }

    private static bool IsFinite(Vector2 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y);
    }
}
