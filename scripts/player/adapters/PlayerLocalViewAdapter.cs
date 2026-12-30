using System;
using Godot;

/// <summary>
/// Owns the local camera projection for the controlled Character replica.
/// Peer ownership is read from the network adapter, never from Character Domain.
/// </summary>
public partial class PlayerLocalViewAdapter : Node
{
    private CharacterController? _character;
    private PlayerControlBinding? _binding;
    private Camera2D? _camera;
    private bool _spectatorCameraActive;
    private bool _stopping;

    /// <summary>
    /// Raised when this process starts or stops using this Player's camera.
    /// </summary>
    public event Action<bool>? CameraActiveChanged;

    public bool IsCameraActive => _camera?.Enabled == true;

    public override void _Ready()
    {
        _character = GetParent<CharacterController>();
        _binding = GetParent().GetNode<PlayerControlBinding>("ControlBinding");
        _camera = GetNode<Camera2D>("PlayerCamera");
        _binding.BindingChanged += OnBindingChanged;
        RefreshCamera();
    }

    public void RefreshOwnership()
    {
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
        SetCameraEnabled(false);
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
            SetCameraEnabled(false);
            return;
        }

        bool isLocalAliveOwner = _character?.IsAlive == true && _binding?.IsLocalOwner == true;
        SetCameraEnabled(isLocalAliveOwner || _spectatorCameraActive);
        if (_camera.Enabled)
        {
            _camera.MakeCurrent();
        }
    }

    private void SetCameraEnabled(bool enabled)
    {
        if (_camera is null || _camera.Enabled == enabled)
        {
            return;
        }

        _camera.Enabled = enabled;
        CameraActiveChanged?.Invoke(enabled);
    }
}
