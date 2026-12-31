using System;
using System.Collections.Generic;
using Godot;

/// <summary>Physical Bomb world adapter. Area2D detects Host overlaps; snapshots drive visuals.</summary>
public partial class BombWorldObject : Node2D
{
    private Area2D? _pickupArea;
    private Area2D? _defuseArea;
    private Sprite2D? _sprite;
    private Label? _status;
    private ShaderMaterial? _flashMaterial;
    private readonly HashSet<Node2D> _attemptedPickupBodies = new();
    private readonly HashSet<Node2D> _suppressedUntilExitBodies = new();
    private bool _isAuthority;
    private bool _pickupAvailable;
    private bool _isPlanted;
    private double _blinkElapsed;
    private float _fuseRemainingSeconds;

    /// <summary>Reports a raw Area2D body candidate; the mode controller validates Player identity and eligibility.</summary>
    public event Action<Node2D>? PickupCandidateDetected;

    public override void _Ready()
    {
        _pickupArea = GetNodeOrNull<Area2D>("PickupArea");
        _defuseArea = GetNodeOrNull<Area2D>("DefuseArea");
        _sprite = GetNodeOrNull<Sprite2D>("Sprite");
        _status = GetNodeOrNull<Label>("Status");
        _flashMaterial = _sprite?.Material as ShaderMaterial;
        if (_pickupArea is null || _defuseArea is null || _sprite is null || _status is null)
        {
            GD.PushError($"BombWorldObject '{GetPath()}' requires PickupArea, DefuseArea, Sprite and Status children.");
            SetPhysicsProcess(false);
            SetProcess(false);
            Visible = false;
            return;
        }

        _pickupArea.BodyExited += OnPickupBodyExited;
        SetProcess(false);
        SetPhysicsProcess(false);
        Visible = false;
        ApplyAuthority();
    }

    public override void _ExitTree()
    {
        if (_pickupArea is not null)
        {
            _pickupArea.BodyExited -= OnPickupBodyExited;
        }

        PickupCandidateDetected = null;
        ResetPickupRestrictions();
    }

    public void ConfigureAuthority(bool isAuthority)
    {
        _isAuthority = isAuthority;
        ApplyAuthority();
    }

    public void ApplySnapshot(BombModeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        bool hasWorldBomb = snapshot.Phase is BombObjectivePhase.Carried
            or BombObjectivePhase.Dropped or BombObjectivePhase.Planting
            or BombObjectivePhase.Planted or BombObjectivePhase.Defusing;
        bool pickupAvailable = snapshot.Phase == BombObjectivePhase.Dropped;
        bool isPlanted = snapshot.Phase is BombObjectivePhase.Planted or BombObjectivePhase.Defusing;
        if (_pickupAvailable && !pickupAvailable)
        {
            _attemptedPickupBodies.Clear();
        }

        _pickupAvailable = pickupAvailable;
        _isPlanted = isPlanted;
        ApplyAuthority();
        Visible = hasWorldBomb;
        if (!hasWorldBomb)
        {
            _isPlanted = false;
            _fuseRemainingSeconds = 0.0f;
            _blinkElapsed = 0.0;
            SetFlash(0.0f);
            SetProcess(false);
            return;
        }

        GlobalPosition = snapshot.BombPosition;
        _fuseRemainingSeconds = snapshot.FuseRemainingSeconds;
        _status!.Text = snapshot.Phase switch
        {
            BombObjectivePhase.Carried => "BOMB",
            BombObjectivePhase.Dropped => "BOMB · PICK UP",
            BombObjectivePhase.Planting => $"PLANT {snapshot.PlantProgressSeconds:0.0}s",
            BombObjectivePhase.Planted =>
                $"BOMB {snapshot.FuseRemainingSeconds:0.0}s\nHOLD E TO DEFUSE",
            BombObjectivePhase.Defusing =>
                $"DEFUSING {snapshot.DefuseProgressSeconds:0.0}s\nFUSE {snapshot.FuseRemainingSeconds:0.0}s",
            _ => "BOMB"
        };

        if (_isPlanted)
        {
            SetProcess(true);
        }
        else
        {
            _blinkElapsed = 0.0;
            SetFlash(0.0f);
            SetProcess(false);
        }
    }

    public IReadOnlyList<Node2D> GetBodiesInsideDefuseArea()
    {
        if (!_isAuthority || !_isPlanted || _defuseArea is null || !_defuseArea.Monitoring)
        {
            return Array.Empty<Node2D>();
        }

        List<Node2D> bodies = new();
        foreach (Node2D body in _defuseArea.GetOverlappingBodies())
        {
            if (GodotObject.IsInstanceValid(body))
            {
                bodies.Add(body);
            }
        }

        return bodies;
    }

    public bool IsBodyInsideDefuseArea(Node2D body)
    {
        if (!_isAuthority || !_isPlanted || _defuseArea is null
            || !_defuseArea.Monitoring || !GodotObject.IsInstanceValid(body))
        {
            return false;
        }

        foreach (Node2D overlappingBody in _defuseArea.GetOverlappingBodies())
        {
            if (overlappingBody == body)
            {
                return true;
            }
        }

        return false;
    }

    public void SuppressPickupUntilExit(Node2D body)
    {
        if (!GodotObject.IsInstanceValid(body))
        {
            return;
        }

        _suppressedUntilExitBodies.Add(body);
        _attemptedPickupBodies.Add(body);
    }

    public void ResetPickupRestrictions()
    {
        _attemptedPickupBodies.Clear();
        _suppressedUntilExitBodies.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_isAuthority || !_pickupAvailable || _pickupArea is null
            || !_pickupArea.Monitoring)
        {
            return;
        }

        foreach (Node2D body in _pickupArea.GetOverlappingBodies())
        {
            if (!GodotObject.IsInstanceValid(body)
                || _suppressedUntilExitBodies.Contains(body)
                || !_attemptedPickupBodies.Add(body))
            {
                continue;
            }

            PickupCandidateDetected?.Invoke(body);
        }
    }

    public override void _Process(double delta)
    {
        if (!_isPlanted)
        {
            SetFlash(0.0f);
            return;
        }

        _blinkElapsed += delta;
        double frequency = _fuseRemainingSeconds <= 5.0f ? 7.0 : 2.4;
        float flash = 0.5f + 0.5f * Mathf.Sin((float)(_blinkElapsed * frequency * Mathf.Tau));
        SetFlash(flash);
    }

    private void OnPickupBodyExited(Node2D body)
    {
        _attemptedPickupBodies.Remove(body);
        _suppressedUntilExitBodies.Remove(body);
    }

    private void ApplyAuthority()
    {
        if (_pickupArea is null || _defuseArea is null)
        {
            return;
        }

        // Snapshots can be applied from objective events raised inside _PhysicsProcess.
        // Defer Area2D monitoring changes so Godot never mutates overlap state while queries flush.
        _pickupArea.SetDeferred("monitoring", _isAuthority && _pickupAvailable);
        _defuseArea.SetDeferred("monitoring", _isAuthority && _isPlanted);
        SetPhysicsProcess(_isAuthority && _pickupAvailable);
    }

    private void SetFlash(float value)
    {
        _flashMaterial?.SetShaderParameter("flash", Mathf.Clamp(value, 0.0f, 1.0f));
    }
}
