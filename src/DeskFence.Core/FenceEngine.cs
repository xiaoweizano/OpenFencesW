namespace DeskFence.Core;

/// <summary>位置制下的栅栏引擎:归属判定、重叠约束、让位寻位(见 ADR 0002)。</summary>
public static class FenceEngine
{
    /// <summary>返回包含点 <paramref name="p"/> 的 Fence;Fence 互不重叠,故至多一个。</summary>
    public static Fence? FindFenceContaining(IEnumerable<Fence> fences, Point p) =>
        fences.FirstOrDefault(f => f.Rect.Contains(p));

    /// <summary>Fence 是否与任意其他 Fence 重叠(拖动/缩放的碰撞约束)。</summary>
    public static bool OverlapsAny(Fence fence, IEnumerable<Fence> others) =>
        others.Any(other => !ReferenceEquals(other, fence) && fence.Rect.Intersects(other.Rect));

    /// <summary>
    /// 为被 Fence 压到(或溢出)的图标寻找让位空位(让位,见 GLOSSARY):
    /// 从 <paramref name="from"/> 所在网格起向右逐格找,要求落在所有 Fence 之外、
    /// 不与现有图标占位冲突(半个网格视为占用)、且不出主屏。落点对齐系统图标网格
    /// (<paramref name="gridOrigin"/> 相位),否则 Explorer snap 会再次造成振荡。
    /// 找不到时返回 null(图标保持原位)。
    /// </summary>
    public static Point? FindFreeSpot(
        IReadOnlyList<DesktopIcon> icons,
        IReadOnlyList<Fence> fences,
        Size cell,
        Size screen,
        Point from,
        Point gridOrigin = default)
    {
        if (cell.Width <= 0 || cell.Height <= 0)
            return null;

        int x = AlignUp(from.X, gridOrigin.X, cell.Width);
        int y = AlignUp(from.Y, gridOrigin.Y, cell.Height);
        int rowStartX = AlignUp(0, gridOrigin.X, cell.Width);

        while (y + cell.Height <= screen.Height)
        {
            x += cell.Width;
            if (x + cell.Width > screen.Width)
            {
                x = rowStartX;
                y += cell.Height;
                continue;
            }

            var candidate = new Point(x, y);
            bool inAnyFence = fences.Any(f => f.Rect.Contains(candidate));
            bool occupied = icons.Any(i =>
                Math.Abs(i.Position.X - candidate.X) < cell.Width / 2 &&
                Math.Abs(i.Position.Y - candidate.Y) < cell.Height / 2);

            if (!inAnyFence && !occupied)
                return candidate;
        }

        return null;
    }

    private static int AlignUp(int min, int origin, int step)
    {
        double k = Math.Ceiling((double)(min - origin) / step);
        return origin + (int)k * step;
    }
}
