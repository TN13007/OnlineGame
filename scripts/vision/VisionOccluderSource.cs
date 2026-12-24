using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Reads existing map-owned PhysicsBody2D collision shapes for Vision corner sampling.
/// It never creates, changes or owns map collision geometry.
/// </summary>
public sealed class VisionOccluderSource
{
    private readonly List<OccluderShape> _shapes = new();
    private readonly List<Vector2> _worldVertices = new();

    private Node2D? _mapRoot;

    public int ShapeCount => _shapes.Count;
    public int UnsupportedShapeCount { get; private set; }

    /// <summary>
    /// Borrows the map root and builds a cache of supported shape references/local vertices.
    /// </summary>
    public bool Initialize(Node2D mapRoot, out string error)
    {
        if (mapRoot is null
            || !GodotObject.IsInstanceValid(mapRoot)
            || !mapRoot.IsInsideTree())
        {
            error = "VisionOccluderSource requires a valid map root inside the scene tree.";
            return false;
        }

        _mapRoot = mapRoot;
        return Refresh(out error);
    }

    /// <summary>
    /// Re-reads map shape membership and local geometry after map-owned collider changes.
    /// Current node transforms and collision layers are read when vertices are requested.
    /// </summary>
    public bool Refresh(out string error)
    {
        if (_mapRoot is null
            || !GodotObject.IsInstanceValid(_mapRoot)
            || !_mapRoot.IsInsideTree())
        {
            error = "The borrowed map root is no longer available.";
            return false;
        }

        _shapes.Clear();
        _worldVertices.Clear();
        UnsupportedShapeCount = 0;
        CollectShapesRecursive(_mapRoot);

        error = string.Empty;
        return true;
    }

    /// <summary>
    /// Returns world-space corner samples for currently enabled shapes on the selected layers.
    /// The returned list is reused by this source and must not be retained by callers.
    /// </summary>
    public IReadOnlyList<Vector2> GetWorldVertices(uint collisionMask)
    {
        _worldVertices.Clear();
        UnsupportedShapeCount = 0;

        if (collisionMask == 0
            || _mapRoot is null
            || !GodotObject.IsInstanceValid(_mapRoot)
            || !_mapRoot.IsInsideTree())
        {
            return _worldVertices;
        }

        foreach (OccluderShape entry in _shapes)
        {
            if (!GodotObject.IsInstanceValid(entry.ShapeNode)
                || !GodotObject.IsInstanceValid(entry.Body)
                || !entry.ShapeNode.IsInsideTree()
                || !entry.Body.IsInsideTree()
                || entry.ShapeNode.Disabled
                || (entry.Body.CollisionLayer & collisionMask) == 0)
            {
                continue;
            }

            if (entry.LocalVertices.Length == 0)
            {
                UnsupportedShapeCount++;
                continue;
            }

            Transform2D worldTransform = entry.ShapeNode.GlobalTransform;
            foreach (Vector2 localVertex in entry.LocalVertices)
            {
                _worldVertices.Add(worldTransform * localVertex);
            }
        }

        return _worldVertices;
    }

    /// <summary>
    /// Releases borrowed node references. The map itself is never modified.
    /// </summary>
    public void Clear()
    {
        _shapes.Clear();
        _worldVertices.Clear();
        _mapRoot = null;
        UnsupportedShapeCount = 0;
    }

    private void CollectShapesRecursive(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CollisionShape2D shape
                && shape.Shape is Shape2D shapeResource
                && shape.GetParent() is PhysicsBody2D body)
            {
                _shapes.Add(new OccluderShape(
                    shape,
                    body,
                    GetLocalVertices(shapeResource)));
            }

            CollectShapesRecursive(child);
        }
    }

    private static Vector2[] GetLocalVertices(Shape2D shape)
    {
        if (shape is RectangleShape2D rectangle)
        {
            Vector2 halfSize = rectangle.Size * 0.5f;
            return
            [
                new Vector2(-halfSize.X, -halfSize.Y),
                new Vector2(halfSize.X, -halfSize.Y),
                new Vector2(halfSize.X, halfSize.Y),
                new Vector2(-halfSize.X, halfSize.Y)
            ];
        }

        if (shape is ConvexPolygonShape2D convexPolygon)
        {
            return convexPolygon.Points;
        }

        return Array.Empty<Vector2>();
    }

    private sealed class OccluderShape
    {
        public CollisionShape2D ShapeNode { get; }
        public PhysicsBody2D Body { get; }
        public Vector2[] LocalVertices { get; }

        public OccluderShape(
            CollisionShape2D shapeNode,
            PhysicsBody2D body,
            Vector2[] localVertices)
        {
            ShapeNode = shapeNode;
            Body = body;
            LocalVertices = localVertices;
        }
    }
}
