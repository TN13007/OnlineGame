using System.Collections.Generic;
using System.Linq;

public sealed class RoomMembership
{
    private readonly Dictionary<int, RoomParticipant> _participants = new();
    private readonly Dictionary<int, string> _resumeTokensByPeer = new();
    private readonly Dictionary<string, int> _peerIdsByResumeToken = new();
    private readonly Dictionary<int, ulong> _reservationExpiresAt = new();

    public bool LineupLocked { get; private set; }
    public int Count => _participants.Count;
    public IReadOnlyCollection<RoomParticipant> Participants => GetSnapshot();

    public void Reset()
    {
        _participants.Clear();
        _resumeTokensByPeer.Clear();
        _peerIdsByResumeToken.Clear();
        _reservationExpiresAt.Clear();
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

    public bool TryGetPeerIdForResumeToken(string token, out int peerId)
    {
        return _peerIdsByResumeToken.TryGetValue(token, out peerId);
    }

    public bool TryGetResumeToken(int peerId, out string? token)
    {
        return _resumeTokensByPeer.TryGetValue(peerId, out token);
    }

    public bool TrySetResumeToken(int peerId, string token)
    {
        if (string.IsNullOrWhiteSpace(token)
            || token.Length > 128
            || !_participants.TryGetValue(peerId, out RoomParticipant? participant)
            || participant.Role != RoomRoles.Player)
        {
            return false;
        }

        if (_peerIdsByResumeToken.TryGetValue(token, out int existingPeerId)
            && existingPeerId != peerId)
        {
            return false;
        }

        RemoveResumeToken(peerId);
        _resumeTokensByPeer[peerId] = token;
        _peerIdsByResumeToken[token] = peerId;
        return true;
    }

    public bool TryReserveDisconnectedPlayer(
        int peerId,
        ulong nowMilliseconds,
        ulong reservationDurationMilliseconds)
    {
        if (!_participants.TryGetValue(peerId, out RoomParticipant? participant)
            || participant.Role != RoomRoles.Player)
        {
            return false;
        }

        if (!participant.IsConnected)
        {
            return _reservationExpiresAt.TryGetValue(peerId, out ulong existingExpiry)
                && nowMilliseconds < existingExpiry;
        }

        participant.IsConnected = false;
        _reservationExpiresAt[peerId] = nowMilliseconds + reservationDurationMilliseconds;
        return true;
    }

    public bool TryResumePlayer(
        int newPeerId,
        string token,
        ulong nowMilliseconds,
        out int previousPeerId,
        out RoomParticipant? participant)
    {
        previousPeerId = 0;
        participant = null;

        if (newPeerId <= 0
            || string.IsNullOrWhiteSpace(token)
            || !_peerIdsByResumeToken.TryGetValue(token, out previousPeerId)
            || !_participants.TryGetValue(previousPeerId, out RoomParticipant? existing)
            || existing.Role != RoomRoles.Player
            || existing.IsConnected
            || !_reservationExpiresAt.TryGetValue(previousPeerId, out ulong expiry)
            || nowMilliseconds >= expiry
            || (_participants.ContainsKey(newPeerId) && newPeerId != previousPeerId))
        {
            previousPeerId = 0;
            return false;
        }

        _reservationExpiresAt.Remove(previousPeerId);
        _participants.Remove(previousPeerId);

        existing.PeerId = newPeerId;
        existing.IsConnected = true;
        _participants[newPeerId] = existing;
        _resumeTokensByPeer.Remove(previousPeerId);
        _resumeTokensByPeer[newPeerId] = token;
        _peerIdsByResumeToken[token] = newPeerId;

        participant = CloneParticipant(existing);
        return true;
    }

    public List<int> ExpireReservations(ulong nowMilliseconds)
    {
        List<int> expiredPeerIds = _reservationExpiresAt
            .Where(item => nowMilliseconds >= item.Value)
            .Select(item => item.Key)
            .ToList();

        foreach (int peerId in expiredPeerIds)
        {
            TryRemove(peerId, out _);
        }

        return expiredPeerIds;
    }

    public List<int> ClearDisconnectedReservations()
    {
        List<int> disconnectedPeerIds = _reservationExpiresAt.Keys.ToList();
        foreach (int peerId in disconnectedPeerIds)
        {
            TryRemove(peerId, out _);
        }

        return disconnectedPeerIds;
    }

    public bool TryMarkEliminated(int peerId)
    {
        if (!_participants.TryGetValue(peerId, out RoomParticipant? participant)
            || participant.Role != RoomRoles.Player)
        {
            return false;
        }

        participant.IsEliminated = true;
        return true;
    }

    public bool ResetRoundEliminations()
    {
        bool changed = false;
        foreach (RoomParticipant participant in _participants.Values)
        {
            if (participant.Role == RoomRoles.Player
                && participant.IsConnected
                && participant.IsEliminated)
            {
                participant.IsEliminated = false;
                changed = true;
            }
        }

        return changed;
    }

    public bool TryRemove(int peerId, out RoomParticipant? participant)
    {
        RemoveResumeToken(peerId);
        _reservationExpiresAt.Remove(peerId);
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

            RemoveResumeToken(targetPeerId);
            _reservationExpiresAt.Remove(targetPeerId);
            participant.Role = RoomRoles.Spectator;
            participant.Team = -1;
            participant.Slot = -1;
            participant.IsEliminated = false;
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
            participant.IsConnected = true;
            participant.IsEliminated = false;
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

    public List<int> GetLivingTeammatePeerIds(int peerId)
    {
        if (!_participants.TryGetValue(peerId, out RoomParticipant? participant)
            || participant is null
            || participant.Role != RoomRoles.Player
            || participant.Team is < 0 or > 1)
        {
            return new List<int>();
        }

        return _participants.Values
            .Where(item => item.Role == RoomRoles.Player
                && item.PeerId != peerId
                && item.Team == participant.Team
                && item.IsConnected
                && !item.IsEliminated)
            .OrderBy(item => item.PeerId)
            .Select(item => item.PeerId)
            .ToList();
    }

    public void Replace(IEnumerable<RoomParticipant> participants, bool lineupLocked)
    {
        Reset();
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

    private void RemoveResumeToken(int peerId)
    {
        if (_resumeTokensByPeer.Remove(peerId, out string? token))
        {
            _peerIdsByResumeToken.Remove(token);
        }
    }

    private static RoomParticipant CloneParticipant(RoomParticipant participant)
    {
        return new RoomParticipant
        {
            PeerId = participant.PeerId,
            Role = participant.Role,
            Team = participant.Team,
            Slot = participant.Slot,
            IsConnected = participant.IsConnected,
            IsEliminated = participant.IsEliminated
        };
    }
}
