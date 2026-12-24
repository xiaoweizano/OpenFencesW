using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskFence.Platform.Windows;

/// <summary>自绘圆角按钮(墨玻璃设置窗用;Surface=所在卡片底色)。</summary>
public sealed class RoundedButton : Button
{
    public Color Surface { get; set; }
    public Color Face { get; set; }
    public Color FaceHover { get; set; }
    public Color Border { get; set; }
    public Color Fore { get; set; }

    private bool _hover;

    public RoundedButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => { _hover = true; Invalidate(); };
        MouseLeave += (_, _) => { _hover = false; Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using GraphicsPath path = Controls2.RoundedRect(rect, 8);
        using (var fill = new SolidBrush(_hover && Enabled ? FaceHover : Face))
            g.FillPath(fill, path);
        using (var pen = new Pen(Border, 1f))
            g.DrawPath(pen, path);

        Color fore = Enabled ? Fore : Color.FromArgb(110, Fore);
        TextRenderer.DrawText(g, Text, Font, rect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>自绘开关(圆角滑槽 + 圆钮)。沿用 CheckBox 的 Checked 语义。</summary>
public sealed class ToggleSwitch : CheckBox
{
    public Color Surface { get; set; }
    public Color TrackOn { get; set; }
    public Color TrackOff { get; set; }
    public Color Knob { get; set; } = Color.White;

    public ToggleSwitch()
    {
        AutoSize = false;
        Size = new Size(42, 22);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        CheckedChanged += (_, _) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var track = new Rectangle(0, 3, 42, 16);
        using (GraphicsPath path = Controls2.RoundedRect(track, 8))
        using (var fill = new SolidBrush(Checked ? TrackOn : TrackOff))
            g.FillPath(fill, path);

        int knobX = Checked ? 42 - 2 - 14 : 2;
        using var knob = new SolidBrush(Knob);
        g.FillEllipse(knob, knobX, 4, 14, 14);
    }
}

/// <summary>自绘分段选择器(主题三选一:跟随系统/浅色/深色)。</summary>
public sealed class SegmentedControl : Control
{
    public string[] Items { get; set; } = [];
    public int SelectedIndex { get; set; }
    public event Action? SelectedChanged;

    public Color Surface { get; set; }
    public Color Track { get; set; }
    public Color Accent { get; set; }
    public Color SelectedText { get; set; }
    public Color IdleText { get; set; }

    public SegmentedControl()
    {
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath trackPath = Controls2.RoundedRect(bounds, 10))
        using (var trackFill = new SolidBrush(Track))
            g.FillPath(trackFill, trackPath);

        if (Items.Length == 0)
            return;

        int segW = Width / Items.Length;
        for (int i = 0; i < Items.Length; i++)
        {
            var segRect = new Rectangle(i * segW, 0, segW, Height);
            bool selected = i == SelectedIndex;
            if (selected)
            {
                var inner = new Rectangle(segRect.X + 2, 2, segRect.Width - 4, Height - 4);
                using GraphicsPath segPath = Controls2.RoundedRect(inner, 8);
                using var fill = new SolidBrush(Accent);
                g.FillPath(fill, segPath);
            }

            TextRenderer.DrawText(g, Items[i], Font, segRect, selected ? SelectedText : IdleText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Items.Length == 0)
            return;
        int idx = Math.Clamp(e.X * Items.Length / Math.Max(1, Width), 0, Items.Length - 1);
        if (idx == SelectedIndex)
            return;
        SelectedIndex = idx;
        Invalidate();
        SelectedChanged?.Invoke();
    }
}

/// <summary>自绘圆角卡片(带小标题):设置窗的分区容器。</summary>
public sealed class CardPanel : Panel
{
    public string Title { get; set; } = string.Empty;
    public Color WindowBack { get; set; }
    public Color Fill { get; set; }
    public Color BorderColor { get; set; }
    public Color TitleColor { get; set; }

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(WindowBack);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using GraphicsPath path = Controls2.RoundedRect(rect, 12);
        using (var fill = new SolidBrush(Fill))
            g.FillPath(fill, path);
        using (var pen = new Pen(BorderColor, 1f))
            g.DrawPath(pen, path);

        if (Title.Length > 0)
        {
            using var titleFont = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold);
            using var titleBrush = new SolidBrush(TitleColor);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString(Title, titleFont, titleBrush, 14, 8);
        }
    }
}

internal static class Controls2
{
    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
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
}
