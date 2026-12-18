using System.Collections.Generic;
using System.Linq;

public sealed class RoomMembership
{
    private readonly Dictionary<int, RoomParticipant> _participants = new();

    public bool LineupLocked { get; private set; }
    public int Count => _participants.Count;
    public IReadOnlyCollection<RoomParticipant> Participants => GetSnapshot();

    public void Reset()
    {
        _participants.Clear();
        LineupLocked = false;
    }

    public bool Contains(int peerId) => _participants.ContainsKey(peerId);

    public bool TryGetParticipant(int peerId, out RoomParticipant? participant)
    {
        if (!_participants.TryGetValue(peerId, out RoomParticipant? existing)
            || existing is null)
        {
            participant = null;
            return false;
        }

        participant = CloneParticipant(existing);
        return true;
    }

    public bool TryAddHost(int peerId)
    {
        if (peerId <= 0 || _participants.ContainsKey(peerId))
        {
            return false;
        }

        _participants.Add(peerId, new RoomParticipant
        {
            PeerId = peerId,
            Role = RoomRoles.Player,
            Team = 0,
            Slot = 0
        });
        return true;
    }

    public bool TryAddPlayer(int peerId, int slotsPerTeam, out string error)
    {
        error = string.Empty;
        if (peerId <= 0 || _participants.ContainsKey(peerId))
        {
            error = "This peer is already a room participant.";
            return false;
        }

        if (!TryFindAvailablePlayerSlot(slotsPerTeam, out int team, out int slot))
        {
            error = "No Player slot is available. Try joining as Spectator.";
            return false;
        }

        _participants.Add(peerId, new RoomParticipant
        {
            PeerId = peerId,
            Role = RoomRoles.Player,
            Team = team,
            Slot = slot
        });
        return true;
    }

    public bool TryAddSpectator(int peerId, int spectatorCapacity, out string error)
    {
        error = string.Empty;
        if (peerId <= 0 || _participants.ContainsKey(peerId))
        {
            error = "This peer is already a room participant.";
            return false;
        }

        if (GetSpectatorCount() >= spectatorCapacity)
        {
            error = "No Spectator slot is available.";
            return false;
        }

        _participants.Add(peerId, new RoomParticipant
        {
            PeerId = peerId,
            Role = RoomRoles.Spectator
        });
        return true;
    }

    public bool TryRemove(int peerId, out RoomParticipant? participant)
    {
        return _participants.Remove(peerId, out participant);
    }

    public bool TryChangeRole(
        int targetPeerId,
        string requestedRole,
        int slotsPerTeam,
        int spectatorCapacity,
        out string error)
    {
        error = string.Empty;
        if (!_participants.TryGetValue(targetPeerId, out RoomParticipant? participant))
        {
            return false;
        }

        if (requestedRole == participant.Role)
        {
            return true;
        }

        if (requestedRole == RoomRoles.Spectator)
        {
            if (GetSpectatorCount() >= spectatorCapacity)
            {
                error = "No Spectator slot is available.";
                return false;
            }

            participant.Role = RoomRoles.Spectator;
            participant.Team = -1;
            participant.Slot = -1;
            return true;
        }

        if (requestedRole == RoomRoles.Player)
        {
            if (!TryFindAvailablePlayerSlot(slotsPerTeam, out int team, out int slot))
            {
                error = "No Player slot is available.";
                return false;
            }

            participant.Role = RoomRoles.Player;
            participant.Team = team;
            participant.Slot = slot;
            return true;
        }

        error = "Unknown room role.";
        return false;
    }

    public bool TryMovePlayer(
        int targetPeerId,
        int team,
        int slot,
        int slotsPerTeam,
        out string error)
    {
        error = string.Empty;
        if (team is < 0 or > 1
            || slot < 0
            || slot >= slotsPerTeam
            || !_participants.TryGetValue(targetPeerId, out RoomParticipant? participant)
            || participant.Role != RoomRoles.Player)
        {
            return false;
        }

        bool occupied = _participants.Values.Any(item =>
            item.PeerId != targetPeerId
            && item.Role == RoomRoles.Player
            && item.Team == team
            && item.Slot == slot);

        if (occupied)
        {
            error = "That Player slot is already occupied.";
            return false;
        }

        participant.Team = team;
        participant.Slot = slot;
        return true;
    }

