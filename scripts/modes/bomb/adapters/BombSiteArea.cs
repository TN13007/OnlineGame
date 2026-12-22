using Godot;

/// <summary>
/// Editor-authored Bomb planting region. Maps place this scene under their BombSites container.
/// Only the Host should use ContainsPlayer to produce the authoritative IsInsideBombSite fact.
/// </summary>
[Tool]
[GlobalClass]
public partial class BombSiteArea : Area2D
{
    private CollisionShape2D? _collisionShape;
    private Shape2D? _siteShape;

    [ExportGroup("Bomb Site")]
    [Export]
    public string SiteId { get; set; } = "A";

    [Export]
    public Shape2D? SiteShape
    {
        get => _siteShape;
        set
        {
            _siteShape = value;
            if (_collisionShape is not null
                && GodotObject.IsInstanceValid(_collisionShape))
            {
                _collisionShape.Shape = _siteShape;
            }
        }
    }

    public override void _Ready()
    {
        _collisionShape = GetNodeOrNull<CollisionShape2D>("CollisionShape2D");
        if (_collisionShape is null)
        {
            GD.PushError($"BombSiteArea '{GetPath()}' requires a CollisionShape2D child.");
            Monitoring = false;
            return;
        }

        _siteShape ??= _collisionShape.Shape;
        if (_siteShape is null)
        {
            GD.PushError($"BombSiteArea '{GetPath()}' requires a SiteShape resource.");
            Monitoring = false;
            return;
        }

        _collisionShape.Shape = _siteShape;
    }

    /// <summary>
    /// Returns the current physics overlap for a Player body.
    /// Call from the authoritative Host after the physics step; this is not client input.
    /// </summary>
    public bool ContainsPlayer(PlayerController? player)
    {
        return player is not null
            && GodotObject.IsInstanceValid(player)
            && IsInsideTree()
            && player.IsInsideTree()
            && Monitoring
            && OverlapsBody(player);
    }
}
