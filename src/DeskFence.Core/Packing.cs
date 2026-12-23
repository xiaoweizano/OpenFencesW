namespace DeskFence.Core;

/// <summary>
/// Fence 内的压紧排列:从左上角起按列填充(从左到右分列,列内自上而下),按进入顺序对齐图标网格。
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

    /// <summary>计算 Fence 的网格容量(列数、行数、总容量)。</summary>
    public static (int Cols, int Rows, int Capacity) CapacityOf(
        Rect fence,
        Size cell,
        int padding = DefaultPadding,
        int titleBarHeight = DefaultTitleBarHeight)
    {
        int innerW = Math.Max(0, fence.Width - padding * 2);
        int innerH = Math.Max(0, fence.Height - padding * 2 - titleBarHeight);
        int cols = cell.Width > 0 ? innerW / cell.Width : 0;
        int rows = cell.Height > 0 ? innerH / cell.Height : 0;
        cols = Math.Max(1, cols);
        rows = Math.Max(1, rows);
        return (cols, rows, cols * rows);
    }

    /// <summary>为 Fence 内成员计算压紧排列后的绝对坐标。</summary>
    /// <param name="fence">Fence 矩形(桌面坐标系)。</param>
    /// <param name="cell">图标网格单元尺寸(来自宿主列表的 spacing)。</param>
    /// <param name="icons">成员图标,按进入顺序。</param>
    public static Result Arrange(
        Rect fence,
        Size cell,
        IReadOnlyList<DesktopIcon> icons,
        int padding = DefaultPadding,
        int titleBarHeight = DefaultTitleBarHeight)
    {
        int innerX = fence.X + padding;
        int innerY = fence.Y + padding + titleBarHeight;
        int innerW = Math.Max(0, fence.Width - padding * 2);
        int innerH = Math.Max(0, fence.Height - padding * 2 - titleBarHeight);

        int cols = cell.Width > 0 ? innerW / cell.Width : 0;
        int rows = cell.Height > 0 ? innerH / cell.Height : 0;
        cols = Math.Max(1, cols);
        rows = Math.Max(1, rows);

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
                new Point(innerX + col * cell.Width, innerY + row * cell.Height)));
        }

        return new Result { Placements = placements, OverflowIndices = overflow };
    }
}
