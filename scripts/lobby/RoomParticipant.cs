using System.Collections.Generic;
using System.Linq;

public sealed class RoomParticipant
{
    public int PeerId { get; set; }
    public string Role { get; set; } = RoomRoles.Player;
    public int Team { get; set; } = -1;
    public int Slot { get; set; } = -1;
    public bool IsConnected { get; set; } = true;
}

/// <summary>
/// Read-only RoomSnapshot projection. IsEliminated is presentation data from the current Round,
/// not authoritative Room membership state.
/// </summary>
public sealed class RoomParticipantSnapshot
{
    public int PeerId { get; set; }
    public string Role { get; set; } = RoomRoles.Player;
    public int Team { get; set; } = -1;
    public int Slot { get; set; } = -1;
    public bool IsConnected { get; set; } = true;
    public bool IsEliminated { get; set; }
}

public static class RoomParticipantPresentation
{
    public static List<int> GetLivingTeammatePeerIds(
        IEnumerable<RoomParticipant> participants,
        IReadOnlyDictionary<int, bool> eliminatedByPeerId,
        int peerId)
    {
        List<RoomParticipant> participantList = participants.ToList();
        RoomParticipant? owner = participantList.FirstOrDefault(item =>
            item.PeerId == peerId
            && item.Role == RoomRoles.Player
            && item.Team is >= 0 and <= 1);
        if (owner is null)
        {
            return new List<int>();
        }

        return participantList
            .Where(item => item.Role == RoomRoles.Player
                && item.PeerId != peerId
                && item.Team == owner.Team
                && item.IsConnected
                && (!eliminatedByPeerId.TryGetValue(item.PeerId, out bool isEliminated)
                    || !isEliminated))
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId)
            .ToList();
    }
}

public static class RoomRoles
{
    public const string Player = "Player";
    public const string Spectator = "Spectator";
}

public sealed class RoomConfigurationData
{
    public string MapId { get; set; } = "test_arena";
    public string GameModeId { get; set; } = "bomb";
    public int RoundTimeSeconds { get; set; } = 120;
    public int RoundCount { get; set; } = 13;
    public int SlotsPerTeam { get; set; } = 2;
    public int SpectatorSlots { get; set; } = 6;
}

public sealed class RoomSnapshot
{
    public string Phase { get; set; } = "Lobby";
    public RoomConfigurationData Configuration { get; set; } = new();
    public bool LineupLocked { get; set; }
    public bool RoomConfigLocked { get; set; }
    public List<RoomParticipantSnapshot> Participants { get; set; } = new();
}
