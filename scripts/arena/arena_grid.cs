using Godot;

/// <summary>
/// Draws a configurable reference grid over the test arena floor.
/// </summary>
public partial class ArenaGrid : Node2D
{
    [Export]
    public Vector2 ArenaSize { get; set; } = new(1600.0f, 1000.0f);

    [Export(PropertyHint.Range, "10, 250, 10")]
    public float CellSize { get; set; } = 50.0f;

    [Export(PropertyHint.Range, "1, 16, 1")]
    public int MajorLineEvery { get; set; } = 4;

    [Export]
    public Color MinorLineColor { get; set; } = new(0.34f, 0.39f, 0.45f, 0.28f);

    [Export]
    public Color MajorLineColor { get; set; } = new(0.48f, 0.54f, 0.62f, 0.48f);

    public override void _Draw()
    {
        if (CellSize <= 0.0f || MajorLineEvery <= 0)
        {
            return;
        }

        Vector2 halfSize = ArenaSize * 0.5f;
        int verticalLineCount = Mathf.FloorToInt(ArenaSize.X / CellSize);
        int horizontalLineCount = Mathf.FloorToInt(ArenaSize.Y / CellSize);

        for (int i = 0; i <= verticalLineCount; i++)
        {
            float x = -halfSize.X + i * CellSize;
            bool isMajor = i % MajorLineEvery == 0;
            DrawLine(
                new Vector2(x, -halfSize.Y),
                new Vector2(x, halfSize.Y),
                isMajor ? MajorLineColor : MinorLineColor,
                isMajor ? 2.0f : 1.0f);
        }

        for (int i = 0; i <= horizontalLineCount; i++)
        {
            float y = -halfSize.Y + i * CellSize;
            bool isMajor = i % MajorLineEvery == 0;
            DrawLine(
                new Vector2(-halfSize.X, y),
                new Vector2(halfSize.X, y),
                isMajor ? MajorLineColor : MinorLineColor,
                isMajor ? 2.0f : 1.0f);
        }
    }
}
