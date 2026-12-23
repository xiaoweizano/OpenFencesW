using DeskFence.Core;
using Xunit;

namespace DeskFence.Core.Tests;

public class PackingCapacityTests
{
    private static readonly Size Cell = new(76, 92);

    [Fact]
    public void Capacity_matches_arrange_grid()
    {
        var fence = new Rect(0, 0, 400, 400);
        var (_, _, capacity) = Packing.CapacityOf(fence, Cell);
        Assert.Equal(15, capacity); // 5 列 × 3 行
    }

    [Fact]
    public void Capacity_clamps_to_one_cell()
    {
        var fence = new Rect(0, 0, 20, 20);
        var (_, _, capacity) = Packing.CapacityOf(fence, Cell);
        Assert.Equal(1, capacity);
    }

    [Fact]
    public void Page_window_of_members_is_arranged()
    {
        // 分页语义:第二页(成员 15..29)从栅格 0 重新开始铺
        var fence = new Rect(0, 0, 400, 400);
        var icons = Enumerable.Range(0, 20).Select(i => new DesktopIcon(i, $"icon-{i}", new Point(i, 0))).ToArray();

        var (_, _, capacity) = Packing.CapacityOf(fence, Cell);
        Assert.Equal(15, capacity);

        var secondPage = icons.Skip(15).Take(capacity).ToList();
        var result = Packing.Arrange(fence, Cell, secondPage);
        Assert.Equal(5, result.Placements.Count);
        Assert.Empty(result.OverflowIndices);
        // 第二页第一个图标也铺在左上角
        Assert.Equal(new Point(Packing.DefaultPadding, Packing.DefaultPadding + Packing.DefaultTitleBarHeight),
            result.Placements[0].Position);
    }
}

public class AutoGroupTests
{
    private static Dictionary<string, IconCategory> SampleMap() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["工具"] = IconCategory.Folder,
        ["Google Chrome.lnk"] = IconCategory.App,
        ["作业票统计.txt"] = IconCategory.File,
    };

    [Fact]
    public void Exact_name_matches()
    {
        Assert.Equal(IconCategory.Folder, AutoGroup.CategoryFor("工具", SampleMap()));
        Assert.Equal(IconCategory.File, AutoGroup.CategoryFor("作业票统计.txt", SampleMap()));
    }

    [Fact]
    public void Bare_label_matches_lnk_entry()
    {
        Assert.Equal(IconCategory.App, AutoGroup.CategoryFor("Google Chrome", SampleMap()));
    }

    [Fact]
    public void Shortcut_suffix_label_matches()
    {
        Assert.Equal(IconCategory.App, AutoGroup.CategoryFor("Google Chrome - 快捷方式", SampleMap()));
    }

    [Fact]
    public void Unknown_label_stays_loose()
    {
        Assert.Null(AutoGroup.CategoryFor("神秘图标", SampleMap()));
    }

    [Fact]
    public void Scan_classifies_files_and_folders()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"deskfence-test-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(dir);
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(dir, "子文件夹"));
            File.WriteAllText(Path.Combine(dir, "Chrome.lnk"), "");
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "");

            var map = AutoGroup.ScanDesktopFolders(dir);

            Assert.Equal(IconCategory.Folder, map["子文件夹"]);
            Assert.Equal(IconCategory.App, map["Chrome.lnk"]);
            Assert.Equal(IconCategory.File, map["notes.txt"]);

            Assert.Equal(IconCategory.Folder, AutoGroup.CategoryFor("子文件夹", map));
            Assert.Equal(IconCategory.App, AutoGroup.CategoryFor("Chrome - 快捷方式", map));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
