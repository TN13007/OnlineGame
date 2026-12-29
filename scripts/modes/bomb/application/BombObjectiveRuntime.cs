using System;
using System.Numerics;

/// <summary>Engine-independent Bomb objective state transitions for one Round.</summary>
public sealed class BombObjectiveRuntime
{
    private readonly BombObjectiveRules _rules;
    public event Action<BombObjectiveEvent>? EventEmitted;
    public event Action<BombObjectiveEvent, int>? SuccessfulActionCompleted;
    public BombObjectiveState State { get; } = new();

    private int _lastSuccessfulActionActorMatchPlayerId;

    public BombObjectiveRuntime(BombObjectiveRules rules)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    /// <summary>Places one unclaimed Bomb at the map-authored spawn position.</summary>
    public bool SpawnAt(Vector2 spawnPosition)
    {
        if (State.Phase != BombObjectivePhase.Inactive || !IsFinite(spawnPosition))
        {
            return false;
        }

        State.Phase = BombObjectivePhase.Dropped;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.BombPosition = spawnPosition;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = 0.0;
        State.SuccessfulPlantCount = 0;
        EventEmitted?.Invoke(BombObjectiveEvent.BombSpawned);
        return true;
    }

    /// <summary>Accepts a pickup candidate already detected by the Host Bomb Area2D.</summary>
    public bool TryPickup(BombActorSnapshot actor)
    {
        if (State.Phase != BombObjectivePhase.Dropped
            || !actor.HasValidIdentity || !actor.HasFinitePosition
            || actor.Role != CombatRole.Attacker || !actor.IsAlive || !actor.IsConnected)
        {
            return false;
        }

        State.CarrierMatchPlayerId = actor.MatchPlayerId;
        State.BombPosition = actor.Position;
        State.PlantProgressSeconds = 0.0;
        State.ActiveInteractorMatchPlayerId = null;
        State.Phase = BombObjectivePhase.Carried;
        EventEmitted?.Invoke(BombObjectiveEvent.BombPickedUp);
        return true;
    }

    /// <summary>Drops the Bomb at the carrier's last Host-authoritative position.</summary>
    public BombObjectiveEvent TryDrop(int matchPlayerId, Vector2 position)
    {
        if (matchPlayerId <= 0
            || State.CarrierMatchPlayerId != matchPlayerId
            || State.Phase is not (BombObjectivePhase.Carried or BombObjectivePhase.Planting)
            || !IsFinite(position))
        {
            return BombObjectiveEvent.None;
        }

        State.BombPosition = position;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.Phase = BombObjectivePhase.Dropped;
        EventEmitted?.Invoke(BombObjectiveEvent.BombDropped);
        return BombObjectiveEvent.BombDropped;
    }

    public BombObjectiveEvent NotifyParticipantUnavailable(int matchPlayerId, Vector2 lastKnownPosition)
    {
        if (matchPlayerId <= 0 || !IsFinite(lastKnownPosition))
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
            EventEmitted?.Invoke(BombObjectiveEvent.BombDropped);
            return BombObjectiveEvent.BombDropped;
        }

        if (State.ActiveInteractorMatchPlayerId == matchPlayerId
            && State.Phase == BombObjectivePhase.Defusing)
        {
            CancelDefuse();
            EventEmitted?.Invoke(BombObjectiveEvent.DefuseCancelled);
            return BombObjectiveEvent.DefuseCancelled;
        }

        return BombObjectiveEvent.None;
    }

    public BombObjectiveEvent Tick(BombActorSnapshot? interactingActor, double deltaSeconds)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0.0)
        {
            return BombObjectiveEvent.None;
        }

        _lastSuccessfulActionActorMatchPlayerId = 0;
        BombObjectiveEvent objectiveEvent = State.Phase is BombObjectivePhase.Carried or BombObjectivePhase.Planting
            ? AdvancePlant(interactingActor, deltaSeconds)
            : State.Phase is BombObjectivePhase.Planted or BombObjectivePhase.Defusing
                ? AdvanceDefuseAndFuse(interactingActor, deltaSeconds)
                : BombObjectiveEvent.None;

        if ((objectiveEvent is BombObjectiveEvent.BombPlanted or BombObjectiveEvent.BombDefused)
            && _lastSuccessfulActionActorMatchPlayerId > 0)
        {
            SuccessfulActionCompleted?.Invoke(objectiveEvent, _lastSuccessfulActionActorMatchPlayerId);
        }

        if (objectiveEvent is BombObjectiveEvent.PlantCancelled
            or BombObjectiveEvent.BombPlanted
            or BombObjectiveEvent.DefuseCancelled
            or BombObjectiveEvent.BombDefused
            or BombObjectiveEvent.BombDetonated)
        {
            EventEmitted?.Invoke(objectiveEvent);
        }

        return objectiveEvent;
    }

    public void ResetForRound()
    {
        _lastSuccessfulActionActorMatchPlayerId = 0;
        State.Reset();
        EventEmitted?.Invoke(BombObjectiveEvent.BombReset);
    }

    private BombObjectiveEvent AdvancePlant(BombActorSnapshot? interactingActor, double deltaSeconds)
    {
        if (interactingActor is BombActorSnapshot carrier
            && carrier.MatchPlayerId == State.CarrierMatchPlayerId
            && carrier.HasFinitePosition)
        {
            if (!carrier.IsAlive || !carrier.IsConnected)
            {
                return NotifyParticipantUnavailable(carrier.MatchPlayerId, carrier.Position);
            }

            State.BombPosition = carrier.Position;
        }

        bool canPlant = interactingActor is BombActorSnapshot actor
            && actor.MatchPlayerId == State.CarrierMatchPlayerId
            && actor.HasValidIdentity && actor.HasFinitePosition
            && actor.Role == CombatRole.Attacker && actor.IsAlive && actor.IsConnected
            && actor.IsStationary && actor.IsInsideBombSite
            && actor.IsHoldingInteract;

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
        _lastSuccessfulActionActorMatchPlayerId = validCarrier.MatchPlayerId;
        State.BombPosition = validCarrier.Position;
        State.ActiveInteractorMatchPlayerId = validCarrier.MatchPlayerId;
        State.Phase = BombObjectivePhase.Planting;
        State.PlantProgressSeconds += deltaSeconds;

        if (State.PlantProgressSeconds < _rules.PlantDurationSeconds)
        {
            return BombObjectiveEvent.PlantProgressed;
        }

        State.Phase = BombObjectivePhase.Planted;
        State.SuccessfulPlantCount++;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = _rules.FuseDurationSeconds;
        return BombObjectiveEvent.BombPlanted;
    }

    private BombObjectiveEvent AdvanceDefuseAndFuse(BombActorSnapshot? interactingActor, double deltaSeconds)
    {
        bool canDefuse = interactingActor is BombActorSnapshot actor
            && actor.HasValidIdentity && actor.HasFinitePosition
            && actor.Role == CombatRole.Defender && actor.IsAlive && actor.IsConnected
            && actor.IsNearBomb && actor.IsHoldingInteract;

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
                _lastSuccessfulActionActorMatchPlayerId = defuser.MatchPlayerId;
                State.Phase = BombObjectivePhase.Defused;
                State.ActiveInteractorMatchPlayerId = null;
                State.DefuseProgressSeconds = 0.0;
                State.FuseRemainingSeconds = 0.0;
                return BombObjectiveEvent.BombDefused;
            }
        }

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

    private static bool IsFinite(Vector2 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y);
}
