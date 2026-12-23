using System.ComponentModel;
using System.Runtime.InteropServices;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>原生单行输入对话框(重命名用)。返回 null 表示取消。</summary>
public sealed class PromptWindow : IDisposable
{
    private const int IdOk = 1;
    private const int IdCancel = NativeMethods.IDCANCEL;

    private const uint ES_AUTOHSCROLL = 0x80;
    private const uint WS_BORDER = 0x800000;
    private const uint BS_DEFPUSHBUTTON = 0x0001;
    private const uint BS_PUSHBUTTON = 0x0000;

    private readonly IntPtr _hwnd;
    private readonly IntPtr _edit;
    private readonly NativeMethods.WNDPROC _wndProc;
    private string? _result;
    private bool _closed;
    private bool _disposed;

    private PromptWindow(string title, string initialValue)
    {
        string className = $"DeskFencePrompt-{Guid.NewGuid():N}";
        _wndProc = WndProc;

        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = className,
        };
        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception("注册输入窗口类失败。");

        _hwnd = NativeMethods.CreateWindowExW(NativeMethods.WS_EX_TOOLWINDOW, className, title,
            NativeMethods.WS_POPUP | NativeMethods.WS_VISIBLE, 0, 0, 260, 110,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new Win32Exception("创建输入窗口失败。");

        IntPtr hInstance = NativeMethods.GetModuleHandleW(null);
        _edit = NativeMethods.CreateWindowExW(ES_AUTOHSCROLL, "EDIT", initialValue,
            NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | WS_BORDER,
            10, 12, 240, 24, _hwnd, (IntPtr)10, hInstance, IntPtr.Zero);
        IntPtr okButton = NativeMethods.CreateWindowExW(0, "BUTTON", "确定",
            NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | BS_DEFPUSHBUTTON,
            65, 55, 60, 26, _hwnd, (IntPtr)IdOk, hInstance, IntPtr.Zero);
        IntPtr cancelButton = NativeMethods.CreateWindowExW(0, "BUTTON", "取消",
            NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | BS_PUSHBUTTON,
            135, 55, 60, 26, _hwnd, (IntPtr)IdCancel, hInstance, IntPtr.Zero);

        IntPtr font = NativeMethods.GetStockObject(NativeMethods.DEFAULT_GUI_FONT);
        _ = NativeMethods.SendMessage(_edit, NativeMethods.WM_SETFONT, font, (IntPtr)1);
        _ = NativeMethods.SendMessage(okButton, NativeMethods.WM_SETFONT, font, (IntPtr)1);
        _ = NativeMethods.SendMessage(cancelButton, NativeMethods.WM_SETFONT, font, (IntPtr)1);
    }

    /// <summary>居中弹出并阻塞到用户确定/取消。确定返回输入文本,取消返回 null。</summary>
    public static string? Show(string title, string initialValue)
    {
        using var prompt = new PromptWindow(title, initialValue);

        // 屏幕中央
        Size screen = DesktopShell.GetPrimaryScreenSize();
        _ = NativeMethods.SetWindowPos(prompt._hwnd, IntPtr.Zero,
            (screen.Width - 260) / 2, (screen.Height - 110) / 2, 0, 0,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        NativeMethods.ShowWindow(prompt._hwnd, NativeMethods.SW_SHOWNA);

        while (!prompt._closed)
        {
            // Peek 循环而非 GetMessage:不与主循环的退出机制(PostQuitMessage)耦合,
            // 关闭输入框永远不会误吞或误发线程退出标志
            if (!NativeMethods.PeekMessageW(out NativeMethods.MSG msg, IntPtr.Zero, 0, 0, NativeMethods.PM_REMOVE))
            {
                _ = NativeMethods.WaitMessage();
                continue;
            }

            if (msg.message == NativeMethods.WM_QUIT)
                break;

            _ = NativeMethods.TranslateMessage(ref msg);
            _ = NativeMethods.DispatchMessageW(ref msg);
        }

        return prompt._result;
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_COMMAND:
                int id = (int)((uint)(long)wParam & 0xFFFF);
                if (id == IdOk)
                {
                    var buffer = new System.Text.StringBuilder(256);
                    _ = NativeMethods.GetWindowTextW(_edit, buffer, buffer.Capacity);
                    _result = buffer.ToString();
                    _closed = true;
                }
                else if (id == IdCancel)
                {
                    _result = null;
                    _closed = true;
                }
                break;

            case NativeMethods.WM_CLOSE:
                _result = null;
                _closed = true;
                break;
        }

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
