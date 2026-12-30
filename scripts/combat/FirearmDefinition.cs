using Godot;

/// <summary>
/// Authored configuration for weapons that use the shared hitscan firearm runtime.
/// Per-instance cooldown, spread RNG and recoil state must stay in the runtime.
/// </summary>
[GlobalClass]
public partial class FirearmDefinition : WeaponDefinition
{
    [Export]
    public bool IsAutomatic { get; set; }

    [Export(PropertyHint.Range, "1, 100, 1, or_greater")]
    public int Damage { get; set; } = 1;

    [Export(PropertyHint.Range, "1, 2000, 1, or_greater")]
    public float Range { get; set; } = 700.0f;

    [Export(PropertyHint.Range, "0.001, 2, 0.001, or_greater")]
    public float FireCooldown { get; set; } = 0.16f;

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float SpreadAngleDegrees { get; set; } = 1.5f;

    public override bool TryValidate(out string error)
    {
        if (!base.TryValidate(out error))
        {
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

        if (!float.IsFinite(FireCooldown) || FireCooldown <= 0.0f)
        {
            error = "FireCooldown must be a finite value greater than zero.";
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
