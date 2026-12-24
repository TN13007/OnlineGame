using Godot;

/// <summary>
/// Map-owned selection of the Vision profile used by observers in this arena.
/// </summary>
[GlobalClass]
public partial class VisionMapSettings : Node
{
    [Export]
    public VisionProfile? Profile { get; set; }

    /// <summary>
    /// Returns the authored map profile only when it is present and valid.
    /// </summary>
    public bool TryGetProfile(out VisionProfile? profile, out string error)
    {
        profile = Profile;
        if (profile is null)
        {
            error = "The map must assign a VisionProfile.";
            return false;
        }

        if (!profile.TryValidate(out error))
        {
            profile = null;
            return false;
        }

        error = string.Empty;
        return true;
    }
}
