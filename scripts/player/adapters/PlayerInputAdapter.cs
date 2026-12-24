using System;
using Godot;

/// <summary>
/// Translates local keyboard/mouse input into source-agnostic Player commands.
/// This adapter is the only Player-scene component that reads the local Input API.
/// </summary>
public partial class PlayerInputAdapter : Node
{
    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    private PlayerController? _player;
    private PlayerControlBinding? _binding;
    private PlayerAim? _aim;
    private PlayerEquipment? _equipment;
    private bool _captureRequested;
    private bool _ownsLocalInput;
    private bool _inputSuspended;
    private bool _stopping;
    private float _requestedRotation;
    private long _nextShotId;
    private bool _interactHeld;
    private double _interactHeartbeatElapsed;

    private const double InteractHeartbeatSeconds = 0.1;

    public event Action<Vector2, float>? MovementUpdated;
    public event Action<long, float>? ShotRequested;
    public event Action<bool>? InteractUpdated;
    public event Action<int>? EquipmentSlotRequested;
    public event Action? DropItemRequested;

    public bool IsInputSuspended => _inputSuspended;

    public override void _Ready()
    {
        _player = GetParent<PlayerController>();
        _binding = GetParent().GetNode<PlayerControlBinding>("ControlBinding");
        _aim = GetParent().GetNode<PlayerAim>("Equipment/AimOrigin");
        _equipment = GetParent().GetNode<PlayerEquipment>("Equipment");
        _inputSuspended = _player.IsLocalInputSuspended;
        _requestedRotation = _player.Rotation;
        _binding.BindingChanged += OnBindingChanged;
        RefreshLocalInputOwnership();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!CanReadLocalInput())
        {
            return;
        }

        if (@event is InputEventMouseButton mouseButton
            && mouseButton.Pressed
            && !_captureRequested)
        {
            _captureRequested = true;
            ApplyMouseCapture();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_captureRequested || Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            return;
        }

        if (@event.IsActionPressed("slot_primary"))
        {
            EquipmentSlotRequested?.Invoke(PlayerEquipment.PrimarySlot);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("slot_bomb"))
        {
            EquipmentSlotRequested?.Invoke(PlayerEquipment.BombSlot);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("drop_item"))
        {
            DropItemRequested?.Invoke();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("fire"))
        {
            if (_aim is not null && _equipment is not null)
            {
                long shotId = ++_nextShotId;
                Vector2 origin = _aim.GetOrigin();
                Vector2 direction = _aim.GetDirection(_requestedRotation);
                if (_equipment.PredictShot(shotId, origin, direction))
                {
                    ShotRequested?.Invoke(shotId, _requestedRotation);
                }
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseMotion mouseMotion)
        {
            float rotationDelta = Mathf.DegToRad(
                mouseMotion.Relative.X * RotationSpeedDegreesPerPixel);
            _requestedRotation = Mathf.Wrap(
                _requestedRotation + rotationDelta,
                -Mathf.Pi,
                Mathf.Pi);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!CanReadLocalInput())
        {
            SetInteractHeld(false);
            return;
        }

        Vector2 direction = Input.GetVector(
            "move_left",
            "move_right",
            "move_up",
            "move_down");
        MovementUpdated?.Invoke(direction, _requestedRotation);

        bool interactPressed = Input.IsActionPressed("interact");
        if (interactPressed != _interactHeld)
        {
            SetInteractHeld(interactPressed);
        }
        else if (interactPressed)
        {
            _interactHeartbeatElapsed += delta;
            if (_interactHeartbeatElapsed >= InteractHeartbeatSeconds)
            {
                _interactHeartbeatElapsed = 0.0;
                InteractUpdated?.Invoke(true);
            }
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut)
        {
            SetInteractHeld(false);
            if (CanReadLocalInput() && _captureRequested)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
        }
        else if (what == NotificationApplicationFocusIn
            && CanReadLocalInput()
            && _captureRequested)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public void RefreshOwnership()
    {
        RefreshLocalInputOwnership();
    }

    public void SetInputSuspended(bool suspended)
    {
        if (_inputSuspended == suspended)
        {
            return;
        }

        _inputSuspended = suspended;
        RefreshLocalInputOwnership();
    }

    public void ResetAim(float rotation)
    {
        _requestedRotation = Mathf.Wrap(rotation, -Mathf.Pi, Mathf.Pi);
    }

    public void Stop()
    {
        if (_stopping)
        {
            return;
        }

        SetInteractHeld(false);
        _stopping = true;
        SetPhysicsProcess(false);
        SetProcessUnhandledInput(false);
        if (_ownsLocalInput)
        {
            _ownsLocalInput = false;
            _captureRequested = false;
            ApplyMouseCapture();
        }
    }

    public override void _ExitTree()
    {
        SetInteractHeld(false);
        if (_binding is not null)
        {
            _binding.BindingChanged -= OnBindingChanged;
        }

        if (_ownsLocalInput)
        {
            _ownsLocalInput = false;
            _captureRequested = false;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private bool CanReadLocalInput()
    {
        return !_stopping
            && !_inputSuspended
            && _player is not null
            && GodotObject.IsInstanceValid(_player)
            && _player.IsAlive
            && _binding?.IsLocalOwner == true;
    }

    private void OnBindingChanged(PlayerControlBinding binding)
    {
        RefreshLocalInputOwnership();
    }

    private void RefreshLocalInputOwnership()
    {
        bool shouldOwnInput = !_stopping
            && !_inputSuspended
            && _player is not null
            && _player.IsAlive
            && _binding?.IsLocalOwner == true;

        if (shouldOwnInput == _ownsLocalInput)
        {
            return;
        }

        _ownsLocalInput = shouldOwnInput;
        if (_ownsLocalInput)
        {
            _requestedRotation = _player!.Rotation;
            _captureRequested = true;
        }
        else
        {
            _captureRequested = false;
            SetInteractHeld(false);
        }

        ApplyMouseCapture();
    }

    private void SetInteractHeld(bool isHeld)
    {
        _interactHeartbeatElapsed = 0.0;
        if (_interactHeld == isHeld)
        {
            return;
        }

        _interactHeld = isHeld;
        InteractUpdated?.Invoke(isHeld);
    }

    private void ApplyMouseCapture()
    {
        Input.MouseMode = _captureRequested
            ? Input.MouseModeEnum.Captured
            : Input.MouseModeEnum.Visible;
    }
}
