using System;
using Godot;

/// <summary>
/// Marks the beginning or end of SceneTree user Node callbacks for a profiling window.
/// Attach one instance at the lowest priority and one at the highest priority.
/// </summary>
public partial class HostCapacityProfileTimingMarker : Node
{
    public Action? ProcessCallback { get; set; }
    public Action? PhysicsProcessCallback { get; set; }

    public override void _Process(double delta)
    {
        ProcessCallback?.Invoke();
    }

    public override void _PhysicsProcess(double delta)
    {
        PhysicsProcessCallback?.Invoke();
    }
}
