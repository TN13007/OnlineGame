using System;
using Godot;

/// <summary>
/// Translates local keyboard/mouse input into source-agnostic commands for the controlled Character.
/// This adapter is the only Player-scene component that reads the local Input API.
/// </summary>
public partial class PlayerInputAdapter : Node
{
    [Export(PropertyHint.Range, "0.001, 1.0, 0.001")]
    public float RotationSpeedDegreesPerPixel { get; set; } = 0.05f;

    private CharacterController? _character;
    private PlayerControlBinding? _binding;
    private CharacterAim? _aim;
    private CharacterInventory? _inventory;
    private bool _captureRequested;
    private bool _ownsLocalInput;
    private bool _inputSuspended;
    private bool _stopping;
    private float _requestedRotation;
    private long _nextShotId;
    private long _nextMeleeAttackId;
    private bool _interactHeld;
    private double _interactHeartbeatElapsed;

    private const double InteractHeartbeatSeconds = 0.1;

    public event Action<Vector2, float>? MovementUpdated;
    public event Action<long, float>? ShotRequested;
    public event Action<long, float>? MeleeAttackRequested;
    public event Action<bool>? InteractUpdated;
    public event Action<string>? InventoryItemSelectionRequested;
    public event Action? DropItemRequested;

    public bool IsInputSuspended => _inputSuspended;

    public override void _Ready()
    {
        _character = GetParent<CharacterController>();
        _binding = GetParent().GetNode<PlayerControlBinding>("ControlBinding");
        _aim = GetParent().GetNode<CharacterAim>("Inventory/AimOrigin");
        _inventory = GetParent().GetNode<CharacterInventory>("Inventory");
        _inputSuspended = _character.IsLocalInputSuspended;
        _requestedRotation = _character.Rotation;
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

        if (@event.IsActionPressed("inventory_item_1"))
        {
            RequestInventorySelection(0);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("inventory_item_2"))
        {
            RequestInventorySelection(1);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("inventory_item_3"))
        {
            RequestInventorySelection(2);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event.IsActionPressed("inventory_item_4"))
        {
            RequestInventorySelection(3);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventMouseButton wheel
            && wheel.Pressed
            && wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            int direction = wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1;
            string nextInstanceId = _inventory?.GetCycledInstanceId(direction) ?? string.Empty;
            if (!string.IsNullOrEmpty(nextInstanceId))
            {
                InventoryItemSelectionRequested?.Invoke(nextInstanceId);
            }
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("drop_item"))
        {
            if (_inventory?.IsBombSelected == true)
            {
                DropItemRequested?.Invoke();
            }
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("fire"))
        {
            if (_character?.IsSelectedWeaponMelee == true)
            {
                RequestMeleeAttack();
            }
            else if (_character?.IsSelectedWeaponFirearm == true
                && _character.IsSelectedWeaponAutomatic != true)
            {
                RequestShot();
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

        if (_captureRequested
            && Input.MouseMode == Input.MouseModeEnum.Captured
            && _character?.IsSelectedWeaponAutomatic == true
            && Input.IsActionPressed("fire"))
        {
            RequestShot();
        }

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

        if (suspended && _ownsLocalInput)
        {
            MovementUpdated?.Invoke(Vector2.Zero, _requestedRotation);
            SetInteractHeld(false);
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

    private void RequestInventorySelection(int index)
    {
        string instanceId = _inventory?.GetInstanceIdAt(index) ?? string.Empty;
        if (!string.IsNullOrEmpty(instanceId))
        {
            InventoryItemSelectionRequested?.Invoke(instanceId);
        }
    }

    private void RequestShot()
    {
        if (_aim is null || _character is null) return;
        long shotId = ++_nextShotId;
        Vector2 origin = _aim.GetOrigin();
        Vector2 direction = _aim.GetDirection(_requestedRotation);
        if (_character.PredictShot(shotId, origin, direction))
        {
            ShotRequested?.Invoke(shotId, _requestedRotation);
        }
    }

    private void RequestMeleeAttack()
    {
        if (_aim is null || _character is null)
        {
            return;
        }

        long attackId = ++_nextMeleeAttackId;
        Vector2 origin = _aim.GetOrigin();
        Vector2 direction = _aim.GetDirection(_requestedRotation);
        if (_character.PredictMeleeAttack(attackId, origin, direction))
        {
            MeleeAttackRequested?.Invoke(attackId, _requestedRotation);
        }
    }

    private bool CanReadLocalInput()
    {
        return !_stopping
            && !_inputSuspended
            && _character is not null
            && GodotObject.IsInstanceValid(_character)
            && _character.IsAlive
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
            && _character is not null
            && _character.IsAlive
            && _binding?.IsLocalOwner == true;

        if (shouldOwnInput == _ownsLocalInput)
        {
            return;
        }

        _ownsLocalInput = shouldOwnInput;
        if (_ownsLocalInput)
        {
            _requestedRotation = _character!.Rotation;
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
