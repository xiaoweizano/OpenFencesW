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
        const uint style = NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE;

        IntPtr hwnd = NativeMethods.CreateWindowExW(exStyle, ClassName, null, style,
            0, 0, width, height, parent, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new Win32Exception("创建背景夹层窗口失败。");

        return new BackdropWindow(hwnd, width, height);
    }

    /// <summary>重绘全部 Fence 背景框。</summary>
    public void Render(IReadOnlyList<Fence> fences)
    {
        _fences = fences;
        Draw();
    }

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

    private void Draw()
    {
        using var bitmap = new Bitmap(_width, _height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            foreach (Fence fence in _fences)
                DrawOne(g, fence);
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

                    var dstPosition = new NativeMethods.POINT();
                    var size = new NativeMethods.SIZE { CX = _width, CY = _height };
                    var srcPosition = new NativeMethods.POINT();
                    var blend = new NativeMethods.BLENDFUNCTION
                    {
                        BlendOp = NativeMethods.AC_SRC_OVER,
                        SourceConstantAlpha = 255,
                        AlphaFormat = NativeMethods.AC_SRC_ALPHA,
                    };

                    if (!NativeMethods.UpdateLayeredWindow(_hwnd, hdcScreen, ref dstPosition, ref size,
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

    private static void DrawOne(Graphics g, Fence fence)
    {
        var rect = new Rectangle(fence.Rect.X, fence.Rect.Y, fence.Rect.Width, fence.Rect.Height);
        using GraphicsPath path = CreateRoundedRect(rect, radius: 10);

        // 现代感降级版亚克力:深色半透明 + 细高光边框。真正的模糊效果留待后续打磨。
        using var fill = new SolidBrush(Color.FromArgb(115, 18, 18, 22));
        g.FillPath(fill, path);

        using var border = new Pen(Color.FromArgb(80, 255, 255, 255));
        g.DrawPath(border, path);

        using var titleFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
        g.DrawString(fence.Name, titleFont, Brushes.White, rect.X + 10, rect.Y + 5);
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
