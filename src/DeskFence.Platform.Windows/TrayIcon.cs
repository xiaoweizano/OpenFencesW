using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskFence.Platform.Windows;

/// <summary>系统托盘图标:右键菜单 = 新建栅栏 / 暂停·恢复 / 退出。</summary>
public sealed class TrayIcon : IDisposable
{
    private const uint CallbackId = 0x8001; // WM_APP + 1

    private readonly IntPtr _hwnd;
    private readonly NativeMethods.WNDPROC _wndProc;
    private bool _disposed;

    public event Action? NewFenceRequested;
    public event Action? PauseToggled;
    public event Action? ExitRequested;

    /// <summary>暂停状态;菜单文本随之切换为"恢复"。</summary>
    public bool Paused { get; set; }

    public TrayIcon()
    {
        string className = $"DeskFenceTray-{Guid.NewGuid():N}";
        _wndProc = WndProc;

        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = className,
        };
        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception("注册托盘窗口类失败。");

        _hwnd = NativeMethods.CreateWindowExW(0, className, null, 0,
            0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception("创建托盘消息窗口失败。");

        var data = new NativeMethods.NOTIFYICONDATAW
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            uCallbackMessage = CallbackId,
            hIcon = NativeMethods.LoadIconW(IntPtr.Zero, (IntPtr)32512), // IDI_APPLICATION
            szTip = "DeskFence",
        };
        if (!NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data))
            throw new Win32Exception("添加托盘图标失败。");
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == CallbackId && (uint)lParam == NativeMethods.WM_RBUTTONUP)
            ShowMenu();

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        IntPtr menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
            return;

        _ = NativeMethods.AppendMenuW(menu, 0, (IntPtr)1, "新建栅栏");
        _ = NativeMethods.AppendMenuW(menu, 0, (IntPtr)2, Paused ? "恢复" : "暂停");
        _ = NativeMethods.AppendMenuW(menu, 0, (IntPtr)3, "退出");

        // 先设前台再 TrackPopupMenu,否则菜单点不到就消失(经典托盘坑)
        _ = NativeMethods.SetForegroundWindow(_hwnd);
        NativeMethods.GetCursorPos(out NativeMethods.POINT pos);
        int cmd = NativeMethods.TrackPopupMenu(menu,
            NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_RIGHTBUTTON, pos.X, pos.Y, _hwnd, IntPtr.Zero);
        _ = NativeMethods.DestroyMenu(menu);

        switch (cmd)
        {
            case 1: NewFenceRequested?.Invoke(); break;
            case 2: PauseToggled?.Invoke(); break;
            case 3: ExitRequested?.Invoke(); break;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        var data = new NativeMethods.NOTIFYICONDATAW
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
        };
        _ = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
        _ = NativeMethods.DestroyWindow(_hwnd);
    }
}
