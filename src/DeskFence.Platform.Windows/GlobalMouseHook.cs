using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 全局低级鼠标钩子:只提取一件事——双击落在桌面空白处(WH_MOUSE_LL,见"双击隐藏"共识行为)。
/// 判定标准:命中窗口的根窗口是 Progman / WorkerW;标题栏等自有窗口天然排除。
/// </summary>
public sealed class GlobalMouseHook : IDisposable
{
    private const uint WM_LBUTTONDBLCLK = 0x0203;

    private readonly NativeMethods.HOOKPROC _proc; // 实例字段持有,防 GC 回收回调
    private IntPtr _hook;
    private bool _disposed;

    /// <summary>双击发生在桌面空白处(屏幕坐标)。</summary>
    public event Action<int, int>? DesktopDoubleClicked;

    public GlobalMouseHook()
    {
        _proc = HookProc;
        _hook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_MOUSE_LL, _proc, NativeMethods.GetModuleHandleW(null), 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception("安装全局鼠标钩子失败,双击隐藏不可用。");
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (uint)wParam == WM_LBUTTONDBLCLK)
        {
            var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
            if (IsDesktopPoint(info.pt.X, info.pt.Y))
                DesktopDoubleClicked?.Invoke(info.pt.X, info.pt.Y);
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDesktopPoint(int x, int y)
    {
        var point = new NativeMethods.POINT { X = x, Y = y };
        IntPtr hwnd = NativeMethods.WindowFromPoint(point);
        if (hwnd == IntPtr.Zero)
            return false;

        IntPtr root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
        if (root == IntPtr.Zero)
            root = hwnd;

        var className = new System.Text.StringBuilder(16);
        _ = NativeMethods.GetClassName(root, className, className.Capacity);
        string cls = className.ToString();
        return cls is "Progman" or "WorkerW";
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_hook != IntPtr.Zero)
            _ = NativeMethods.UnhookWindowsHookEx(_hook);
    }
}