    public bool TrySetLineupLocked(
        bool locked,
        int slotsPerTeam,
        int teamASpawnCount,
        int teamBSpawnCount,
        out string error)
    {
        error = string.Empty;
        if (locked && !HasValidLineup(slotsPerTeam, teamASpawnCount, teamBSpawnCount))
        {
            error = "Cannot lock lineup: assign at least one Player to a valid slot.";
            return false;
        }

        LineupLocked = locked;
        return true;
    }

    public bool HasValidLineup(int slotsPerTeam, int teamASpawnCount, int teamBSpawnCount)
    {
        HashSet<string> occupiedSlots = new();
        int playerCount = 0;

        foreach (RoomParticipant participant in _participants.Values)
        {
            if (participant.Role != RoomRoles.Player)
            {
                continue;
            }

            playerCount++;
            if (participant.Team is < 0 or > 1
                || participant.Slot < 0
                || participant.Slot >= slotsPerTeam)
            {
                return false;
            }

            string key = $"{participant.Team}:{participant.Slot}";
            if (!occupiedSlots.Add(key))
            {
                return false;
            }
        }

        return playerCount > 0
            && playerCount <= slotsPerTeam * 2
            && slotsPerTeam <= teamASpawnCount
            && slotsPerTeam <= teamBSpawnCount;
    }

    public int GetPlayerCount()
    {
        return _participants.Values.Count(item => item.Role == RoomRoles.Player);
    }

    public int GetSpectatorCount()
    {
        return _participants.Values.Count(item => item.Role == RoomRoles.Spectator);
    }

    public List<RoomParticipant> GetPlayerSnapshot()
    {
        return _participants.Values
            .Where(item => item.Role == RoomRoles.Player)
            .OrderBy(item => item.PeerId)
            .Select(CloneParticipant)
            .ToList();
    }

    public List<RoomParticipant> GetSnapshot()
    {
        return _participants.Values
            .OrderBy(item => item.PeerId)
            .Select(CloneParticipant)
            .ToList();
    }

    public List<int> GetPlayerPeerIds()
    {
        return _participants.Values
            .Where(item => item.Role == RoomRoles.Player)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId)
            .ToList();
    }

    public void Replace(IEnumerable<RoomParticipant> participants, bool lineupLocked)
    {
        _participants.Clear();
        foreach (RoomParticipant participant in participants)
        {
            if (participant.PeerId > 0)
            {
                _participants[participant.PeerId] = CloneParticipant(participant);
            }
        }

        LineupLocked = lineupLocked;
    }

    private bool TryFindAvailablePlayerSlot(int slotsPerTeam, out int team, out int slot)
    {
        int teamACount = _participants.Values.Count(item =>
            item.Role == RoomRoles.Player && item.Team == 0);
        int teamBCount = _participants.Values.Count(item =>
            item.Role == RoomRoles.Player && item.Team == 1);

        int firstTeam = teamACount <= teamBCount ? 0 : 1;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int candidateTeam = attempt == 0 ? firstTeam : 1 - firstTeam;
            for (int candidateSlot = 0; candidateSlot < slotsPerTeam; candidateSlot++)
            {
                bool occupied = _participants.Values.Any(item =>
                    item.Role == RoomRoles.Player
                    && item.Team == candidateTeam
                    && item.Slot == candidateSlot);

                if (!occupied)
                {
                    team = candidateTeam;
                    slot = candidateSlot;
                    return true;
                }
            }
        }

        team = -1;
        slot = -1;
        return false;
    }

    private static RoomParticipant CloneParticipant(RoomParticipant participant)
    {
        return new RoomParticipant
        {
            PeerId = participant.PeerId,
            Role = participant.Role,
            Team = participant.Team,
            Slot = participant.Slot
        };
    }
}
