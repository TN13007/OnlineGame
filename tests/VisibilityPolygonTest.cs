using System;
using Godot;

/// <summary>
/// Verifies that the visibility polygon stops at a physics wall and preserves
/// an unobstructed ray within the same 180-degree field of view.
/// </summary>
public partial class VisibilityPolygonTest : Node2D
{
    private bool _testStarted;

    public override void _Ready()
    {
        StaticBody2D wall = new()
        {
            Position = new Vector2(100.0f, 0.0f),
            CollisionLayer = 1,
            CollisionMask = 1
        };

        CollisionShape2D wallShape = new()
        {
            Shape = new RectangleShape2D
            {
                Size = new Vector2(20.0f, 80.0f)
            }
        };
        wall.AddChild(wallShape);
        AddChild(wall);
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
            PhysicsDirectSpaceState2D spaceState = GetWorld2D().DirectSpaceState;
            var vertices = VisibilityPolygonCalculator.CollectOccluderVertices(this);
            Vector2[] polygon = VisibilityPolygonCalculator.Calculate(
                spaceState,
                Vector2.Zero,
                Vector2.Right,
                200.0f,
                180.0f,
                180,
                1,
                vertices,
                null);

            if (vertices.Count != 4)
            {
                throw new InvalidOperationException(
                    $"Expected four rectangle vertices, got {vertices.Count}.");
            }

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
                    $"The forward ray should stop at the near wall face (x=90); got {blockedRay}.");
            }

            if (openRay is null || Mathf.Abs(openRay.Value.Length() - 200.0f) > 1.0f)
            {
                throw new InvalidOperationException(
                    $"The 30-degree open ray should reach the configured radius; got {openRay}.");
            }

            if (polygon.Length <= 181)
            {
                throw new InvalidOperationException(
                    $"Obstacle corner rays were not added to the base samples; polygon had {polygon.Length} points.");
            }

            GD.Print(
                $"VISION_POLYGON_TEST_PASS: blocked at x={blockedRay.Value.X:0.0}; open distance={openRay.Value.Length():0.0}; vertices={vertices.Count}; points={polygon.Length}.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"VISION_POLYGON_TEST_FAIL: {exception}");
            GetTree().Quit(1);
        }
    }
}
