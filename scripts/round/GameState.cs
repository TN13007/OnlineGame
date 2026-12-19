using System;
using Godot;

/// <summary>
/// Stores the shared, read-only round snapshot and the local time of its latest transition.
/// </summary>
public partial class GameState : Node
{
    public enum RoundPhase
    {
        Inactive,
        Prepare,
        Combat,
        Result
    }

    public RoundPhase CurrentPhase { get; private set; } = RoundPhase.Inactive;

    public ulong PhaseStartedAtTicks { get; private set; }

    public double PhaseElapsedSeconds =>
        (Time.GetTicksMsec() - PhaseStartedAtTicks) / 1000.0;

    public event Action<RoundPhase, RoundPhase>? PhaseChanged;

    public override void _Ready()
    {
        PhaseStartedAtTicks = Time.GetTicksMsec();
    }

    internal bool TrySetPhase(RoundPhase phase)
    {
        if (CurrentPhase == phase)
        {
            return false;
        }

        RoundPhase previousPhase = CurrentPhase;
        CurrentPhase = phase;
        PhaseStartedAtTicks = Time.GetTicksMsec();

        PhaseChanged?.Invoke(previousPhase, phase);
        return true;
    }
}
