namespace DeskFence.Core;

/// <summary>
/// Fence 内的压紧排列:从左上角起按列填充(从左到右分列,列内自上而下),按进入顺序对齐图标网格。
/// 目标坐标必须落在真实系统图标网格上(Explorer 会把写入坐标 snap 到网格,
/// 不对齐会导致"写入→snap→读回不符→再写"的轮询振荡)。
/// 不支持在 Fence 内手动摆放(见 ADR 0002)。
/// </summary>
public static class Packing
{
    public const int DefaultPadding = 8;
    public const int DefaultTitleBarHeight = 28;

    public sealed class Result
    {
        public required IReadOnlyList<Placement> Placements { get; init; }

        /// <summary>Fence 容纳不下、保持原位不动的图标序号。</summary>
        public required IReadOnlyList<int> OverflowIndices { get; init; }
    }

    public readonly record struct Placement(int IconIndex, Point Position);

    /// <summary>计算 Fence 的网格容量(列数、行数、总容量),网格与 <paramref name="gridOrigin"/> 相位对齐。</summary>
    public static (int Cols, int Rows, int Capacity) CapacityOf(
        Rect fence,
        Size cell,
        Point gridOrigin = default,
        int padding = DefaultPadding,
        int titleBarHeight = DefaultTitleBarHeight)
    {
        (int firstX, int firstY, int cols, int rows) = Grid(fence, cell, gridOrigin, padding, titleBarHeight);
        _ = firstX;
        _ = firstY;
        return (cols, rows, cols * rows);
    }

    /// <summary>为 Fence 内成员计算压紧排列后的绝对坐标(对齐到系统图标网格)。</summary>
    /// <param name="fence">Fence 矩形(桌面坐标系)。</param>
    /// <param name="cell">图标网格单元尺寸(来自宿主列表的 spacing)。</param>
    /// <param name="icons">成员图标,按进入顺序。</param>
    /// <param name="gridOrigin">系统图标网格相位:所有合法图标坐标满足 x ≡ gridOrigin.X (mod cell.Width)。</param>
    public static Result Arrange(
        Rect fence,
        Size cell,
        IReadOnlyList<DesktopIcon> icons,
        Point gridOrigin = default,
        int padding = DefaultPadding,
        int titleBarHeight = DefaultTitleBarHeight)
    {
        (int firstX, int firstY, int cols, int rows) = Grid(fence, cell, gridOrigin, padding, titleBarHeight);

        int capacity = cols * rows;
        var placements = new List<Placement>(Math.Min(icons.Count, capacity));
        var overflow = new List<int>();

        for (int i = 0; i < icons.Count; i++)
        {
            if (i >= capacity)
            {
                overflow.Add(icons[i].Index);
                continue;
            }

            int col = i / rows;
            int row = i % rows;
            placements.Add(new Placement(
                icons[i].Index,
                new Point(firstX + col * cell.Width, firstY + row * cell.Height)));
        }

        return new Result { Placements = placements, OverflowIndices = overflow };
    }

    /// <summary>Fence 内对齐到系统网格的首格坐标与可用列/行数。</summary>
    private static (int FirstX, int FirstY, int Cols, int Rows) Grid(
        Rect fence,
        Size cell,
        Point gridOrigin,
        int padding,
        int titleBarHeight)
    {
        if (cell.Width <= 0 || cell.Height <= 0)
            return (fence.X + padding, fence.Y + padding + titleBarHeight, 1, 1);

        int firstX = AlignUp(fence.X + padding, gridOrigin.X, cell.Width);
        int firstY = AlignUp(fence.Y + padding + titleBarHeight, gridOrigin.Y, cell.Height);

        // 整格必须落在 Fence 内(末格右/下缘不超边界),至少保留 1 格
        int cols = Math.Max(1, (fence.Right - padding - firstX - cell.Width) / cell.Width + 1);
        int rows = Math.Max(1, (fence.Bottom - padding - firstY - cell.Height) / cell.Height + 1);
        return (firstX, firstY, cols, rows);
    }

    /// <summary>返回网格上 &gt;= <paramref name="min"/> 的最小坐标(origin + k·step)。</summary>
    private static int AlignUp(int min, int origin, int step)
    {
        double k = Math.Ceiling((double)(min - origin) / step);
        return origin + (int)k * step;
    }
}
