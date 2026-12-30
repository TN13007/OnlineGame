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

    [Export(PropertyHint.Range, "0, 12, 0.05")]
    public float RecoilPerShotDegrees { get; set; }

    [Export(PropertyHint.Range, "0, 30, 0.05")]
    public float MaximumRecoilDegrees { get; set; }

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float RecoilRecoveryDegreesPerSecond { get; set; }

    [Export(PropertyHint.Range, "0, 30, 0.1")]
    public float MovementSpreadDegrees { get; set; }

    [Export]
    public Color PresentationTint { get; set; } = Colors.White;

    [Export(PropertyHint.Range, "0.1, 2, 0.05")]
    public float ShotPitchScale { get; set; } = 1.0f;

    [Export]
    public AudioStream? ShotSound { get; set; }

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

        if (!float.IsFinite(RecoilPerShotDegrees) || RecoilPerShotDegrees < 0.0f
            || !float.IsFinite(MaximumRecoilDegrees) || MaximumRecoilDegrees < 0.0f
            || !float.IsFinite(RecoilRecoveryDegreesPerSecond) || RecoilRecoveryDegreesPerSecond < 0.0f
            || !float.IsFinite(MovementSpreadDegrees) || MovementSpreadDegrees < 0.0f)
        {
            error = "Recoil and movement spread values must be finite and non-negative.";
            return false;
        }

        if (!float.IsFinite(ShotPitchScale) || ShotPitchScale <= 0.0f)
        {
            error = "ShotPitchScale must be a finite value greater than zero.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
