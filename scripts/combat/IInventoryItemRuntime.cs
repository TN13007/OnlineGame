/// <summary>
/// Identifies one concrete runtime associated with a carried Inventory entry.
/// It deliberately contains no item-use or weapon-specific action methods.
/// </summary>
public interface IInventoryItemRuntime
{
    InventoryItemDefinition ItemDefinition { get; }
    string InstanceId { get; }
}
