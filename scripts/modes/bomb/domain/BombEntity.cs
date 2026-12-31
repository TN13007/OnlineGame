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

    private sealed class MutableState : IBombEntityState
    {
        public BombEntityPhase Phase { get; set; } = BombEntityPhase.Inactive;
        public int? CarrierMatchPlayerId { get; set; }
        public int? ActiveInteractorMatchPlayerId { get; set; }
        public Vector2 BombPosition { get; set; }
        public double PlantProgressSeconds { get; set; }
        public double DefuseProgressSeconds { get; set; }
        public double FuseRemainingSeconds { get; set; }
        public int SuccessfulPlantCount { get; set; }

        public void Reset()
        {
            Phase = BombEntityPhase.Inactive;
            CarrierMatchPlayerId = null;
            ActiveInteractorMatchPlayerId = null;
            BombPosition = Vector2.Zero;
            PlantProgressSeconds = 0.0;
            DefuseProgressSeconds = 0.0;
            FuseRemainingSeconds = 0.0;
            SuccessfulPlantCount = 0;
        }
    }

    private readonly MutableState _state = new();

    /// <summary>Read-only view of the canonical state; only this Entity can mutate it.</summary>
    public IBombEntityState State => _state;
    public event Action<BombEntityEvent, int>? EventEmitted;

    public BombEntity(BombEntityRules rules)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    public bool IsPlanted => _state.Phase is BombEntityPhase.Planted
        or BombEntityPhase.Defusing
        or BombEntityPhase.Defused
        or BombEntityPhase.Detonated;

    public bool SpawnAt(Vector2 position)
    {
        if (_state.Phase != BombEntityPhase.Inactive || !IsFinite(position))
        {
            return false;
        }

        _state.Phase = BombEntityPhase.Dropped;
        _state.CarrierMatchPlayerId = null;
        _state.ActiveInteractorMatchPlayerId = null;
        _state.BombPosition = position;
        _state.PlantProgressSeconds = 0.0;
        _state.DefuseProgressSeconds = 0.0;
        _state.FuseRemainingSeconds = 0.0;
        _state.SuccessfulPlantCount = 0;
        Emit(BombEntityEvent.BombSpawned);
        return true;
    }

    /// <summary>Claims a dropped Bomb after Bomb Mode has validated the pickup actor.</summary>
    public bool TryPickup(int matchPlayerId, Vector2 position)
    {
        if (_state.Phase != BombEntityPhase.Dropped || matchPlayerId <= 0 || !IsFinite(position))
        {
            return false;
        }

        _state.CarrierMatchPlayerId = matchPlayerId;
        _state.ActiveInteractorMatchPlayerId = null;
        _state.BombPosition = position;
        _state.PlantProgressSeconds = 0.0;
        _state.Phase = BombEntityPhase.Carried;
        Emit(BombEntityEvent.BombPickedUp, matchPlayerId);
        return true;
    }

    public bool TryDrop(int matchPlayerId, Vector2 position)
    {
        if (matchPlayerId <= 0
            || _state.CarrierMatchPlayerId != matchPlayerId
            || _state.Phase is not (BombEntityPhase.Carried or BombEntityPhase.Planting)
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
            || _state.Phase is not (BombEntityPhase.Carried or BombEntityPhase.Planting)
            || _state.CarrierMatchPlayerId != carrierMatchPlayerId
            || carrierMatchPlayerId <= 0
            || !IsFinite(position))
        {
            return;
        }

        _state.BombPosition = position;
        if (!canPlant)
        {
            if (_state.Phase == BombEntityPhase.Planting)
            {
                _state.Phase = BombEntityPhase.Carried;
                _state.PlantProgressSeconds = 0.0;
                _state.ActiveInteractorMatchPlayerId = null;
                Emit(BombEntityEvent.PlantCancelled, carrierMatchPlayerId);
            }

            return;
        }

        _state.Phase = BombEntityPhase.Planting;
        _state.ActiveInteractorMatchPlayerId = carrierMatchPlayerId;
        _state.PlantProgressSeconds += deltaSeconds;
        if (_state.PlantProgressSeconds < _rules.PlantDurationSeconds)
        {
            return;
        }

        _state.Phase = BombEntityPhase.Planted;
        _state.SuccessfulPlantCount++;
        _state.CarrierMatchPlayerId = null;
        _state.ActiveInteractorMatchPlayerId = null;
        _state.PlantProgressSeconds = 0.0;
        _state.DefuseProgressSeconds = 0.0;
        _state.FuseRemainingSeconds = _rules.FuseDurationSeconds;
        Emit(BombEntityEvent.BombPlanted, carrierMatchPlayerId);
    }

    /// <summary>
    /// Advances defuse and fuse clocks. A null actor means no eligible Defender is interacting.
    /// Defuse completion is checked before fuse expiry, preserving the exact-deadline rule.
    /// </summary>
    public void TickDefuse(int? defuserMatchPlayerId, double deltaSeconds)
    {
        if (!CanAdvance(deltaSeconds)
            || _state.Phase is not (BombEntityPhase.Planted or BombEntityPhase.Defusing))
        {
            return;
        }

        if (defuserMatchPlayerId is int defuserId && defuserId > 0)
        {
            if (_state.ActiveInteractorMatchPlayerId is int activeId && activeId != defuserId)
            {
                CancelDefuse(activeId);
            }

            if (_state.ActiveInteractorMatchPlayerId is null)
            {
                _state.ActiveInteractorMatchPlayerId = defuserId;
                _state.DefuseProgressSeconds = 0.0;
            }

            _state.Phase = BombEntityPhase.Defusing;
            _state.DefuseProgressSeconds += deltaSeconds;
            if (_state.DefuseProgressSeconds >= _rules.DefuseDurationSeconds)
            {
                _state.Phase = BombEntityPhase.Defused;
                _state.ActiveInteractorMatchPlayerId = null;
                _state.DefuseProgressSeconds = 0.0;
                _state.FuseRemainingSeconds = 0.0;
                Emit(BombEntityEvent.BombDefused, defuserId);
                return;
            }
        }
        else if (_state.Phase == BombEntityPhase.Defusing)
        {
            int previousDefuser = _state.ActiveInteractorMatchPlayerId ?? 0;
            CancelDefuse(previousDefuser);
        }

        _state.FuseRemainingSeconds = Math.Max(0.0, _state.FuseRemainingSeconds - deltaSeconds);
        if (_state.FuseRemainingSeconds <= 0.0)
        {
            _state.Phase = BombEntityPhase.Detonated;
            _state.ActiveInteractorMatchPlayerId = null;
            _state.DefuseProgressSeconds = 0.0;
            Emit(BombEntityEvent.BombExploded);
        }
    }

    public void NotifyParticipantUnavailable(int matchPlayerId, Vector2 lastKnownPosition)
    {
        if (matchPlayerId <= 0)
        {
            return;
        }

        if (_state.CarrierMatchPlayerId == matchPlayerId
            && _state.Phase is BombEntityPhase.Carried or BombEntityPhase.Planting
            && IsFinite(lastKnownPosition))
        {
            DropAt(lastKnownPosition, matchPlayerId);
            return;
        }

        if (_state.ActiveInteractorMatchPlayerId == matchPlayerId
            && _state.Phase == BombEntityPhase.Defusing)
        {
            CancelDefuse(matchPlayerId);
        }
    }

    public void ResetForRound()
    {
        _state.Reset();
        Emit(BombEntityEvent.BombReset);
    }

    private void DropAt(Vector2 position, int actorMatchPlayerId)
    {
        _state.BombPosition = position;
        _state.CarrierMatchPlayerId = null;
        _state.ActiveInteractorMatchPlayerId = null;
        _state.PlantProgressSeconds = 0.0;
        _state.Phase = BombEntityPhase.Dropped;
        Emit(BombEntityEvent.BombDropped, actorMatchPlayerId);
    }

    private void CancelDefuse(int actorMatchPlayerId)
    {
        _state.Phase = BombEntityPhase.Planted;
        _state.ActiveInteractorMatchPlayerId = null;
        _state.DefuseProgressSeconds = 0.0;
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
