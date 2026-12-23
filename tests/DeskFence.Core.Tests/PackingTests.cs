using DeskFence.Core;
using Xunit;

namespace DeskFence.Core.Tests;

public class PackingTests
{
    private static readonly Size Cell = new(76, 92);

    private static DesktopIcon Icon(int index, int x = 0, int y = 0) =>
        new(index, $"icon-{index}", new Point(x, y));

    [Fact]
    public void Empty_members_yield_no_placements()
    {
        var result = Packing.Arrange(new Rect(0, 0, 400, 300), Cell, []);

        Assert.Empty(result.Placements);
        Assert.Empty(result.OverflowIndices);
    }

    [Fact]
    public void Arranges_column_first_from_top_left()
    {
        // 400x400,内区 384x364 → 5 列 x 3 行
        var fence = new Rect(0, 0, 400, 400);
        var icons = new[] { Icon(0), Icon(1), Icon(2) };

        var result = Packing.Arrange(fence, Cell, icons);

        Assert.Equal(3, result.Placements.Count);
        Assert.Empty(result.OverflowIndices);
        // 列优先:三个都落在第 0 列,行 0/1/2
        int innerX = Packing.DefaultPadding;
        int innerY = Packing.DefaultPadding + Packing.DefaultTitleBarHeight;
        Assert.Equal(new Point(innerX, innerY), result.Placements[0].Position);
        Assert.Equal(new Point(innerX, innerY + Cell.Height), result.Placements[1].Position);
        Assert.Equal(new Point(innerX, innerY + Cell.Height * 2), result.Placements[2].Position);
    }

    [Fact]
    public void Overflowing_icons_are_not_moved()
    {
        // 100x100,内区高 64 → 1 列 0 行 → clamp 1 行;容量 = 1
        var fence = new Rect(0, 0, 100, 100);
        var icons = new[] { Icon(0), Icon(1) };

        var result = Packing.Arrange(fence, Cell, icons);

        Assert.Single(result.Placements);
        Assert.Equal([1], result.OverflowIndices);
    }

    [Fact]
    public void Tiny_fence_still_places_first_icon()
    {
        // 极小 Fence:cols/rows 被钳制为 1x1,第一个图标仍可放置
        var fence = new Rect(0, 0, 20, 20);
        var icons = new[] { Icon(0) };

        var result = Packing.Arrange(fence, Cell, icons);

        Assert.Single(result.Placements);
        Assert.Empty(result.OverflowIndices);
    }

    [Fact]
    public void Positions_are_inside_fence()
    {
        var fence = new Rect(500, 300, 500, 400);
        var icons = Enumerable.Range(0, 6).Select(i => Icon(i)).ToArray();

        var result = Packing.Arrange(fence, Cell, icons);

        Assert.All(result.Placements, p =>
        {
            Assert.True(p.Position.X >= fence.X && p.Position.X < fence.Right);
            Assert.True(p.Position.Y >= fence.Y && p.Position.Y < fence.Bottom);
        });
    }
}
