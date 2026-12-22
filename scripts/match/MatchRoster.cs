using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Immutable start-of-Match values copied from the validated Room lineup.
/// </summary>
public readonly struct MatchPlayerSeed
{
    public MatchPlayerSeed(int peerId, int team, int slot)
    {
        PeerId = peerId;
        Team = team;
        Slot = slot;
    }

    public int PeerId { get; }
    public int Team { get; }
    public int Slot { get; }
}

/// <summary>
/// A Player's stable identity and frozen lineup assignment within one Match.
/// </summary>
public sealed class MatchPlayer
{
    internal MatchPlayer(int matchPlayerId, int team, int slot)
    {
        MatchPlayerId = matchPlayerId;
        Team = team;
        Slot = slot;
    }

    public int MatchPlayerId { get; }
    public int Team { get; }
    public int Slot { get; }
}

/// <summary>
/// Match-scoped roster with immutable Player assignments and a rebindable PeerId index.
/// </summary>
public sealed class MatchRoster
{
    private readonly IReadOnlyList<MatchPlayer> _players;
    private readonly Dictionary<int, MatchPlayer> _playersById;
    private readonly Dictionary<int, int> _peerIdsByMatchPlayerId;
    private readonly Dictionary<int, int> _matchPlayerIdsByPeerId;
    private readonly HashSet<int> _forfeitedMatchPlayerIds = new();

    private MatchRoster(
        List<MatchPlayer> players,
        Dictionary<int, int> peerIdsByMatchPlayerId,
        Dictionary<int, int> matchPlayerIdsByPeerId)
    {
        _players = Array.AsReadOnly(players.ToArray());
        _playersById = players.ToDictionary(player => player.MatchPlayerId);
        _peerIdsByMatchPlayerId = peerIdsByMatchPlayerId;
        _matchPlayerIdsByPeerId = matchPlayerIdsByPeerId;
    }

    public IReadOnlyList<MatchPlayer> Players => _players;
    public int Count => _players.Count;

    public bool IsForfeited(int matchPlayerId)
    {
        return _forfeitedMatchPlayerIds.Contains(matchPlayerId);
    }

    /// <summary>
    /// Marks a Match participant as permanently forfeited. This state never resets between Rounds.
    /// </summary>
    public bool TryMarkForfeited(int matchPlayerId)
    {
        if (!_playersById.ContainsKey(matchPlayerId)
            || !_forfeitedMatchPlayerIds.Add(matchPlayerId))
        {
            return false;
        }

        // The Room reservation has expired; keep the Match identity and Forfeit record,
        // but release the PeerId that no longer represents a connected/reserved participant.
        if (_peerIdsByMatchPlayerId.Remove(matchPlayerId, out int peerId))
        {
            _matchPlayerIdsByPeerId.Remove(peerId);
        }

        return true;
    }

    /// <summary>
    /// Builds an uncommitted candidate. IDs are deterministic, positive and local to this Match.
    /// </summary>
    public static MatchRoster CreateCandidate(IEnumerable<MatchPlayerSeed> seeds)
    {
        ArgumentNullException.ThrowIfNull(seeds);

        List<MatchPlayerSeed> orderedSeeds = seeds
            .OrderBy(seed => seed.Team)
            .ThenBy(seed => seed.Slot)
            .ThenBy(seed => seed.PeerId)
            .ToList();

        if (orderedSeeds.Count == 0)
        {
            throw new ArgumentException("A MatchRoster requires at least one Player.", nameof(seeds));
        }

        HashSet<int> peerIds = new();
        HashSet<(int Team, int Slot)> occupiedSlots = new();
        List<MatchPlayer> players = new(orderedSeeds.Count);
        Dictionary<int, int> peerIdsByMatchPlayerId = new();
        Dictionary<int, int> matchPlayerIdsByPeerId = new();

        for (int index = 0; index < orderedSeeds.Count; index++)
        {
            MatchPlayerSeed seed = orderedSeeds[index];
            if (seed.PeerId <= 0
                || seed.Team is < 0 or > 1
                || seed.Slot < 0
                || !peerIds.Add(seed.PeerId)
                || !occupiedSlots.Add((seed.Team, seed.Slot)))
            {
                throw new ArgumentException(
                    "Match Player seeds must have positive unique PeerIds and unique valid Team/Slot assignments.",
                    nameof(seeds));
            }

            int matchPlayerId = index + 1;
            players.Add(new MatchPlayer(matchPlayerId, seed.Team, seed.Slot));
            peerIdsByMatchPlayerId.Add(matchPlayerId, seed.PeerId);
            matchPlayerIdsByPeerId.Add(seed.PeerId, matchPlayerId);
        }

        return new MatchRoster(players, peerIdsByMatchPlayerId, matchPlayerIdsByPeerId);
    }

    public bool TryGetMatchPlayer(int matchPlayerId, out MatchPlayer? player)
    {
        return _playersById.TryGetValue(matchPlayerId, out player);
    }

    public bool TryGetMatchPlayerId(int peerId, out int matchPlayerId)
    {
        return _matchPlayerIdsByPeerId.TryGetValue(peerId, out matchPlayerId);
    }

    public bool TryGetPeerId(int matchPlayerId, out int peerId)
    {
        return _peerIdsByMatchPlayerId.TryGetValue(matchPlayerId, out peerId);
    }

    /// <summary>
    /// Rebinds one existing Match identity. It never allocates an identity or steals another binding.
    /// </summary>
    public bool TryRebindPeerId(int previousPeerId, int newPeerId)
    {
        if (previousPeerId <= 0
            || newPeerId <= 0
            || !_matchPlayerIdsByPeerId.TryGetValue(previousPeerId, out int matchPlayerId))
        {
            return false;
        }

        if (previousPeerId == newPeerId)
        {
            return true;
        }

        if (_matchPlayerIdsByPeerId.ContainsKey(newPeerId))
        {
            return false;
        }

        _matchPlayerIdsByPeerId.Remove(previousPeerId);
        _matchPlayerIdsByPeerId.Add(newPeerId, matchPlayerId);
        _peerIdsByMatchPlayerId[matchPlayerId] = newPeerId;
        return true;
    }
}
