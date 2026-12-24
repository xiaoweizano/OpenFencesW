using System.Text;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 桌面窗口结构导航:Progman / WorkerW / SHELLDLL_DefView / SysListView32,
/// 以及"壁纸之上、图标之下"的 WorkerW 夹层点位(Wallpaper Engine 同款手法,见 ADR 0001)。
/// </summary>
public static class DesktopShell
{
    /// <summary>向 Progman 发送此消息会派生一个额外的 WorkerW 层,供壁纸夹层窗口挂载。</summary>
    public const uint WM_PROGMAN_SPLIT = 0x052C;

    private const string ProgmanClass = "Progman";
    private const string WorkerWClass = "WorkerW";
    private const string DefViewClass = "SHELLDLL_DefView";
    private const string ListViewClass = "SysListView32";

    public static IntPtr FindProgman() =>
        NativeMethods.FindWindow(ProgmanClass, null);

    /// <summary>主屏尺寸(像素)。MVP 阶段单屏假设,多显示器留待后续。</summary>
    public static Size GetPrimaryScreenSize() => new(
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN));

    /// <summary>显示/隐藏桌面图标列表窗口本身(双击隐藏的标准手法;Explorer 不允许图标停在屏幕外)。</summary>
    public static void SetDesktopIconsVisible(IntPtr listView, bool visible) =>
        _ = NativeMethods.ShowWindow(listView, visible ? NativeMethods.SW_SHOW : NativeMethods.SW_HIDE);

    /// <summary>窗口句柄是否仍有效(自测用:确认删除后窗口真的销毁)。</summary>
    public static bool IsWindowAlive(IntPtr hwnd) => NativeMethods.IsWindow(hwnd);

    /// <summary>向窗口客户区坐标投递一次右键抬起消息(自测用:模拟标题条右键)。</summary>
    public static void PostRightClick(IntPtr hwnd, int clientX, int clientY) =>
        _ = NativeMethods.PostMessageW(hwnd, 0x0205 /* WM_RBUTTONUP */, IntPtr.Zero,
            (IntPtr)(clientX | (clientY << 16)));

    /// <summary>Alt 键当前是否按下(Alt 编辑态:栅栏整体浮现为可编辑对象)。</summary>
    public static bool IsAltDown() =>
        (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;

    /// <summary>统计可见的 WinForms 弹层窗口(自测用:判断 ContextMenuStrip 是否弹出)。</summary>
    public static int CountWinFormsPopupWindows()
    {
        int count = 0;
        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hWnd))
                return true;
            var sb = new StringBuilder(64);
            _ = NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
            if (sb.ToString().StartsWith("WindowsForms10", StringComparison.Ordinal))
                count++;
            return true;
        }, IntPtr.Zero);
        return count;
    }

    /// <summary>找到桌面图标列表(SysListView32)。Explorer 未就绪或正在重启时返回 IntPtr.Zero。</summary>
    public static IntPtr FindDesktopListView()
    {
        IntPtr defView = FindDefView();
        return defView == IntPtr.Zero
            ? IntPtr.Zero
            : NativeMethods.FindWindowEx(defView, IntPtr.Zero, ListViewClass, null);
    }

    /// <summary>让 Progman 派生壁纸夹层用的 WorkerW。幂等。</summary>
    public static void SplitProgman()
    {
        IntPtr progman = FindProgman();
        if (progman != IntPtr.Zero)
            NativeMethods.SendMessage(progman, WM_PROGMAN_SPLIT, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// 找到可挂载背景层的 WorkerW:不含 DefView 的那个顶层 WorkerW(壁纸之上、图标之下)。
    /// 找不到时回退返回 Progman(极少数机器 0x052C 不分裂,降级可见度待真机验证)。
    /// </summary>
    public static IntPtr FindBackdropParentWorkerW()
    {
        IntPtr holder = IntPtr.Zero;   // 含 DefView 的 WorkerW
        IntPtr backdrop = IntPtr.Zero; // 其后第一个不含 DefView 的 WorkerW

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (!IsClass(hWnd, WorkerWClass))
                return true;

            if (NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, DefViewClass, null) != IntPtr.Zero)
            {
                holder = hWnd;
            }
            else if (holder != IntPtr.Zero && backdrop == IntPtr.Zero)
            {
                backdrop = hWnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return backdrop != IntPtr.Zero ? backdrop : FindProgman();
    }

    private static IntPtr FindDefView()
    {
        IntPtr progman = FindProgman();
        IntPtr defView = progman == IntPtr.Zero
            ? IntPtr.Zero
            : NativeMethods.FindWindowEx(progman, IntPtr.Zero, DefViewClass, null);

        if (defView != IntPtr.Zero)
            return defView;

        // 0x052C 分裂后 DefView 可能挂在某个顶层 WorkerW 之下
        IntPtr found = IntPtr.Zero;
        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (IsClass(hWnd, WorkerWClass))
            {
                IntPtr dv = NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, DefViewClass, null);
                if (dv != IntPtr.Zero)
                {
                    found = dv;
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static bool IsClass(IntPtr hWnd, string expected)
    {
        var sb = new StringBuilder(expected.Length + 8);
        _ = NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString() == expected;
    }
}
