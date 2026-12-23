using DeskFence.Core;
using DeskFence.Platform.Windows;

namespace DeskFence.App;

/// <summary>
/// 技术验证入口(ADR 0001 两大风险点):桌面图标跨进程读写 + WorkerW 壁纸夹层窗口。
/// 跑通后此文件将被真正的应用装配(Avalonia + 托盘)替换。
/// </summary>
internal static class Program
{
    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("== DeskFence 技术验证 ==");

        if (!TryDumpDesktopIcons(out IntPtr listView))
            return 1;

        using var iconList = new DesktopIconList(listView);
        using var backdrop = BackdropWindow.CreateAndShow();

        Size cell = iconList.GetSpacing();
        Console.WriteLine($"图标网格单元:{cell.Width} x {cell.Height}");

        // 示例栅栏:屏幕中央 480x320
        var demoFence = new Fence
        {
            Id = Guid.NewGuid(),
            Name = "示例栅栏",
            Rect = new Rect(
                (NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN) - 480) / 2,
                (NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN) - 320) / 2,
                480, 320),
        };
        backdrop.Render([demoFence]);

        Console.WriteLine();
        Console.WriteLine("看桌面中央:应有一个半透明圆角栅栏框,压在壁纸之上、图标之下,鼠标可穿透。");
        Console.WriteLine("按 Ctrl+C 退出(退出后桌面恢复原状,示例框消失)。");
        BackdropWindow.RunMessageLoop();
        return 0;
    }

    private static bool TryDumpDesktopIcons(out IntPtr listView)
    {
        listView = DesktopShell.FindDesktopListView();
        if (listView == IntPtr.Zero)
        {
            Console.WriteLine("未找到桌面图标列表(SysListView32):Explorer 桌面尚未就绪?");
            return false;
        }

        using var icons = new DesktopIconList(listView);
        Console.WriteLine($"桌面图标共 {icons.Count} 个:");
        foreach (DesktopIcon icon in icons.GetAll())
            Console.WriteLine($"  [{icon.Index,2}] ({icon.Position.X,5},{icon.Position.Y,5})  {icon.Label}");

        Console.WriteLine();
        return true;
    }
}
