using System;
using System.Numerics;

/// <summary>
/// One objective Bomb entity. It owns its state and plant/defuse/fuse clocks.
/// It does not know about Characters, Match, Round, Godot, Inventory or networking.
/// Callers validate actor and world eligibility, then submit the resulting facts here.
/// </summary>
public sealed class BombEntity
{
    private readonly BombEntityRules _rules;

    public BombEntityState State { get; } = new();
    public event Action<BombEntityEvent, int>? EventEmitted;

    public BombEntity(BombEntityRules rules)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    public bool IsPlanted => State.Phase is BombEntityPhase.Planted
        or BombEntityPhase.Defusing
        or BombEntityPhase.Defused
        or BombEntityPhase.Detonated;

    public bool SpawnAt(Vector2 position)
    {
        if (State.Phase != BombEntityPhase.Inactive || !IsFinite(position))
        {
            return false;
        }

        State.Phase = BombEntityPhase.Dropped;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.BombPosition = position;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = 0.0;
        State.SuccessfulPlantCount = 0;
        Emit(BombEntityEvent.BombSpawned);
        return true;
    }

    /// <summary>Claims a dropped Bomb after Bomb Mode has validated the pickup actor.</summary>
    public bool TryPickup(int matchPlayerId, Vector2 position)
    {
        if (State.Phase != BombEntityPhase.Dropped || matchPlayerId <= 0 || !IsFinite(position))
        {
            return false;
        }

        State.CarrierMatchPlayerId = matchPlayerId;
        State.ActiveInteractorMatchPlayerId = null;
        State.BombPosition = position;
        State.PlantProgressSeconds = 0.0;
        State.Phase = BombEntityPhase.Carried;
        Emit(BombEntityEvent.BombPickedUp, matchPlayerId);
        return true;
    }

    public bool TryDrop(int matchPlayerId, Vector2 position)
    {
        if (matchPlayerId <= 0
            || State.CarrierMatchPlayerId != matchPlayerId
            || State.Phase is not (BombEntityPhase.Carried or BombEntityPhase.Planting)
            || !IsFinite(position))
        {
            return false;
        }

        DropAt(position, matchPlayerId);
        return true;
    }

    /// <summary>
    /// Advances the plant clock using an eligibility decision already made by Bomb Mode.
    /// </summary>
    public void TickPlant(int carrierMatchPlayerId, Vector2 position, bool canPlant, double deltaSeconds)
    {
        if (!CanAdvance(deltaSeconds)
            || State.Phase is not (BombEntityPhase.Carried or BombEntityPhase.Planting)
            || State.CarrierMatchPlayerId != carrierMatchPlayerId
            || carrierMatchPlayerId <= 0
            || !IsFinite(position))
        {
            return;
        }

        State.BombPosition = position;
        if (!canPlant)
        {
            if (State.Phase == BombEntityPhase.Planting)
            {
                State.Phase = BombEntityPhase.Carried;
                State.PlantProgressSeconds = 0.0;
                State.ActiveInteractorMatchPlayerId = null;
                Emit(BombEntityEvent.PlantCancelled, carrierMatchPlayerId);
            }

            return;
        }

        State.Phase = BombEntityPhase.Planting;
        State.ActiveInteractorMatchPlayerId = carrierMatchPlayerId;
        State.PlantProgressSeconds += deltaSeconds;
        if (State.PlantProgressSeconds < _rules.PlantDurationSeconds)
        {
            return;
        }

        State.Phase = BombEntityPhase.Planted;
        State.SuccessfulPlantCount++;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.DefuseProgressSeconds = 0.0;
        State.FuseRemainingSeconds = _rules.FuseDurationSeconds;
        Emit(BombEntityEvent.BombPlanted, carrierMatchPlayerId);
    }

