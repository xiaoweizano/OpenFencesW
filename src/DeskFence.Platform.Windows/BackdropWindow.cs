using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 壁纸夹层分层窗口:挂在 WorkerW 上(壁纸之上、图标之下,见 ADR 0001),
/// 用 GDI+ 把所有 Fence 背景框画进一张全屏位图。
/// WS_EX_TRANSPARENT 让整窗对鼠标完全穿透——栅栏只是视觉,绝不干扰桌面图标交互。
/// </summary>
public sealed class BackdropWindow : IDisposable
{
    private const string ClassName = "DeskFenceBackdrop";
    private static bool _classRegistered;

    /// <summary>静态字段持有委托,防止被 GC 回收后窗口过程失效。</summary>
    private static readonly NativeMethods.WNDPROC WndProc =
        (hWnd, msg, wParam, lParam) => NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);

    private readonly IntPtr _hwnd;
    private readonly int _width;
    private readonly int _height;
    private IReadOnlyList<Fence> _fences = [];
    private bool _disposed;

    private BackdropWindow(IntPtr hwnd, int width, int height)
    {
        _hwnd = hwnd;
        _width = width;
        _height = height;
    }

    /// <summary>分裂 Progman、把背景窗口挂进 WorkerW 夹层并显示(主屏尺寸)。</summary>
    public static BackdropWindow CreateAndShow()
    {
        DesktopShell.SplitProgman();
        IntPtr parent = DesktopShell.FindBackdropParentWorkerW();

        EnsureClassRegistered();

        int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN);

        const uint exStyle = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT
                           | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;

        // 先建顶层 WS_POPUP(不可见),再 SetParent 进 Explorer 的 WorkerW,最后改为 WS_CHILD——
        // 跨进程 parent 下直接创建 WS_CHILD 会失败(error 2),这是壁纸类应用的标准做法。
        IntPtr hwnd = NativeMethods.CreateWindowExW(exStyle, ClassName, null, NativeMethods.WS_POPUP,
            0, 0, width, height, IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new Win32Exception("创建背景窗口失败。");

        if (NativeMethods.SetParent(hwnd, parent) == IntPtr.Zero)
        {
            _ = NativeMethods.DestroyWindow(hwnd);
            throw new Win32Exception("把背景窗口挂入 WorkerW 夹层失败。");
        }

        _ = NativeMethods.SetWindowLongPtrW(hwnd, NativeMethods.GWL_STYLE,
            (IntPtr)(NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE));
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOWNA);

        return new BackdropWindow(hwnd, width, height);
    }

    /// <summary>重绘全部 Fence 背景框;selection 非空时叠加"拖动建栅栏"预览框。</summary>
    public void Render(IReadOnlyList<Fence> fences, Rect? selection = null)
    {
        _fences = fences;
        _selection = selection;
        Draw();
    }

    /// <summary>主题;变更后需重新 Render。</summary>
    public AppTheme Theme
    {
        get => _theme;
        set => _theme = value;
    }

    private AppTheme _theme = AppTheme.System;
    private Rect? _selection;

    /// <summary>在调用线程上运行标准消息循环,直到宿主退出。</summary>
    public static void RunMessageLoop()
    {
        while (NativeMethods.GetMessageW(out NativeMethods.MSG msg, IntPtr.Zero, 0, 0))
        {
            _ = NativeMethods.TranslateMessage(ref msg);
            _ = NativeMethods.DispatchMessageW(ref msg);
        }
    }

    public static void QuitMessageLoop() => NativeMethods.PostQuitMessage(0);

    private static void EnsureClassRegistered()
    {
        if (_classRegistered)
            return;

        var wndClass = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = System.Runtime.InteropServices.Marshal.GetFunctionPointerForDelegate(WndProc),
            hInstance = NativeMethods.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };

        if (NativeMethods.RegisterClassExW(ref wndClass) == 0)
            throw new Win32Exception("注册背景窗口类失败。");
        _classRegistered = true;
    }

    private Bitmap? _canvas;

    private void Draw()
    {
        if (_canvas is null || _canvas.Width != _width || _canvas.Height != _height)
        {
            _canvas?.Dispose();
            _canvas = new Bitmap(_width, _height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }

        var palette = ThemeHelper.GetPalette(Theme);
        using (var g = Graphics.FromImage(_canvas))
        {
            g.Clear(Color.FromArgb(0));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            foreach (Fence fence in _fences)
                DrawOne(g, fence, ThemeHelper.GetPalette(Theme, fence.Tint));

            // 拖动建栅栏的预览框
            if (_selection is Rect sel && sel.Width > 4 && sel.Height > 4)
            {
                var selRect = new Rectangle(sel.X, sel.Y, sel.Width, sel.Height);
                using var selPath = CreateRoundedRect(selRect, radius: 14);
                using var selFill = new SolidBrush(Color.FromArgb(40, palette.Accent));
                g.FillPath(selFill, selPath);
                using var selBorder = new Pen(palette.Accent, 2f);
                g.DrawPath(selBorder, selPath);
            }
        }

        Present(_canvas);
        _ = palette;
    }

    private void Present(Bitmap bitmap)
    {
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

                    var size = new NativeMethods.SIZE { CX = _width, CY = _height };
                    var srcPosition = new NativeMethods.POINT();
                    var blend = new NativeMethods.BLENDFUNCTION
                    {
                        BlendOp = NativeMethods.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = NativeMethods.AC_SRC_ALPHA,
                    };

                    if (!NativeMethods.UpdateLayeredWindow(_hwnd, hdcScreen, IntPtr.Zero, ref size,
                            hdcMem, ref srcPosition, 0, ref blend, NativeMethods.ULW_ALPHA))
                        throw new Win32Exception("UpdateLayeredWindow 失败。");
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

    private void DrawOne(Graphics g, Fence fence, ThemeHelper.Palette palette)
    {
        var rect = new Rectangle(fence.Rect.X, fence.Rect.Y, fence.Rect.Width, fence.Rect.Height);
        using GraphicsPath path = CreateRoundedRect(rect, radius: 14);

        // 墨玻璃:1:1 贴壁纸取样模糊层(圆角裁剪),再叠遮罩——玻璃真的透出壁纸
        g.SetClip(path);
        Bitmap sample = WallpaperSample.Get(_width, _height);
        g.DrawImage(sample, rect, rect.X, rect.Y, rect.Width, rect.Height, GraphicsUnit.Pixel);
        g.ResetClip();

        using var fill = new SolidBrush(palette.FenceFill);
        g.FillPath(fill, path);

        // 边光 + 上缘内高光
        using var rim = new Pen(palette.FenceBorder, 1.6f);
        g.DrawPath(rim, path);
        using var highlight = new Pen(palette.InnerHighlight, 1f);
        var inner = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
        using GraphicsPath innerPath = CreateRoundedRect(inner, radius: 13);
        g.DrawPath(highlight, innerPath);
        // 标题文字由 FenceChromeWindow 渲染,这里只画背景框,避免重影
    }

    private static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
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
