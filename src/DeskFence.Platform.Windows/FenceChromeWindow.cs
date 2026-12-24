using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// Fence 热点窗口:覆盖整个栅栏矩形,但只有"标题条 + 边缘把手"携带不透明像素——
/// 其余区域 alpha=0,分层窗口自动鼠标穿透,不干扰图标交互。
/// 标题条按住拖动 = 移动;四边四角拖拽 = 缩放;右键 = 菜单。
/// </summary>
public sealed class FenceChromeWindow : IDisposable
{
    public const int TitleBarHeight = Packing.DefaultTitleBarHeight;
    public const int MinWidth = 160;
    public const int MinHeight = 100;

    private const int EdgeHitPx = 7;
    private const int CornerHitPx = 14;

    /// <summary>标题条右上角"⋯"菜单按钮宽度(右上角缩放让位给它,顶边热带仍可缩放)。</summary>
    private const int MenuButtonPx = 24;

    /// <summary>标题条右侧溢出徽标宽度("+N")。</summary>
    private const int BadgeWidthPx = 44;

    private enum DragMode
    {
        None, Move, N, S, E, W, NE, SE, SW, NW, MenuButton, Badge,
    }

    /// <summary>拖动/缩放回调节流间隔,避免全屏背景重绘追不上鼠标消息频率。</summary>
    private static readonly TimeSpan FeedbackThrottle = TimeSpan.FromMilliseconds(30);

    private readonly Fence _fence;
    private readonly IntPtr _hwnd;
    private readonly NativeMethods.WNDPROC _wndProc;
    private int _width;
    private int _height;
    private bool _disposed;

    private DragMode _mode = DragMode.None;
    private DragMode _hoverZone = DragMode.None;
    private DragMode _lastHoverZone = DragMode.None;
    private NativeMethods.POINT _dragStartScreen;
    private long _lastFeedbackTicks;

    /// <summary>拖动/缩放前的 Fence 矩形,用于重叠回弹。</summary>
    public Rect DragStartRect { get; private set; }

    public Fence FenceRef => _fence;
    public bool IsDragging => _mode != DragMode.None;
    public IntPtr WindowHandle => _hwnd;

    /// <summary>主题;变更后立即重绘。</summary>
    public AppTheme Theme
    {
        get => _theme;
        set
        {
            if (_theme != value)
            {
                _theme = value;
                Draw();
            }
        }
    }

    private AppTheme _theme = AppTheme.System;

    /// <summary>拖动中(累计像素增量,相对拖动起点)。节流后触发。</summary>
    public event Action<FenceChromeWindow, int, int>? Moving;

    /// <summary>缩放中(候选矩形)。节流后触发。</summary>
    public event Action<FenceChromeWindow, Rect>? Resizing;

    /// <summary>拖动结束(鼠标松开)。</summary>
    public event Action<FenceChromeWindow>? MoveCompleted;

    /// <summary>缩放结束(鼠标松开)。</summary>
    public event Action<FenceChromeWindow>? ResizeCompleted;

    /// <summary>用户在菜单里确认重命名,携带新名称。</summary>
    public event Action<FenceChromeWindow, string>? Renamed;

    /// <summary>用户请求切换排序方式(按名称 / 按进入顺序)。</summary>
    public event Action<FenceChromeWindow>? SortModeToggled;

    public event Action<FenceChromeWindow>? DeleteRequested;

    /// <summary>用户通过菜单更改了栅栏色调(null=默认)。</summary>
    public event Action<FenceChromeWindow, string?>? TintChanged;

    /// <summary>弹出重命名对话框(定位在栅栏标题条下方;焦点可靠)。</summary>
    public void BeginRename()
    {
        string? newName = NamePromptDialog.Show("重命名栅栏", _fence.Name, _theme,
            new DeskFence.Core.Point(_fence.Rect.X, _fence.Rect.Y + TitleBarHeight + 4));
        if (!string.IsNullOrWhiteSpace(newName) && newName != _fence.Name)
        {
            _fence.Name = newName;
            Draw();
            Renamed?.Invoke(this, newName);
        }
    }

