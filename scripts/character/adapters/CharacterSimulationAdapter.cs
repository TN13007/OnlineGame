using Godot;

/// <summary>
/// Invokes Character application simulation on the authoritative Host only.
/// Networking authority remains at this Godot adapter boundary.
/// </summary>
public partial class CharacterSimulationAdapter : Node
{
    private CharacterController? _player;
    private bool _stopping;

    public override void _Ready()
    {
        _player = GetParent<CharacterController>();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_stopping || !Multiplayer.HasMultiplayerPeer() || !Multiplayer.IsServer())
        {
            return;
        }

        _player?.Simulate((float)delta);
    }

    public void Stop()
    {
        _stopping = true;
        SetPhysicsProcess(false);
    }
}
