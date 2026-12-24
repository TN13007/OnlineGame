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

            // Moving and rotating a cached body must update world-space corners without a rescan.
            _visionWall.Position = new Vector2(100.0f, 20.0f);
            IReadOnlyList<Vector2> movedVertices = _occluderSource.GetWorldVertices(2);
            if (!HasVertex(movedVertices, new Vector2(90.0f, -20.0f)))
            {
                throw new InvalidOperationException(
                    "Cached map geometry did not follow the current body position.");
            }

            _visionWall.Position = new Vector2(100.0f, 0.0f);
            _visionWall.Rotation = Mathf.Pi * 0.5f;
            IReadOnlyList<Vector2> rotatedVertices = _occluderSource.GetWorldVertices(2);
            if (!HasVertex(rotatedVertices, new Vector2(60.0f, -10.0f)))
            {
                throw new InvalidOperationException(
                    "Cached map geometry did not follow the current body rotation.");
            }

            _visionWall.Rotation = 0.0f;

            // Shape dimensions stay cached until the map owner explicitly refreshes geometry.
            CollisionShape2D visionWallCollision =
                _visionWall.GetNode<CollisionShape2D>("CollisionShape2D");
            if (visionWallCollision.Shape is not RectangleShape2D visionWallShape)
            {
                throw new InvalidOperationException(
                    "VisionWall must use a RectangleShape2D for this geometry test.");
            }
            visionWallShape.Size = new Vector2(40.0f, 80.0f);
            IReadOnlyList<Vector2> cachedVertices = _occluderSource.GetWorldVertices(2);
            if (!HasVertex(cachedVertices, new Vector2(90.0f, -40.0f))
                || HasVertex(cachedVertices, new Vector2(80.0f, -40.0f)))
            {
                throw new InvalidOperationException(
                    "Changing shape dimensions must not silently mutate the cached map geometry.");
            }

            if (!_occluderSource.Refresh(out string resizeError))
            {
                throw new InvalidOperationException(resizeError);
            }

            vertices = _occluderSource.GetWorldVertices(2);
            if (!HasVertex(vertices, new Vector2(80.0f, -40.0f))
                || HasVertex(vertices, new Vector2(90.0f, -40.0f)))
            {
                throw new InvalidOperationException(
                    "Refreshing map geometry did not apply the updated shape dimensions.");
            }

            visionWallShape.Size = new Vector2(20.0f, 80.0f);
            if (!_occluderSource.Refresh(out string restoreError))
            {
                throw new InvalidOperationException(restoreError);
            }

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

            if (!_occluderSource.Refresh(out string addError))
            {
                throw new InvalidOperationException(addError);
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

            AssertTargetSectorParity(spaceState, vertices, polygon);

            // Add a second blocker with a one-pixel opening above the first wall.
            // The old polygon remains the reference for visibility through that gap.
            StaticBody2D narrowGapWall = CreateWall(
                "NarrowGapWall",
                new Vector2(100.0f, 50.0f),
                new Vector2(20.0f, 18.0f),
                collisionLayer: 2);
            AddChild(narrowGapWall);
            if (!_occluderSource.Refresh(out string narrowGapRefreshError))
            {
                throw new InvalidOperationException(narrowGapRefreshError);
            }

            IReadOnlyList<Vector2> narrowGapVertices = _occluderSource.GetWorldVertices(2);
            Vector2[] narrowGapPolygon = VisibilityPolygonCalculator.Calculate(
                spaceState,
                Vector2.Zero,
                Vector2.Right,
                200.0f,
                180.0f,
                180,
                2,
                narrowGapVertices,
                null);
            VisionFrame narrowGapReference = new(
                Vector2.Zero, Vector2.Right, narrowGapPolygon);
            AssertVisibilityMatchesReference(
                spaceState,
                narrowGapVertices,
                narrowGapReference,
                new Vector2(150.0f, 40.5f),
                8.0f,
                "one-pixel wall gap");

            RemoveChild(narrowGapWall);
            if (!_occluderSource.Refresh(out string narrowGapCleanupError))
            {
                throw new InvalidOperationException(narrowGapCleanupError);
            }
            narrowGapWall.QueueFree();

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

            // Removing a map-owned collider and refreshing must release it from the cache.
            RemoveChild(addedWall);
            if (!_occluderSource.Refresh(out string removeError))
            {
                throw new InvalidOperationException(removeError);
            }

            vertices = _occluderSource.GetWorldVertices(2);
            if (vertices.Count != 4)
            {
                throw new InvalidOperationException(
                    $"Refresh should remove deleted map geometry; got {vertices.Count} corners.");
            }

            addedWall.QueueFree();

            GD.Print(
                $"VISION_POLYGON_TEST_PASS: blocked at x={blockedRay.Value.X:0.0}; open distance={openRay.Value.Length():0.0}; map corners after removal={vertices.Count}; points={polygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISION_POLYGON_TEST_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }


    private static void AssertTargetSectorParity(
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> vertices,
        Vector2[] referencePolygon)
    {
        VisionFrame referenceFrame = new(Vector2.Zero, Vector2.Right, referencePolygon);
        (Vector2 Center, float Radius)[] edgeCases =
        {
            (new Vector2(140.0f, 0.0f), 8.0f),
            (new Vector2(140.0f, 39.0f), 8.0f),
            (new Vector2(140.0f, 47.0f), 8.0f),
            (new Vector2(140.0f, -47.0f), 8.0f),
            (new Vector2(205.0f, 0.0f), 10.0f),
            (new Vector2(80.0f, 100.0f), 12.0f),
            (new Vector2(2.0f, 0.0f), 8.0f)
        };

        foreach ((Vector2 center, float radius) in edgeCases)
        {
            AssertVisibilityMatchesReference(
                spaceState, vertices, referenceFrame, center, radius, "edge case");
        }

        // Deterministic samples exercise open space, wall edges, range/FOV boundaries
        // and circles that only partially overlap the visible polygon.
        Random random = new(731942);
        for (int index = 0; index < 2500; index++)
        {
            Vector2 center = new(
                (float)(random.NextDouble() * 300.0 - 70.0),
                (float)(random.NextDouble() * 240.0 - 120.0));
            float radius = (float)(random.NextDouble() * 24.0 + 1.0);
            AssertVisibilityMatchesReference(
                spaceState, vertices, referenceFrame, center, radius,
                $"random sample {index}");
        }
    }

    private static void AssertVisibilityMatchesReference(
        PhysicsDirectSpaceState2D spaceState,
        IReadOnlyList<Vector2> vertices,
        VisionFrame referenceFrame,
        Vector2 center,
        float radius,
        string context)
    {
        bool expected = referenceFrame.IntersectsWorldCircle(center, radius);
        bool actual = VisibilityPolygonCalculator.IsWorldCircleVisible(
            spaceState,
            Vector2.Zero,
            Vector2.Right,
            200.0f,
            180.0f,
            180,
            2,
            vertices,
            null,
            center,
            radius);

        if (expected != actual)
        {
            throw new InvalidOperationException(
                $"Target-sector visibility mismatch for {context}: center={center}, " +
                $"radius={radius:0.###}, reference={expected}, optimized={actual}.");
        }
    }

    private static bool HasVertex(
        IReadOnlyList<Vector2> vertices,
        Vector2 expected,
        float tolerance = 0.1f)
    {
        foreach (Vector2 vertex in vertices)
        {
            if (vertex.DistanceTo(expected) <= tolerance)
            {
                return true;
            }
        }

        return false;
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
            Name = "CollisionShape2D",
            Shape = new RectangleShape2D
            {
                Size = size
            }
        };

        body.AddChild(shape);
        return body;
    }
}
