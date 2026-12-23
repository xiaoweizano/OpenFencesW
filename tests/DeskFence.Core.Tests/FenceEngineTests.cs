using DeskFence.Core;
using Xunit;

namespace DeskFence.Core.Tests;

public class FenceEngineTests
{
    private static readonly Size Cell = new(76, 94);
    private static readonly Size Screen = new(1920, 1080);

    private static Fence FenceAt(int x, int y, int w = 400, int h = 300, string name = "f") => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Rect = new Rect(x, y, w, h),
    };

    [Fact]
    public void Finds_fence_containing_point()
    {
        var fence = FenceAt(100, 100);
        var other = FenceAt(600, 100);

        Assert.Same(fence, FenceEngine.FindFenceContaining([fence, other], new Point(150, 120)));
        Assert.Null(FenceEngine.FindFenceContaining([fence, other], new Point(50, 50)));
        // 右边界开区间:恰好在 Right 上的点不算在内
        Assert.Null(FenceEngine.FindFenceContaining([fence], new Point(500, 120)));
    }

    [Fact]
    public void Overlap_detection()
    {
        var a = FenceAt(0, 0, 400, 300);
        var overlapping = FenceAt(300, 200);
        var touching = FenceAt(400, 0, 400, 300); // X 相切,不重叠
        var far = FenceAt(900, 500);

        Assert.True(FenceEngine.OverlapsAny(a, [overlapping]));
        Assert.False(FenceEngine.OverlapsAny(a, [touching]));
        Assert.False(FenceEngine.OverlapsAny(a, [far]));
        Assert.False(FenceEngine.OverlapsAny(a, [a])); // 不与自身比较
    }

    [Fact]
    public void Free_spot_prefers_immediate_right()
    {
        var icons = new List<DesktopIcon> { new(0, "a", new Point(100, 100)) };

        Point? spot = FenceEngine.FindFreeSpot(icons, [], Cell, Screen, new Point(100, 100));

        // 起点对齐网格 (152,188) 后向右一格
        Assert.Equal(new Point(228, 188), spot);
    }

    [Fact]
    public void Free_spot_skips_fences_and_occupied_cells()
    {
        var fence = FenceAt(200, 50, 300, 200);
        var icons = new List<DesktopIcon>
        {
            new(0, "a", new Point(100, 100)),
            new(1, "b", new Point(176, 100)), // 第一个候选位被占
        };

        Point? spot = FenceEngine.FindFreeSpot(icons, [fence], Cell, Screen, new Point(100, 100));

        // (228,188)(304,188)(380,188)(456,188) 都在 fence(右缘 500)内 → (532,188) fence 外且空
        Assert.Equal(new Point(532, 188), spot);
    }

    [Fact]
    public void Free_spot_returns_null_when_screen_full()
    {
        var fence = FenceAt(0, 0, 1920, 1080);

        Point? spot = FenceEngine.FindFreeSpot([], [fence], Cell, Screen, new Point(10, 10));

        Assert.Null(spot);
    }
}
