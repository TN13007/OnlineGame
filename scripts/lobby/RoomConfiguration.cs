using System.Collections.Generic;
using System.Linq;

public sealed class RoomConfiguration
{
    private const int MaximumPlayersPerTeam = 6;
    private const int MaximumSpectators = 6;
    private const string SupportedMapId = "test_arena";
    private const string SupportedGameModeId = "bomb";

    private RoomConfigurationData _current = new();

    public bool IsLocked { get; private set; }
    public RoomConfigurationData Current => Clone(_current);

    public void Reset()
    {
        _current = new RoomConfigurationData();
        IsLocked = false;
    }

    public void SetLocked(bool locked)
    {
        IsLocked = locked;
    }

    public void ApplySnapshot(RoomConfigurationData configuration, bool locked)
    {
        _current = Clone(configuration);
        IsLocked = locked;
    }

    public bool TryApply(
        RoomConfigurationData requested,
        IReadOnlyCollection<RoomParticipant> participants,
        int teamASpawnCount,
        int teamBSpawnCount,
        out string error)
    {
        error = string.Empty;
        if (requested.MapId != SupportedMapId
            || requested.GameModeId != SupportedGameModeId
            || requested.RoundTimeSeconds is < 30 or > 300
            || requested.RoundCount is < 1 or > 30
            || requested.SlotsPerTeam is < 1 or > MaximumPlayersPerTeam
            || requested.SpectatorSlots is < 0 or > MaximumSpectators
            || requested.SlotsPerTeam > teamASpawnCount
            || requested.SlotsPerTeam > teamBSpawnCount)
        {
            error = "Invalid settings or the selected map lacks enough team spawn points.";
            return false;
        }

        int spectatorCount = participants.Count(item => item.Role == RoomRoles.Spectator);
        if (spectatorCount > requested.SpectatorSlots)
        {
            error = "Remove excess Spectators before reducing spectator capacity.";
            return false;
        }

        bool removesOccupiedSlot = participants.Any(item =>
            item.Role == RoomRoles.Player && item.Slot >= requested.SlotsPerTeam);
        if (removesOccupiedSlot)
        {
            error = "Move Players out of the slots being removed before reducing team capacity.";
            return false;
        }

        _current = Clone(requested);
        return true;
    }

    private static RoomConfigurationData Clone(RoomConfigurationData configuration)
    {
        return new RoomConfigurationData
        {
            MapId = configuration.MapId,
            GameModeId = configuration.GameModeId,
            RoundTimeSeconds = configuration.RoundTimeSeconds,
            RoundCount = configuration.RoundCount,
            SlotsPerTeam = configuration.SlotsPerTeam,
            SpectatorSlots = configuration.SpectatorSlots
        };
    }
}