    public FenceChromeWindow(Fence fence, AppTheme theme)
    {
        _fence = fence;
        _theme = theme;
        _width = fence.Rect.Width;
        _height = fence.Rect.Height;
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
            fence.Rect.X, fence.Rect.Y, _width, _height,
            IntPtr.Zero, IntPtr.Zero, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new Win32Exception("创建栅栏热点窗口失败。");
        _hwnd = hwnd;

        Draw();
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNA);
    }

    /// <summary>同步热点窗口位置与尺寸到 Fence 新矩形,并按需重绘。</summary>
    public void MoveTo(Rect rect)
    {
        bool sizeChanged = rect.Width != _width || rect.Height != _height;
        _width = rect.Width;
        _height = rect.Height;
        _ = NativeMethods.SetWindowPos(_hwnd, IntPtr.Zero, rect.X, rect.Y, rect.Width, rect.Height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        if (sizeChanged)
            Draw();
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_LBUTTONDOWN:
                var hit = ZoneAt(ClientCoordinates(lParam));
                if (hit == DragMode.MenuButton)
                {
                    ShowMenu();
                    break;
                }
                if (hit == DragMode.Badge)
                    break; // 徽标仅展示,不响应点击
                BeginInteraction(hit);
                break;

            case NativeMethods.WM_MOUSEMOVE:
                UpdateHoverZone();
                if (_mode != DragMode.None)
                    ContinueInteraction();
                else if (_hoverZone != _lastHoverZone)
                {
                    // 悬停区切换时重绘,给出反馈(按钮高亮/边缘条)
                    _lastHoverZone = _hoverZone;
                    Draw();
                }
                break;

            case NativeMethods.WM_LBUTTONUP when _mode != DragMode.None:
                EndInteraction();
                break;

            case NativeMethods.WM_RBUTTONUP:
                ShowMenu();
                break;

            case NativeMethods.WM_CTLCOLOREDIT: // 内联编辑框配色
            {
                var palette = ThemeHelper.GetPalette(Theme);
                uint textColor = ColorRef(palette.TitleText);
                uint backColor = ColorRef(palette.WindowBack);
                _ = NativeMethods.SetTextColor(wParam, textColor);
                _ = NativeMethods.SetBkColor(wParam, backColor);
                _ = NativeMethods.SetBkMode(wParam, 1 /* TRANSPARENT */);
                if (_editBrush == IntPtr.Zero || _editBrushColor != backColor)
                {
                    if (_editBrush != IntPtr.Zero)
                        _ = NativeMethods.DeleteObject(_editBrush);
                    _editBrush = NativeMethods.CreateSolidBrush(backColor);
                    _editBrushColor = backColor;
                }
                return _editBrush;
            }

            case 0x0020 /* WM_SETCURSOR */ when hWnd == wParam
                && ((long)lParam & 0xFFFF) == 1 /* HTCLIENT */:
                UpdateHoverZone();
                SetZoneCursor();
                return (IntPtr)1; // 已处理,跳过默认光标
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void BeginInteraction(DragMode zone)
    {
        if (zone == DragMode.None)
            return;

        _mode = zone;
        DragStartRect = _fence.Rect;
        _ = NativeMethods.GetCursorPos(out _dragStartScreen);
        _lastFeedbackTicks = 0;
        _ = NativeMethods.SetCapture(_hwnd);
    }

    private void ContinueInteraction()
    {
        _ = NativeMethods.GetCursorPos(out NativeMethods.POINT cursor);
        long ticks = Environment.TickCount64;
        if (ticks - _lastFeedbackTicks < FeedbackThrottle.TotalMilliseconds)
            return;
        _lastFeedbackTicks = ticks;

        if (_mode == DragMode.Move)
        {
            Moving?.Invoke(this, cursor.X - _dragStartScreen.X, cursor.Y - _dragStartScreen.Y);
        }
        else
        {
            Rect candidate = ResizedRect(DragStartRect, cursor);
            Resizing?.Invoke(this, candidate);
        }
    }

    private void EndInteraction()
    {
        DragMode mode = _mode;
        _mode = DragMode.None;
        _ = NativeMethods.ReleaseCapture(_hwnd);
        _hoverZone = DragMode.None;

        if (mode == DragMode.Move)
            MoveCompleted?.Invoke(this);
        else
            ResizeCompleted?.Invoke(this);
    }

    /// <summary>以拖动起点矩形为基准,按当前拖动模式与光标位置计算缩放候选矩形(带最小尺寸钳制)。</summary>
    private Rect ResizedRect(Rect start, NativeMethods.POINT cursor)
    {
        int dx = cursor.X - _dragStartScreen.X;
        int dy = cursor.Y - _dragStartScreen.Y;
        int left = start.X;
        int top = start.Y;
        int right = start.Right;
        int bottom = start.Bottom;

        if (_mode is DragMode.W or DragMode.NW or DragMode.SW)
            left = Math.Min(start.X + dx, start.Right - MinWidth);
        if (_mode is DragMode.E or DragMode.NE or DragMode.SE)
            right = Math.Max(start.Right + dx, start.X + MinWidth);
        if (_mode is DragMode.N or DragMode.NW or DragMode.NE)
            top = Math.Min(start.Y + dy, start.Bottom - MinHeight);
        if (_mode is DragMode.S or DragMode.SW or DragMode.SE)
            bottom = Math.Max(start.Bottom + dy, start.Y + MinHeight);

        return new Rect(left, top, right - left, bottom - top);
    }

    private DragMode ZoneAt(NativeMethods.POINT client)
    {
        int x = client.X;
        int y = client.Y;
        int w = _width;
        int h = _height;

        if (y < TitleBarHeight)
        {
            // "⋯"菜单按钮(右上角):编辑/重命名/排序/删除的显式入口
            if (x >= w - MenuButtonPx)
                return DragMode.MenuButton;
            // 溢出徽标区(+N):仅悬停显示解释,不响应点击
            if (_fence.OverflowCount > 0 && x >= w - MenuButtonPx - BadgeWidthPx)
                return DragMode.Badge;
            if (x < CornerHitPx)
                return DragMode.NW;
            return DragMode.Move; // 标题条主体 = 移动
        }

        // 顶边热带(标题条正下方):左右端为上角,中段为顶边缩放
        if (y < TitleBarHeight + EdgeHitPx)
        {
            if (x >= w - CornerHitPx)
                return DragMode.NE;
            if (x < CornerHitPx)
                return DragMode.NW;
            return DragMode.N;
        }

        if (y >= h - CornerHitPx)
        {
            if (x < CornerHitPx)
                return DragMode.SW;
            if (x >= w - CornerHitPx)
                return DragMode.SE;
            return DragMode.S;
        }

        if (y >= h - EdgeHitPx)
            return DragMode.S;
        if (x < EdgeHitPx)
            return DragMode.W;
        if (x >= w - EdgeHitPx)
            return DragMode.E;

        // 编辑态(Alt):整面成为可交互对象;常态:中部穿透
        return _editMode ? DragMode.Move : DragMode.None;
    }

    private void UpdateHoverZone()
    {
        // 非拖动时按当前光标位置更新悬停分区(供 WM_SETCURSOR 选光标)
        _ = NativeMethods.GetCursorPos(out NativeMethods.POINT cursor);
        var pt = cursor;
        _ = NativeMethods.ScreenToClient(_hwnd, ref pt);
        _hoverZone = _mode != DragMode.None ? _mode : ZoneAt(pt);
    }

    private void SetZoneCursor()
    {
        int idc = _hoverZone switch
        {
            DragMode.Move => NativeMethods.IDC_SIZEALL,
            DragMode.N or DragMode.S => NativeMethods.IDC_SIZENS,
            DragMode.E or DragMode.W => NativeMethods.IDC_SIZEWE,
            DragMode.NW or DragMode.SE => NativeMethods.IDC_SIZENWSE,
            DragMode.NE or DragMode.SW => NativeMethods.IDC_SIZENESW,
            DragMode.MenuButton => 32649 /* IDC_HAND */,
            _ => NativeMethods.IDC_ARROW,
        };
        _ = NativeMethods.SetCursor(NativeMethods.LoadCursorW(IntPtr.Zero, (IntPtr)idc));
    }

    /// <summary>溢出数变化后由 App 调用;徽标文本变化才重绘。</summary>
    public void UpdateOverflowBadge()
    {
        string text = _fence.OverflowCount > 0 ? $"+{_fence.OverflowCount}" : string.Empty;
        if (text != _lastBadgeText)
        {
            _lastBadgeText = text;
            Draw();
        }
    }

    /// <summary>外部修改了栅栏名(如创建后自动命名)时刷新标题条。</summary>
    public void RefreshTitle() => Draw();

    private string _lastBadgeText = string.Empty;

    // ---- 内联命名(标题条上的 EDIT 子窗口) ----
    private IntPtr _editHwnd;
    private NativeMethods.WNDPROC? _editProcDelegate;
    private IntPtr _oldEditProc;
    private IntPtr _editBrush;
    private uint _editBrushColor;

    // ---- Alt 编辑态:整面浮现为可编辑对象(评审 F1/F2 的"两者结合"方案) ----
    private bool _editMode;

    /// <summary>编辑态:玻璃面不再隐形——整面可交互(右键菜单/拖动),把手点亮。由 App 随 Alt 键切换。</summary>
    public bool EditMode
    {
        get => _editMode;
        set
        {
            if (_editMode == value)
                return;
            _editMode = value;
            Draw();
        }
    }

    /// <summary>进入内联命名:标题条原位出现输入框,Enter/失焦确认,Esc 取消。</summary>
    public void BeginInlineEdit()
    {
        if (_editHwnd != IntPtr.Zero)
            return;

        const uint wsChild = NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE;
        const uint wsBorder = 0x00800000;
        const uint esAutoHScroll = 0x0080;
        int editWidth = Math.Max(60, _width - MenuButtonPx - 24);
        _editHwnd = NativeMethods.CreateWindowExW(0, "EDIT", _fence.Name, wsChild | wsBorder | esAutoHScroll,
            12, 3, editWidth, 22, _hwnd, (IntPtr)1, NativeMethods.GetModuleHandleW(null), IntPtr.Zero);
        if (_editHwnd == IntPtr.Zero)
            return;

        IntPtr font = NativeMethods.GetStockObject(NativeMethods.DEFAULT_GUI_FONT);
        _ = NativeMethods.SendMessage(_editHwnd, NativeMethods.WM_SETFONT, font, (IntPtr)1);

        _editProcDelegate = EditProc;
        _oldEditProc = NativeMethods.SetWindowLongPtrW(_editHwnd, NativeMethods.GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_editProcDelegate));

        _ = NativeMethods.SendMessage(_editHwnd, NativeMethods.EM_SETSEL, IntPtr.Zero, (IntPtr)(-1));
        _ = NativeMethods.SetForegroundWindow(_hwnd);
        _ = NativeMethods.SetFocus(_editHwnd);
    }

    private IntPtr EditProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_KEYDOWN)
        {
            if ((long)wParam == NativeMethods.VK_RETURN)
            {
                CommitEdit();
                return IntPtr.Zero;
            }
            if ((long)wParam == NativeMethods.VK_ESCAPE)
            {
                CancelEdit();
                return IntPtr.Zero;
            }
        }
        else if (msg == 0x0008 /* WM_KILLFOCUS */)
        {
            CommitEdit();
            return IntPtr.Zero;
        }

        return NativeMethods.CallWindowProcW(_oldEditProc, hWnd, msg, wParam, lParam);
    }

    private void CommitEdit()
    {
        if (_editHwnd == IntPtr.Zero)
            return;

        var sb = new System.Text.StringBuilder(256);
        _ = NativeMethods.GetWindowTextW(_editHwnd, sb, sb.Capacity);
        string text = sb.ToString().Trim();
        DestroyEdit();

        if (!string.IsNullOrWhiteSpace(text) && text != _fence.Name)
        {
            _fence.Name = text;
            Draw();
            Renamed?.Invoke(this, text);
        }
    }

    private void ChangeTint(string? tint)
    {
        if (_fence.Tint == tint)
            return;
        _fence.Tint = tint;
        Draw();
        TintChanged?.Invoke(this, tint);
    }

    private void CancelEdit() => DestroyEdit();

    private void DestroyEdit()
    {
        if (_editHwnd == IntPtr.Zero)
            return;
        IntPtr hwnd = _editHwnd;
        _editHwnd = IntPtr.Zero;
        _ = NativeMethods.DestroyWindow(hwnd);
        _editProcDelegate = null;
        _oldEditProc = IntPtr.Zero;
    }

    private static uint ColorRef(Color c) => (uint)(c.R | (c.G << 8) | (c.B << 16));

    private static NativeMethods.POINT ClientCoordinates(IntPtr lParam) => new()
    {
        X = (short)((long)lParam & 0xFFFF),
        Y = (short)(((long)lParam >> 16) & 0xFFFF),
    };

    private void ShowMenu()
    {
        // WinForms ContextMenuStrip 自带前台激活处理,且 Show 为非模态弹出——
        // 与 TrayIcon 同理,避免手写 TrackPopupMenu 的"弹出即消失"坑。
        using var menu = new System.Windows.Forms.ContextMenuStrip();
        _ = menu.Items.Add("重命名", null, (_, _) => BeginRename());
        var entryItem = new System.Windows.Forms.ToolStripMenuItem("按加入时间排序")
        {
            Checked = _fence.SortMode == FenceSortMode.EntryOrder,
        };
        entryItem.Click += (_, _) =>
        {
            if (_fence.SortMode != FenceSortMode.EntryOrder)
                SortModeToggled?.Invoke(this);
        };
        _ = menu.Items.Add(entryItem);

        var nameItem = new System.Windows.Forms.ToolStripMenuItem("按名称排序")
        {
            Checked = _fence.SortMode == FenceSortMode.Name,
        };
        nameItem.Click += (_, _) =>
        {
            if (_fence.SortMode != FenceSortMode.Name)
                SortModeToggled?.Invoke(this);
        };
        _ = menu.Items.Add(nameItem);

        // 栅栏颜色子菜单:默认 + 6 色调(勾选当前)
        var colorMenu = new System.Windows.Forms.ToolStripMenuItem("栅栏颜色");
        var defaultColor = new System.Windows.Forms.ToolStripMenuItem("默认")
        {
            Checked = _fence.Tint is null,
        };
        defaultColor.Click += (_, _) => ChangeTint(null);
        _ = colorMenu.DropDownItems.Add(defaultColor);
        foreach ((string key, string label, _) in ThemeHelper.Tints)
        {
            var tintItem = new System.Windows.Forms.ToolStripMenuItem(label)
            {
                Checked = _fence.Tint == key,
            };
            string capturedKey = key;
            tintItem.Click += (_, _) => ChangeTint(capturedKey);
            _ = colorMenu.DropDownItems.Add(tintItem);
        }

        _ = menu.Items.Add(colorMenu);

        _ = menu.Items.Add("删除", null, (_, _) => DeleteRequested?.Invoke(this));

        NativeMethods.GetCursorPos(out NativeMethods.POINT pos);
        menu.Show(new System.Drawing.Point(pos.X, pos.Y));
    }

    private void Draw()
    {
        using var bitmap = new Bitmap(_width, _height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var palette = ThemeHelper.GetPalette(Theme, _fence.Tint);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // 编辑态(Alt):整面浮现为可编辑对象,不再是穿透区
            if (_editMode)
            {
                using var fullPath = CreateRoundedRect(new Rectangle(0, 0, _width, _height), radius: 14);
                using var fullFill = new SolidBrush(palette.EditModeFill);
                g.FillPath(fullFill, fullPath);
            }

            // 标题条(顶部圆角):壁纸取样模糊打底(与栅栏同材质,评审 F13)+ 遮罩 + 顶部白高光渐变
            var titleRect = new Rectangle(0, 0, _width, TitleBarHeight);
            using (var titlePath = TopRoundedRect(titleRect, radius: 14))
            {
                var sample = WallpaperSample.Get(
                    NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN),
                    NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN));
                g.SetClip(titlePath);
                g.DrawImage(sample, titleRect, _fence.Rect.X, _fence.Rect.Y, _width, TitleBarHeight, System.Drawing.GraphicsUnit.Pixel);
                g.ResetClip();

                using var titleFill = new SolidBrush(palette.TitleBarFill);
                g.FillPath(titleFill, titlePath);
            }

            // 上缘内高光:顶部 20px 白色渐变(玻璃厚度感)
            using (var gloss = new LinearGradientBrush(
                new Rectangle(0, 0, _width, 20),
                Color.FromArgb(45, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                LinearGradientMode.Vertical))
            using (var glossClip = TopRoundedRect(titleRect, radius: 14))
            {
                var old = g.Clip;
                g.SetClip(glossClip);
                g.FillRectangle(gloss, 0, 0, _width, 20);
                g.Clip = old;
            }

            // 顶边夜蓝边光(与 backdrop 四边 rim 呼应;避开两端圆角弧区)
            using (var rim = new Pen(palette.FenceBorder, 2f))
            {
                g.DrawLine(rim, 12, 1, _width - 12, 1);
            }

            g.DrawLine(
                new Pen(palette.TitleBarBorder, 1f),
                6, TitleBarHeight - 1, _width - 6, TitleBarHeight - 1);

            using (var titleFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
            using (var textBrush = new SolidBrush(palette.TitleText))
            using (var accentBrush = new SolidBrush(palette.Accent))
            {
                g.DrawString(_fence.Name, titleFont, textBrush, 12, 4);

                            // 热区底色:分层窗口按像素 alpha 命中鼠标,交互区必须画非零 alpha 的底
            // (alpha≈3 肉眼不可见),否则"看得到画的东西之外全穿透"导致按钮点不中。
            using (var hot = new SolidBrush(Color.FromArgb(3, 255, 255, 255)))
            {
                g.FillRectangle(hot, 0, TitleBarHeight, EdgeHitPx, _height - TitleBarHeight - EdgeHitPx);              // 左
                g.FillRectangle(hot, _width - EdgeHitPx, TitleBarHeight + EdgeHitPx, EdgeHitPx, _height - TitleBarHeight - EdgeHitPx * 2); // 右
                g.FillRectangle(hot, EdgeHitPx, _height - EdgeHitPx, _width - EdgeHitPx * 2, EdgeHitPx);               // 下
                g.FillRectangle(hot, EdgeHitPx, TitleBarHeight, _width - EdgeHitPx * 2, EdgeHitPx);                    // 顶(标题条正下方)
                g.FillRectangle(hot, 0, _height - CornerHitPx, CornerHitPx, CornerHitPx);                              // 左下角
                g.FillRectangle(hot, _width - CornerHitPx, _height - CornerHitPx, CornerHitPx, CornerHitPx);           // 右下角
            }

            // 悬停高亮:鼠标当前所在交互区给出反馈(浅色主题用深色调、深色主题用白色调)
            using (var hover = new SolidBrush(palette.HoverColor))
            {
                switch (_hoverZone)
                {
                    case DragMode.MenuButton:
                        g.FillRectangle(hover, _width - MenuButtonPx, 0, MenuButtonPx, TitleBarHeight);
                        break;
                    case DragMode.Badge:
                        g.FillRectangle(hover, _width - MenuButtonPx - BadgeWidthPx, 0, BadgeWidthPx, TitleBarHeight);
                        break;
                    case DragMode.Move:
                        g.FillRectangle(hover, 0, 0, _width - MenuButtonPx, TitleBarHeight);
                        break;
                    case DragMode.N:
                        g.FillRectangle(hover, EdgeHitPx, TitleBarHeight, _width - EdgeHitPx * 2, EdgeHitPx);
                        break;
                    case DragMode.S:
                        g.FillRectangle(hover, EdgeHitPx, _height - EdgeHitPx, _width - EdgeHitPx * 2, EdgeHitPx);
                        break;
                    case DragMode.E:
                        g.FillRectangle(hover, _width - EdgeHitPx, TitleBarHeight + EdgeHitPx, EdgeHitPx, _height - TitleBarHeight - EdgeHitPx * 2);
                        break;
                    case DragMode.W:
                        g.FillRectangle(hover, 0, TitleBarHeight, EdgeHitPx, _height - TitleBarHeight - EdgeHitPx * 2);
                        break;
                }
            }

            // "⋯"菜单按钮(右上角,三圆点):栅栏编辑/重命名/排序/删除的显式入口
                int buttonX = _width - MenuButtonPx;
                using (var dot = new SolidBrush(palette.TitleText))
                {
                    for (int i = 0; i < 3; i++)
                        g.FillEllipse(dot, buttonX + 8 + i * 7, TitleBarHeight / 2 - 2, 4, 4);
                }

                // 溢出徽标:+N(容量装不下的成员数,夜蓝提示该扩栅栏或整理了)
                if (_fence.OverflowCount > 0)
                {
                    string badge = $"+{_fence.OverflowCount}";
                    var size = g.MeasureString(badge, titleFont);
                    g.DrawString(badge, titleFont, accentBrush, buttonX - size.Width - 8, 4);
                }
            }

            // 悬停提示(评审 F15):解释当前悬停区域的用途(⋯/+N/移动区/缩放区)
            string? tip = _editHwnd == IntPtr.Zero ? _hoverZone switch
            {
                DragMode.MenuButton => "点击打开菜单:重命名 / 排序 / 删除",
                DragMode.Badge => $"{_fence.OverflowCount} 个图标放不下,已移到栅栏外",
                DragMode.Move => "按住拖动移动栅栏 · 右键打开菜单",
                DragMode.N or DragMode.S or DragMode.E or DragMode.W
                    or DragMode.NW or DragMode.NE or DragMode.SW or DragMode.SE => "拖动调整大小",
                _ => null,
            } : null;
            if (tip is not null)
            {
                using var tipFont = new Font("Microsoft YaHei UI", 8.5f);
                using var tipBrush = new SolidBrush(palette.TitleText);
                using var tipBg = new SolidBrush(Color.FromArgb(215, palette.WindowBack));
                var tipSize = g.MeasureString(tip, tipFont);
                var tipRect = new Rectangle(10, TitleBarHeight + 5, (int)tipSize.Width + 14, (int)tipSize.Height + 6);
                using var tipPath = CreateRoundedRect(tipRect, 6);
                g.FillPath(tipBg, tipPath);
                g.DrawString(tip, tipFont, tipBrush, tipRect.X + 7, tipRect.Y + 3);
            }

            // 空态引导(评审 F8):按可用宽度自适应文案,小栅栏不溢出
            if (_fence.MemberCount == 0 && !_editMode && tip is null)
            {
                using var hintFont = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular);
                using var hintBrush = new SolidBrush(Color.FromArgb(150, palette.SecondaryText));
                string[] candidates = ["拖动图标到这里 · 右键标题条或点 ⋯ 可编辑", "拖动图标到这里", "拖图标进来"];
                string? hint = null;
                foreach (string candidate in candidates)
                {
                    if (g.MeasureString(candidate, hintFont).Width <= _width - 24)
                    {
                        hint = candidate;
                        break;
                    }
                }

                if (hint is not null)
                {
                    var hintSize = g.MeasureString(hint, hintFont);
                    g.DrawString(hint, hintFont, hintBrush,
                        (_width - hintSize.Width) / 2,
                        TitleBarHeight + (_height - TitleBarHeight - hintSize.Height) / 2);
                }
                else
                {
                    using var centered = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center,
                    };
                    g.DrawString("拖图标\n进来", hintFont, hintBrush,
                        new RectangleF(0, TitleBarHeight, _width, _height - TitleBarHeight), centered);
                }
            }

            // 边缘把手:四角 L 形角标 + 四边细线(强调色低透明度;其余区域保持 alpha=0 自动穿透)
            using var handle = new Pen(palette.EdgeHandle, 1.5f);
            const int arm = 9;
            g.DrawLine(handle, 1, _height - arm, 1, _height - 1);
            g.DrawLine(handle, 1, _height - 1, arm, _height - 1);
            g.DrawLine(handle, _width - 1, _height - arm, _width - 1, _height - 1);
            g.DrawLine(handle, _width - arm, _height - 1, _width - 1, _height - 1);
            g.DrawLine(handle, 1, TitleBarHeight, 1, TitleBarHeight + 8);
            g.DrawLine(handle, _width - 1, TitleBarHeight, _width - 1, TitleBarHeight + 8);
            g.DrawLine(handle, _width / 2 - 12, _height - 1, _width / 2 + 12, _height - 1);
        }

        Present(bitmap);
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
                        throw new Win32Exception("栅栏热点窗口 UpdateLayeredWindow 失败。");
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

    private static GraphicsPath TopRoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
        path.CloseFigure();
        return path;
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
        DestroyEdit();
        if (_editBrush != IntPtr.Zero)
        {
            _ = NativeMethods.DeleteObject(_editBrush);
            _editBrush = IntPtr.Zero;
        }
        _ = NativeMethods.DestroyWindow(_hwnd);
    }
}
