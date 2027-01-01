using System;

/// <summary>Host-authoritative outcome for one Shop purchase request.</summary>
public enum ShopPurchaseFailure
{
    None = 0,
    RequestInvalid = 1,
    MatchInactive = 2,
    PlayerNotEligible = 3,
    PrepareClosed = 4,
    ItemUnavailable = 5,
    InsufficientFunds = 6,
    InventoryFull = 7,
    RuntimeCreationFailed = 8,
    RequestIdReused = 9,
    RateLimited = 10
}

public readonly record struct ShopPurchaseResult(
    string RequestId,
    int MatchPlayerId,
    bool Success,
    ShopPurchaseFailure Failure,
    string ItemId,
    string DisplayName,
    long Price,
    string InstanceId,
    int UsedSlots)
{
    public static ShopPurchaseResult Rejected(
        string requestId,
        int matchPlayerId,
        ShopPurchaseFailure failure,
        string itemId = "",
        string displayName = "",
        long price = 0,
        int usedSlots = 0)
    {
        return new ShopPurchaseResult(
            requestId,
            matchPlayerId,
            false,
            failure,
            itemId,
            displayName,
            price,
            string.Empty,
            usedSlots);
    }

    public static ShopPurchaseResult Purchased(
        string requestId,
        int matchPlayerId,
        string itemId,
        string displayName,
        long price,
        string instanceId,
        int usedSlots)
    {
        return new ShopPurchaseResult(
            requestId,
            matchPlayerId,
            true,
            ShopPurchaseFailure.None,
            itemId,
            displayName,
            price,
            instanceId,
            usedSlots);
    }
}


/// <summary>
/// Host-authored firearm membership used to restore Shop purchases when a Character becomes
/// visible to a peer or a peer reconnects.
/// </summary>
public readonly record struct ShopPurchasedItem(
    int MatchPlayerId,
    int OwnerPeerId,
    string ItemId,
    string InstanceId);
