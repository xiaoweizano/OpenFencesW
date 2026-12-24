using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 全局低级鼠标钩子(WH_MOUSE_LL,不拦截只观察):
/// ① 双击落在桌面空白处(双击隐藏);② 左键按下/移动/抬起序列(拖动建栅栏)。
/// 桌面判定:命中窗口的根窗口是 Progman / WorkerW;标题条等自有窗口天然排除。
/// </summary>
public sealed class GlobalMouseHook : IDisposable
{
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_MOUSEMOVE = 0x0200;

    private readonly NativeMethods.HOOKPROC _proc; // 实例字段持有,防 GC 回收回调
    private IntPtr _hook;
    private bool _disposed;
    private bool _leftDownOnDesktop;

    /// <summary>双击发生在桌面空白处(屏幕坐标)。</summary>
    public event Action<int, int>? DesktopDoubleClicked;

    /// <summary>左键按下且起点在桌面空白(屏幕坐标)。</summary>
    public event Action<int, int>? LeftButtonDown;

    /// <summary>左键按下期间移动(仅"按下起点在桌面空白"时转发)。</summary>
    public event Action<int, int>? LeftButtonMove;

    /// <summary>左键抬起(仅"按下起点在桌面空白"的序列转发,位置可为任意)。</summary>
    public event Action<int, int>? LeftButtonUp;

    public GlobalMouseHook()
    {
        _proc = HookProc;
        _hook = NativeMethods.SetWindowsHookExW(NativeMethods.WH_MOUSE_LL, _proc, NativeMethods.GetModuleHandleW(null), 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception("安装全局鼠标钩子失败,双击隐藏不可用。");
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            uint msg = (uint)wParam;
            if (msg is WM_LBUTTONDOWN or WM_LBUTTONUP or WM_LBUTTONDBLCLK or WM_MOUSEMOVE)
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                switch (msg)
                {
                    case WM_LBUTTONDOWN:
                        _leftDownOnDesktop = IsDesktopPoint(info.pt.X, info.pt.Y);
                        if (_leftDownOnDesktop)
                            LeftButtonDown?.Invoke(info.pt.X, info.pt.Y);
                        break;
                    case WM_MOUSEMOVE:
                        if (_leftDownOnDesktop)
                            LeftButtonMove?.Invoke(info.pt.X, info.pt.Y);
                        break;
                    case WM_LBUTTONUP:
                        if (_leftDownOnDesktop)
                        {
                            _leftDownOnDesktop = false;
                            LeftButtonUp?.Invoke(info.pt.X, info.pt.Y);
                        }
                        break;
                    case WM_LBUTTONDBLCLK:
                        if (IsDesktopPoint(info.pt.X, info.pt.Y))
                            DesktopDoubleClicked?.Invoke(info.pt.X, info.pt.Y);
                        break;
                }
            }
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
