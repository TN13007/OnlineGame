using System;

/// <summary>
/// Lifecycle and result boundary between the shared Round coordinator and one selected game Mode.
/// A Mode owns its own rules, entities, clocks and objective evaluation; Round owns the phase and
/// commits at most one sequential RoundResult reported through this event.
/// </summary>
public interface IRoundMode
{
    /// <summary>Raised after this Mode has determined a terminal result for the active Round.</summary>
    event Action<RoundResult>? RoundResultReady;

    /// <summary>Starts or resets this Mode's Match-scoped runtime.</summary>
    void SetMatchActive(bool active);

    /// <summary>Starts this Mode's gameplay for the new Round.</summary>
    void BeginRound(RoundModeStartContext context);

    /// <summary>Advances this Mode's authoritative gameplay and evaluates its own win conditions.</summary>
    void Tick(RoundModeTickContext context);

    /// <summary>Ends the current Mode Round and releases all Round-scoped state/projections.</summary>
    void EndRound();

    /// <summary>
    /// Notifies the Mode that a Match participant is unavailable. The Mode resolves actor-bound
    /// input and consequences for its own Entities from its authoritative state.
    /// </summary>
    void NotifyParticipantUnavailable(int matchPlayerId);
}
