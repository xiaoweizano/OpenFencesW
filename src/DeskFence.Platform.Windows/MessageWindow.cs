using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 隐藏的消息窗口:message-only,带主线程定时器。
/// 所有必须在创建线程上执行的 Win32 操作(如 DestroyWindow)都经由它的事件在主线程跑。
/// </summary>
public sealed class MessageWindow : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly NativeMethods.WNDPROC _wndProc; // 静态生命周期由实例字段持有,防 GC
    private bool _disposed;

    /// <summary>窗口收到的每条消息(非定时器)。在创建线程上触发。</summary>
    public event Action<uint, IntPtr, IntPtr>? MessageReceived;

    /// <summary>定时器心跳(携带定时器 id)。在创建线程上触发。</summary>
    public event Action<long>? TimerTick;

    /// <summary>自定义消息(WM_APP,携带 id)。在创建线程上触发——钩子等输入回调只应投递消息,重活在这里做。</summary>
    public event Action<long>? CustomPosted;

    /// <summary>全局热键按下(携带注册 id)。在创建线程上触发。</summary>
    public event Action<int>? HotKeyPressed;

    /// <summary>注册全局热键(失败返回 false:组合被其他程序占用)。</summary>
    public bool RegisterHotKey(int id, uint modifiers, uint virtualKey) =>
        NativeMethods.RegisterHotKey(_hwnd, id, modifiers, virtualKey);

    public MessageWindow()
    {
        string className = $"DeskFenceMsg-{Guid.NewGuid():N}";
        _wndProc = WndProc;

        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = className,
        };
        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception("注册消息窗口类失败。");

        // parent = HWND_MESSAGE(-3):message-only 窗口,永不可见
        _hwnd = NativeMethods.CreateWindowExW(0, className, null, 0,
            0, 0, 0, 0, (IntPtr)(-3), IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception("创建消息窗口失败。");
    }

    /// <summary>在主线程消息循环上启动周期定时器。</summary>
    public void StartTimer(long id, uint intervalMs) =>
        _ = NativeMethods.SetTimer(_hwnd, (IntPtr)id, intervalMs, IntPtr.Zero);

    public void StopTimer(long id) =>
        _ = NativeMethods.KillTimer(_hwnd, (IntPtr)id);

    /// <summary>向消息窗口投递 WM_APP(id 随 wParam 回来),把钩子回调里的重活转移到主循环。</summary>
    public void PostCustom(long id) =>
        _ = NativeMethods.PostMessageW(_hwnd, NativeMethods.WM_APP, (IntPtr)id, IntPtr.Zero);

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_TIMER)
            TimerTick?.Invoke((long)wParam);
        else if (msg == NativeMethods.WM_APP)
            CustomPosted?.Invoke((long)wParam);
        else if (msg == NativeMethods.WM_HOTKEY)
            HotKeyPressed?.Invoke((int)wParam);
        else
            MessageReceived?.Invoke(msg, wParam, lParam);

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _ = NativeMethods.DestroyWindow(_hwnd);
    }
}
