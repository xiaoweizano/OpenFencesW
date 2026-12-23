using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// Fence 标题栏交互条:浮在图标之上的顶层分层窗口,覆盖 Fence 顶部条带。
/// 承担所有 Fence 交互——按住拖动移动、右键菜单(重命名/删除)——背景框保持鼠标穿透不受影响。
/// </summary>
public sealed class FenceChromeWindow : IDisposable
{
    public const int TitleBarHeight = Packing.DefaultTitleBarHeight;

    private const int CmdRename = 1;
    private const int CmdDelete = 2;

    /// <summary>拖动节流:Moving 回调的最小间隔,避免全屏背景重绘追不上鼠标消息频率。</summary>
    private static readonly TimeSpan MovingThrottle = TimeSpan.FromMilliseconds(30);

    private readonly Fence _fence;
    private readonly IntPtr _hwnd;
    private readonly NativeMethods.WNDPROC _wndProc;
    private int _width;
    private bool _disposed;

    private bool _dragging;
    private NativeMethods.POINT _dragStartClient;
    private long _lastMovingInvokeTicks;

    /// <summary>拖动前的 Fence 矩形,用于重叠回弹。</summary>
    public Rect DragStartRect { get; private set; }

    public Fence FenceRef => _fence;
    public bool IsDragging => _dragging;

    /// <summary>拖动中(累计像素增量,相对拖动起点)。节流后触发。</summary>
    public event Action<FenceChromeWindow, int, int>? Moving;

    /// <summary>拖动结束(鼠标松开)。</summary>
    public event Action<FenceChromeWindow>? MoveCompleted;

    /// <summary>用户在菜单里确认重命名,携带新名称。</summary>
    public event Action<FenceChromeWindow, string>? Renamed;

    public event Action<FenceChromeWindow>? DeleteRequested;

    public FenceChromeWindow(Fence fence)
    {
        _fence = fence;
        _width = fence.Rect.Width;
        DragStartRect = fence.Rect;

        string className = $"DeskFenceChrome-{Guid.NewGuid():N}";
        _wndProc = WndProc;

        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = className,
        };
        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception("注册标题栏窗口类失败。");

        const uint exStyle = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
                           | NativeMethods.WS_EX_NOACTIVATE;
        IntPtr hwnd = NativeMethods.CreateWindowExW(exStyle, className, null, NativeMethods.WS_POPUP,
            fence.Rect.X, fence.Rect.Y, _width, TitleBarHeight,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new Win32Exception("创建标题栏窗口失败。");
        _hwnd = hwnd;

        Draw();
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNA);
    }

    /// <summary>同步标题栏位置与宽度到 Fence 新矩形,并按需重绘。</summary>
    public void MoveTo(Rect rect)
    {
        bool sizeChanged = rect.Width != _width;
        _width = rect.Width;
        _ = NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, rect.X, rect.Y, rect.Width, TitleBarHeight,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        if (sizeChanged)
            Draw();
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_LBUTTONDOWN:
                _dragging = true;
                DragStartRect = _fence.Rect;
                _dragStartClient = Coordinates(lParam);
                _lastMovingInvokeTicks = 0;
                _ = NativeMethods.SetCapture(_hwnd);
                break;

            case NativeMethods.WM_MOUSEMOVE when _dragging:
                var now = _dragStartClient;
                var pt = Coordinates(lParam);
                int dx = pt.X - now.X;
                int dy = pt.Y - now.Y;
                long ticks = Environment.TickCount64;
                if (ticks - _lastMovingInvokeTicks >= MovingThrottle.TotalMilliseconds)
                {
                    _lastMovingInvokeTicks = ticks;
                    Moving?.Invoke(this, dx, dy);
                }
                break;

            case NativeMethods.WM_LBUTTONUP when _dragging:
                _dragging = false;
                _ = NativeMethods.ReleaseCapture(_hwnd);
                MoveCompleted?.Invoke(this);
                break;

            case NativeMethods.WM_RBUTTONUP:
                ShowMenu();
                break;
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        IntPtr menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
            return;

        _ = NativeMethods.AppendMenuW(menu, 0, (IntPtr)CmdRename, "重命名");
        _ = NativeMethods.AppendMenuW(menu, 0, (IntPtr)CmdDelete, "删除");

        _ = NativeMethods.SetForegroundWindow(_hwnd);
        NativeMethods.GetCursorPos(out NativeMethods.POINT pos);
        int cmd = NativeMethods.TrackPopupMenu(menu,
            NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_RIGHTBUTTON, pos.X, pos.Y, _hwnd, IntPtr.Zero);
        _ = NativeMethods.DestroyMenu(menu);

        switch (cmd)
        {
            case CmdRename:
                string? newName = PromptWindow.Show("重命名栅栏", _fence.Name);
                if (!string.IsNullOrWhiteSpace(newName) && newName != _fence.Name)
                {
                    _fence.Name = newName;
                    Draw();
                    Renamed?.Invoke(this, newName);
                }
                break;
            case CmdDelete:
                DeleteRequested?.Invoke(this);
                break;
        }
    }

    private static NativeMethods.POINT Coordinates(IntPtr lParam) => new()
    {
        X = (short)((long)lParam & 0xFFFF),
        Y = (short)(((long)lParam >> 16) & 0xFFFF),
    };

    private void Draw()
    {
        using var bitmap = new Bitmap(_width, TitleBarHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using var path = CreateTopRoundedRect(new Rectangle(0, 0, _width, TitleBarHeight), radius: 10);
            using var fill = new SolidBrush(Color.FromArgb(160, 24, 24, 30));
            g.FillPath(fill, path);

            using var font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            g.DrawString(_fence.Name, font, Brushes.White, 10, 4);
        }

        IntPtr hdcScreen = NativeMethods.GetDC(IntPtr.Zero);
        try
        {
            IntPtr hdcMem = NativeMethods.CreateCompatibleDC(hdcScreen);
            try
            {
                IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                try
                {
                    _ = NativeMethods.SelectObject(hdcMem, hBitmap);

                    var size = new NativeMethods.SIZE { CX = _width, CY = TitleBarHeight };
                    var srcPosition = new NativeMethods.POINT();
                    var blend = new NativeMethods.BLENDFUNCTION
                    {
                        BlendOp = NativeMethods.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = NativeMethods.AC_SRC_ALPHA,
                    };

                    if (!NativeMethods.UpdateLayeredWindow(_hwnd, hdcScreen, IntPtr.Zero, ref size,
                            hdcMem, ref srcPosition, 0, ref blend, NativeMethods.ULW_ALPHA))
                        throw new Win32Exception("标题栏 UpdateLayeredWindow 失败。");
                }
                finally
                {
                    _ = NativeMethods.DeleteObject(hBitmap);
                }
            }
            finally
            {
                _ = NativeMethods.DeleteDC(hdcMem);
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }

    private static GraphicsPath CreateTopRoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _ = NativeMethods.DestroyWindow(_hwnd);
    }
}
