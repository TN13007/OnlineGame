using Godot;

/// <summary>
/// Authored configuration for a close-range melee weapon.
/// Values remain invalid until explicitly authored; no gameplay defaults are inferred.
/// </summary>
[GlobalClass]
public partial class MeleeWeaponDefinition : WeaponDefinition
{
    [Export(PropertyHint.Range, "1, 100, 1, or_greater")]
    public int Damage { get; set; }

    [Export(PropertyHint.Range, "0.1, 256, 0.1, or_greater")]
    public float Reach { get; set; }

    [Export(PropertyHint.Range, "0.1, 128, 0.1, or_greater")]
    public float HitRadius { get; set; }

    [Export(PropertyHint.Range, "0.01, 5, 0.01, or_greater")]
    public float Cooldown { get; set; }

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

        if (!float.IsFinite(Reach) || Reach <= 0.0f)
        {
            error = "Reach must be a finite value greater than zero.";
            return false;
        }

        if (!float.IsFinite(HitRadius) || HitRadius <= 0.0f)
        {
            error = "HitRadius must be a finite value greater than zero.";
            return false;
        }

        if (!float.IsFinite(Cooldown) || Cooldown <= 0.0f)
        {
            error = "Cooldown must be a finite value greater than zero.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
