using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Verifies the map-reader, collision-layer isolation and visibility polygon contracts.
/// </summary>
public partial class VisibilityPolygonTest : Node2D
{
    private readonly VisionOccluderSource _occluderSource = new();
    private StaticBody2D _visionWall = null!;
    private bool _testStarted;

    public override void _Ready()
    {
        // This body must not block Vision: it remains on the existing World layer only.
        AddChild(CreateWall(
            "NonVisionWall",
            new Vector2(30.0f, 0.0f),
            new Vector2(20.0f, 80.0f),
            collisionLayer: 1));

        _visionWall = CreateWall(
            "VisionWall",
            new Vector2(100.0f, 0.0f),
            new Vector2(20.0f, 80.0f),
            collisionLayer: 2);
        AddChild(_visionWall);

        if (!_occluderSource.Initialize(this, out string error))
        {
            throw new InvalidOperationException(error);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_testStarted)
        {
            return;
        }

        _testStarted = true;
        RunTest();
    }

    private void RunTest()
    {
        try
        {
            IReadOnlyList<Vector2> vertices = _occluderSource.GetWorldVertices(2);
            if (vertices.Count != 4)
            {
                throw new InvalidOperationException(
                    $"Expected four Vision-layer rectangle corners; got {vertices.Count}.");
            }

            // Moving a cached body must update its world-space corner samples without a rescan.
            _visionWall.Position = new Vector2(100.0f, 20.0f);
            IReadOnlyList<Vector2> movedVertices = _occluderSource.GetWorldVertices(2);
            bool followsTransform = false;
            foreach (Vector2 point in movedVertices)
            {
                if (Mathf.Abs(point.Y - (-20.0f)) < 0.1f)
                {
                    followsTransform = true;
                    break;
                }
            }

            if (!followsTransform)
            {
                throw new InvalidOperationException(
                    "Cached map geometry did not follow the current CollisionShape2D transform.");
            }

            _visionWall.Position = new Vector2(100.0f, 0.0f);

            // New map geometry is only incorporated after the map owner requests Refresh.
            StaticBody2D addedWall = CreateWall(
                "AddedVisionWall",
                new Vector2(150.0f, 300.0f),
                new Vector2(20.0f, 80.0f),
                collisionLayer: 2);
            AddChild(addedWall);

            if (_occluderSource.GetWorldVertices(2).Count != 4)
            {
                throw new InvalidOperationException(
                    "New map geometry was included without an explicit Refresh call.");
            }

            if (!_occluderSource.Refresh(out string refreshError))
            {
                throw new InvalidOperationException(refreshError);
            }

            vertices = _occluderSource.GetWorldVertices(2);
            if (vertices.Count != 8)
            {
                throw new InvalidOperationException(
                    $"Refresh should include both Vision-layer rectangles; got {vertices.Count} corners.");
            }

            PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;
            Vector2[] polygon = VisibilityPolygonCalculator.Calculate(
                spaceState,
                Vector2.Zero,
                Vector2.Right,
                200.0f,
                180.0f,
                180,
                2,
                vertices,
                null);

            Vector2? blockedRay = null;
            Vector2? openRay = null;
            foreach (Vector2 point in polygon)
            {
                if (point.LengthSquared() < 0.0001f)
                {
                    continue;
                }

                float angle = VisibilityPolygonCalculator.GetSignedAngle(Vector2.Right, point);
                if (Mathf.Abs(angle) < 0.0001f)
                {
                    blockedRay = point;
                }

                if (Mathf.Abs(angle - Mathf.Pi / 6.0f) < 0.0001f)
                {
                    openRay = point;
                }

                if (Mathf.Abs(angle) > Mathf.Pi / 2.0f + 0.001f)
                {
                    throw new InvalidOperationException(
                        $"A visibility point escaped the 180-degree field of view: {angle} radians.");
                }
            }

            if (blockedRay is null || Mathf.Abs(blockedRay.Value.X - 90.0f) > 1.0f)
            {
                throw new InvalidOperationException(
                    $"The ray should ignore the layer-1 body and stop at the Vision wall (x=90); got {blockedRay}.");
            }

            if (openRay is null || Mathf.Abs(openRay.Value.Length() - 200.0f) > 1.0f)
            {
                throw new InvalidOperationException(
                    $"The unobstructed 30-degree ray should reach the configured radius; got {openRay}.");
            }

            if (polygon.Length <= 181)
            {
                throw new InvalidOperationException(
                    $"Obstacle corner rays were not added to the base samples; polygon had {polygon.Length} points.");
            }

            GD.Print(
                $"VISION_POLYGON_TEST_PASS: blocked at x={blockedRay.Value.X:0.0}; open distance={openRay.Value.Length():0.0}; map corners={vertices.Count}; points={polygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISION_POLYGON_TEST_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }

    private static StaticBody2D CreateWall(
        string nodeName,
        Vector2 position,
        Vector2 size,
        uint collisionLayer)
    {
        StaticBody2D body = new()
        {
            Name = nodeName,
            Position = position,
            CollisionLayer = collisionLayer,
            CollisionMask = 1
        };

        CollisionShape2D shape = new()
        {
            Shape = new RectangleShape2D
            {
                Size = size
            }
        };

        body.AddChild(shape);
        return body;
    }
}
