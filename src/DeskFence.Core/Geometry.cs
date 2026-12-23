namespace DeskFence.Core;

public readonly record struct Point(int X, int Y);

public readonly record struct Size(int Width, int Height);

/// <summary>桌面坐标系下的整数矩形(左上角原点,单位为像素)。</summary>
public readonly record struct Rect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool Contains(Point p) =>
        p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public bool Intersects(Rect other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}
