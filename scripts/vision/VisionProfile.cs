using Godot;

/// <summary>
/// Data-only tuning profile for one Vision observer.
/// </summary>
[GlobalClass]
public partial class VisionProfile : Resource
{
    [Export(PropertyHint.Range, "64, 1200, 16")]
    public float VisionRadius { get; set; } = 650.0f;

    [Export(PropertyHint.Range, "1, 360, 1")]
    public float FieldOfViewDegrees { get; set; } = 180.0f;

    [Export(PropertyHint.Range, "8, 512, 1")]
    public int RayCount { get; set; } = 128;

    [Export(PropertyHint.Layers2DPhysics)]
    public uint OccluderCollisionMask { get; set; } = 2;

    [Export]
    public Color DarknessColor { get; set; } = new(0.015f, 0.02f, 0.04f, 0.82f);

    [Export]
    public Color VisibleTintColor { get; set; } = new(0.45f, 0.72f, 1.0f, 0.07f);

    /// <summary>
    /// Validates values at the configuration boundary before they reach runtime logic.
    /// </summary>
    public bool TryValidate(out string error)
    {
        if (!float.IsFinite(VisionRadius) || VisionRadius <= 0.0f)
        {
            error = "VisionRadius must be a finite value greater than zero.";
            return false;
        }

        if (!float.IsFinite(FieldOfViewDegrees)
            || FieldOfViewDegrees < 1.0f
            || FieldOfViewDegrees > 360.0f)
        {
            error = "FieldOfViewDegrees must be between 1 and 360.";
            return false;
        }

        if (RayCount is < 8 or > 512)
        {
            error = "RayCount must be between 8 and 512.";
            return false;
        }

        if (OccluderCollisionMask == 0)
        {
            error = "OccluderCollisionMask must select at least one physics layer.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
