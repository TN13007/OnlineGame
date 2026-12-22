using Godot;

/// <summary>
/// Host-produced presentation snapshot. MatchPlayerId never crosses the network boundary;
/// carrier/interactor IDs are derived PeerIds for local presentation only.
/// </summary>
public sealed class BombModeSnapshot
{
    public int RoundIndex { get; }
    public BombObjectivePhase Phase { get; }
    public Vector2 BombPosition { get; }
    public int CarrierPeerId { get; }
    public int InteractorPeerId { get; }
    public float PlantProgressSeconds { get; }
    public float DefuseProgressSeconds { get; }
    public float FuseRemainingSeconds { get; }
    public float RoundRemainingSeconds { get; }

    public BombModeSnapshot(
        int roundIndex,
        BombObjectivePhase phase,
        Vector2 bombPosition,
        int carrierPeerId,
        int interactorPeerId,
        float plantProgressSeconds,
        float defuseProgressSeconds,
        float fuseRemainingSeconds,
        float roundRemainingSeconds)
    {
        RoundIndex = roundIndex;
        Phase = phase;
        BombPosition = bombPosition;
        CarrierPeerId = carrierPeerId;
        InteractorPeerId = interactorPeerId;
        PlantProgressSeconds = plantProgressSeconds;
        DefuseProgressSeconds = defuseProgressSeconds;
        FuseRemainingSeconds = fuseRemainingSeconds;
        RoundRemainingSeconds = roundRemainingSeconds;
    }

    public static BombModeSnapshot Inactive(int roundIndex = 0)
    {
        return new BombModeSnapshot(
            roundIndex,
            BombObjectivePhase.Inactive,
            Vector2.Zero,
            0,
            0,
            0.0f,
            0.0f,
            0.0f,
            0.0f);
    }
}
