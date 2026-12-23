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
    public void Arranges_column_first_from_first_aligned_cell()
    {
        // 网格 origin(0,0):首格 = (76, 92);列优先:三个都落在第 0 列
        var fence = new Rect(0, 0, 400, 400);
        var icons = new[] { Icon(0), Icon(1), Icon(2) };

        var result = Packing.Arrange(fence, Cell, icons);

        Assert.Equal(3, result.Placements.Count);
        Assert.Empty(result.OverflowIndices);
        Assert.Equal(new Point(76, 92), result.Placements[0].Position);
        Assert.Equal(new Point(76, 184), result.Placements[1].Position);
        Assert.Equal(new Point(76, 276), result.Placements[2].Position);
    }

    [Fact]
    public void Places_are_aligned_to_system_grid_origin()
    {
        // 系统网格 origin(16,2)、cell(76,94):首格 (320,284),容量 3,第 4 个溢出
        var cell = new Size(76, 94);
        var origin = new Point(16, 2);
        var fence = new Rect(300, 220, 260, 240);
        var icons = new[] { Icon(0), Icon(1), Icon(2), Icon(3) };

        var result = Packing.Arrange(fence, cell, icons, origin);

        Assert.Equal(3, result.Placements.Count);
        Assert.Equal([3], result.OverflowIndices);
        Assert.Equal(new Point(320, 284), result.Placements[0].Position);
        Assert.Equal(new Point(396, 284), result.Placements[1].Position);
        Assert.Equal(new Point(472, 284), result.Placements[2].Position);
        // 每个落点都在网格相位上(Explorer snap 不会改变坐标)
        Assert.All(result.Placements, p =>
        {
            Assert.Equal(0, (p.Position.X - origin.X) % cell.Width);
            Assert.Equal(0, (p.Position.Y - origin.Y) % cell.Height);
        });
    }

    [Fact]
    public void Overflowing_icons_are_not_moved()
    {
        // 100x100:对齐后 1 列 1 行,容量 = 1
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

        Assert.Equal(6, result.Placements.Count);
        Assert.All(result.Placements, p =>
        {
            Assert.True(p.Position.X >= fence.X && p.Position.X < fence.Right);
            Assert.True(p.Position.Y >= fence.Y && p.Position.Y < fence.Bottom);
        });
    }
}