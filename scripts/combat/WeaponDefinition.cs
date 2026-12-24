using Godot;

/// <summary>
/// Immutable authored identity and firing configuration for one firearm type.
/// Runtime cooldown, random state, ownership and hit resolution belong to HitscanWeapon.
/// </summary>
[GlobalClass]
public partial class WeaponDefinition : Resource
{
    [Export]
    public string ItemId { get; set; } = string.Empty;

    [Export]
    public string DisplayName { get; set; } = string.Empty;

    [Export]
    public bool IsAutomatic { get; set; }

    [Export(PropertyHint.Range, "1, 10, 1, or_greater")]
    public int Damage { get; set; } = 1;

    [Export(PropertyHint.Range, "1, 2000, 1, or_greater")]
    public float Range { get; set; } = 700.0f;

    [Export(PropertyHint.Range, "0, 2, 0.01")]
    public float FireCooldown { get; set; } = 0.16f;

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float SpreadAngleDegrees { get; set; } = 1.5f;

    /// <summary>
    /// Validates authored values before a runtime weapon can use this definition.
    /// </summary>
    public bool TryValidate(out string error)
    {
        if (string.IsNullOrWhiteSpace(ItemId))
        {
            error = "ItemId must not be empty.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            error = "DisplayName must not be empty.";
            return false;
        }

        if (Damage < 1)
        {
            error = "Damage must be at least 1.";
            return false;
        }

        if (!float.IsFinite(Range) || Range <= 0.0f)
        {
            error = "Range must be a finite value greater than zero.";
            return false;
        }

        if (!float.IsFinite(FireCooldown) || FireCooldown < 0.0f)
        {
            error = "FireCooldown must be a finite value greater than or equal to zero.";
            return false;
        }

        if (!float.IsFinite(SpreadAngleDegrees)
            || SpreadAngleDegrees < 0.0f
            || SpreadAngleDegrees > 180.0f)
        {
            error = "SpreadAngleDegrees must be between 0 and 180.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
