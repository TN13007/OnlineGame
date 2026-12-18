using System.Collections.Generic;

public sealed class RoomParticipant
{
    public int PeerId { get; set; }
    public string Role { get; set; } = RoomRoles.Player;
    public int Team { get; set; } = -1;
    public int Slot { get; set; } = -1;
    public bool IsConnected { get; set; } = true;
    public bool IsEliminated { get; set; }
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
    public List<RoomParticipant> Participants { get; set; } = new();
}
