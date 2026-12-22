using Godot;

/// <summary>
/// Owns the local camera projection for a Player replica.
/// Peer ownership is read from the network adapter, never from Player Domain.
/// </summary>
public partial class PlayerLocalViewAdapter : Node
{
    private PlayerController? _player;
    private PlayerControlBinding? _binding;
    private Camera2D? _camera;
    private bool _playerAlive = true;
    private bool _spectatorCameraActive;
    private bool _stopping;

    public override void _Ready()
    {
        _player = GetParent<PlayerController>();
        _binding = GetParent().GetNode<PlayerControlBinding>("ControlBinding");
        _camera = GetNode<Camera2D>("PlayerCamera");
        _binding.BindingChanged += OnBindingChanged;
        RefreshCamera();
    }

    public void SetPlayerAlive(bool alive)
    {
        _playerAlive = alive;
        RefreshCamera();
    }

    public void SetSpectatorCameraActive(bool active)
    {
        _spectatorCameraActive = active;
        RefreshCamera();
    }

    public void Stop()
    {
        _stopping = true;
        if (_camera is not null)
        {
            _camera.Enabled = false;
        }
    }

    public override void _ExitTree()
    {
        if (_binding is not null)
        {
            _binding.BindingChanged -= OnBindingChanged;
        }

        if (_camera is not null)
        {
            _camera.Enabled = false;
        }
    }

    private void OnBindingChanged(PlayerControlBinding binding)
    {
        RefreshCamera();
    }

    private void RefreshCamera()
    {
        if (_stopping || _camera is null)
        {
            return;
        }

        if (!IsInsideTree() || !_camera.IsInsideTree())
        {
            _camera.Enabled = false;
            return;
        }

        bool isLocalAliveOwner = _playerAlive && _binding?.IsLocalOwner == true;
        _camera.Enabled = isLocalAliveOwner || _spectatorCameraActive;
        if (_camera.Enabled)
        {
            _camera.MakeCurrent();
        }
    }
}
