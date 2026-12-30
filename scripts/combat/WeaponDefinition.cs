using Godot;

/// <summary>
/// Common authored identity for a non-stackable weapon family.
/// Behavior-specific values belong to FirearmDefinition or MeleeWeaponDefinition.
/// </summary>
[GlobalClass]
public partial class WeaponDefinition : InventoryItemDefinition
{
    public override bool TryValidate(out string error)
    {
        if (!base.TryValidate(out error))
        {
            return false;
        }

        if (MaxStack != 1)
        {
            error = "Weapons must be non-stackable (MaxStack must equal 1).";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