    /// <summary>
    /// Advances defuse and fuse clocks. A null actor means no eligible Defender is interacting.
    /// Defuse completion is checked before fuse expiry, preserving the exact-deadline rule.
    /// </summary>
    public void TickDefuse(int? defuserMatchPlayerId, double deltaSeconds)
    {
        if (!CanAdvance(deltaSeconds)
            || State.Phase is not (BombEntityPhase.Planted or BombEntityPhase.Defusing))
        {
            return;
        }

        if (defuserMatchPlayerId is int defuserId && defuserId > 0)
        {
            if (State.ActiveInteractorMatchPlayerId is int activeId && activeId != defuserId)
            {
                CancelDefuse(activeId);
            }

            if (State.ActiveInteractorMatchPlayerId is null)
            {
                State.ActiveInteractorMatchPlayerId = defuserId;
                State.DefuseProgressSeconds = 0.0;
            }

            State.Phase = BombEntityPhase.Defusing;
            State.DefuseProgressSeconds += deltaSeconds;
            if (State.DefuseProgressSeconds >= _rules.DefuseDurationSeconds)
            {
                State.Phase = BombEntityPhase.Defused;
                State.ActiveInteractorMatchPlayerId = null;
                State.DefuseProgressSeconds = 0.0;
                State.FuseRemainingSeconds = 0.0;
                Emit(BombEntityEvent.BombDefused, defuserId);
                return;
            }
        }
        else if (State.Phase == BombEntityPhase.Defusing)
        {
            int previousDefuser = State.ActiveInteractorMatchPlayerId ?? 0;
            CancelDefuse(previousDefuser);
        }

        State.FuseRemainingSeconds = Math.Max(0.0, State.FuseRemainingSeconds - deltaSeconds);
        if (State.FuseRemainingSeconds <= 0.0)
        {
            State.Phase = BombEntityPhase.Detonated;
            State.ActiveInteractorMatchPlayerId = null;
            State.DefuseProgressSeconds = 0.0;
            Emit(BombEntityEvent.BombExploded);
        }
    }

    public void NotifyParticipantUnavailable(int matchPlayerId, Vector2 lastKnownPosition)
    {
        if (matchPlayerId <= 0)
        {
            return;
        }

        if (State.CarrierMatchPlayerId == matchPlayerId
            && State.Phase is BombEntityPhase.Carried or BombEntityPhase.Planting
            && IsFinite(lastKnownPosition))
        {
            DropAt(lastKnownPosition, matchPlayerId);
            return;
        }

        if (State.ActiveInteractorMatchPlayerId == matchPlayerId
            && State.Phase == BombEntityPhase.Defusing)
        {
            CancelDefuse(matchPlayerId);
        }
    }

    public void ResetForRound()
    {
        State.Reset();
        Emit(BombEntityEvent.BombReset);
    }

    private void DropAt(Vector2 position, int actorMatchPlayerId)
    {
        State.BombPosition = position;
        State.CarrierMatchPlayerId = null;
        State.ActiveInteractorMatchPlayerId = null;
        State.PlantProgressSeconds = 0.0;
        State.Phase = BombEntityPhase.Dropped;
        Emit(BombEntityEvent.BombDropped, actorMatchPlayerId);
    }

    private void CancelDefuse(int actorMatchPlayerId)
    {
        State.Phase = BombEntityPhase.Planted;
        State.ActiveInteractorMatchPlayerId = null;
        State.DefuseProgressSeconds = 0.0;
        Emit(BombEntityEvent.DefuseCancelled, actorMatchPlayerId);
    }

    private void Emit(BombEntityEvent entityEvent, int actorMatchPlayerId = 0)
    {
        EventEmitted?.Invoke(entityEvent, actorMatchPlayerId);
    }

    private static bool CanAdvance(double deltaSeconds) =>
        double.IsFinite(deltaSeconds) && deltaSeconds > 0.0;

    private static bool IsFinite(Vector2 position) =>
        float.IsFinite(position.X) && float.IsFinite(position.Y);
}
