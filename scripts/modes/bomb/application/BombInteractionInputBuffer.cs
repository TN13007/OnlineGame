using System.Collections.Generic;

/// <summary>
/// Stores Host-accepted held-Interact timestamps by stable MatchPlayerId.
/// The owner supplies the monotonic clock and timeout; this type performs no authorization.
/// </summary>
internal sealed class BombInteractionInputBuffer
{
    private readonly Dictionary<int, ulong> _lastHeldTicksByMatchPlayerId = new();

    /// <summary>Refreshes the held timestamp for one valid MatchPlayer.</summary>
    public void Refresh(int matchPlayerId, ulong nowTicks)
    {
        if (matchPlayerId <= 0)
        {
            return;
        }

        _lastHeldTicksByMatchPlayerId[matchPlayerId] = nowTicks;
    }

    /// <summary>Removes one Player's held state on release or unavailability.</summary>
    public void Remove(int matchPlayerId)
    {
        _lastHeldTicksByMatchPlayerId.Remove(matchPlayerId);
    }

    /// <summary>Returns whether a Player's held timestamp is still within the allowed timeout.</summary>
    public bool IsHeld(int matchPlayerId, ulong nowTicks, ulong timeoutMilliseconds)
    {
        return matchPlayerId > 0
            && _lastHeldTicksByMatchPlayerId.TryGetValue(matchPlayerId, out ulong lastHeldTicks)
            && nowTicks >= lastHeldTicks
            && nowTicks - lastHeldTicks <= timeoutMilliseconds;
    }

    /// <summary>Removes held states older than the supplied timeout.</summary>
    public void Expire(ulong nowTicks, ulong timeoutMilliseconds)
    {
        if (_lastHeldTicksByMatchPlayerId.Count == 0)
        {
            return;
        }

        List<int> expiredMatchPlayerIds = new();
        foreach (KeyValuePair<int, ulong> entry in _lastHeldTicksByMatchPlayerId)
        {
            if (nowTicks >= entry.Value
                && nowTicks - entry.Value > timeoutMilliseconds)
            {
                expiredMatchPlayerIds.Add(entry.Key);
            }
        }

        foreach (int matchPlayerId in expiredMatchPlayerIds)
        {
            _lastHeldTicksByMatchPlayerId.Remove(matchPlayerId);
        }
    }

    /// <summary>Clears all held states when the owning Match/Round lifecycle resets.</summary>
    public void Clear()
    {
        _lastHeldTicksByMatchPlayerId.Clear();
    }
}
