using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 设置窗口(墨玻璃自绘:无边框 + 圆角卡片 + 自绘分段选择器/开关/圆角按钮)。
/// 确认后由调用方读属性应用。
/// </summary>
public sealed class SettingsDialog : System.Windows.Forms.Form
{
    private readonly SegmentedControl _themeSeg = new();
    private readonly ToggleSwitch _autostartSwitch = new();
    private readonly ToggleSwitch _hideSwitch = new();
    private readonly RoundedButton _saveButton;
    private readonly RoundedButton _restoreButton;
    private readonly RoundedButton _okButton;
    private readonly RoundedButton _cancelButton;

    /// <summary>用户点了“备份布局”。</summary>
    public event Action? SnapshotSaveRequested;

    /// <summary>用户点了“还原布局”。</summary>
    public event Action? SnapshotRestoreRequested;

    public AppTheme SelectedTheme => (AppTheme)_themeSeg.SelectedIndex;

    public bool AutostartEnabled => _autostartSwitch.Checked;

    public bool HideIconsOnDoubleClick => _hideSwitch.Checked;

    public SettingsDialog(AppSettings settings, bool autostart, bool snapshotExists, AppTheme theme)
    {
        var palette = ThemeHelper.GetPalette(theme);

        Text = "DeskFence 设置";
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.None;
        ClientSize = new System.Drawing.Size(404, 484);
        StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        BackColor = palette.WindowBack;
        ForeColor = palette.TitleText;
        Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5f);
        KeyPreview = true;
        SetStyle(System.Windows.Forms.ControlStyles.OptimizedDoubleBuffer
                 | System.Windows.Forms.ControlStyles.AllPaintingInWmPaint, true);

        // ---- 头部:标题 + 关闭 ----
        var title = Label(palette, "设置", new System.Drawing.Point(22, 16), 12.5f, bold: true);
        title.ForeColor = palette.TitleText;
        var close = new System.Windows.Forms.Label
        {
            Text = "✕",
            Location = new System.Drawing.Point(362, 14),
            Size = new System.Drawing.Size(28, 28),
            TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            ForeColor = palette.SecondaryText,
            BackColor = palette.WindowBack,
            Font = new System.Drawing.Font("Microsoft YaHei UI", 11f),
            Cursor = System.Windows.Forms.Cursors.Hand,
        };
        close.Click += (_, _) => Close();
        close.MouseEnter += (_, _) => close.ForeColor = palette.TitleText;
        close.MouseLeave += (_, _) => close.ForeColor = palette.SecondaryText;

        // ---- 外观卡片 ----
        CardPanel appearanceCard = Card(palette, "外观", new System.Drawing.Point(16, 54), new System.Drawing.Size(372, 102));
        _themeSeg.Items = ["跟随系统", "浅色", "深色"];
        _themeSeg.SelectedIndex = (int)settings.Theme;
        _themeSeg.Surface = palette.CardBack;
        _themeSeg.Track = palette.TitleBarFill;
        _themeSeg.Accent = palette.Accent;
        _themeSeg.SelectedText = ColorExtensions.InvertAccentText(palette.Accent);
        _themeSeg.IdleText = palette.SecondaryText;
        _themeSeg.Location = new System.Drawing.Point(18, 48);
        _themeSeg.Size = new System.Drawing.Size(336, 38);
        appearanceCard.Controls.Add(_themeSeg);

        // ---- 行为卡片 ----
        CardPanel behaviorCard = Card(palette, "行为", new System.Drawing.Point(16, 166), new System.Drawing.Size(372, 148));
        behaviorCard.Controls.Add(Label(palette, "开机自启", new System.Drawing.Point(18, 40)));
        _autostartSwitch.Checked = autostart;
        StyleSwitch(_autostartSwitch, palette);
        _autostartSwitch.Location = new System.Drawing.Point(310, 38);
        behaviorCard.Controls.Add(_autostartSwitch);
        behaviorCard.Controls.Add(Hint(palette, "开机后自动启动 DeskFence", new System.Drawing.Point(18, 66)));

        behaviorCard.Controls.Add(Label(palette, "双击桌面空白隐藏图标", new System.Drawing.Point(18, 94)));
        _hideSwitch.Checked = settings.HideIconsOnDoubleClick;
        StyleSwitch(_hideSwitch, palette);
        _hideSwitch.Location = new System.Drawing.Point(310, 92);
        behaviorCard.Controls.Add(_hideSwitch);
        behaviorCard.Controls.Add(Hint(palette, "隐藏后可再次双击恢复 · 热键 Ctrl+Alt+H", new System.Drawing.Point(18, 120)));

        // ---- 快照卡片 ----
        CardPanel snapshotCard = Card(palette, snapshotExists ? "快照(已有备份)" : "快照(尚未备份)", new System.Drawing.Point(16, 324), new System.Drawing.Size(372, 106));
        _saveButton = CardButton(palette, "备份当前布局", new System.Drawing.Point(18, 42), new System.Drawing.Size(156, 34));
        _restoreButton = CardButton(palette, "还原上次备份", new System.Drawing.Point(190, 42), new System.Drawing.Size(156, 34));
        _restoreButton.Enabled = snapshotExists;
        _saveButton.Click += (_, _) => SnapshotSaveRequested?.Invoke();
        _restoreButton.Click += (_, _) => SnapshotRestoreRequested?.Invoke();
        snapshotCard.Controls.AddRange([_saveButton, _restoreButton]);
        snapshotCard.Controls.Add(Hint(palette, "整理前自动备份 · 还原按图标名匹配 · 热键 Ctrl+Alt+O 整理", new System.Drawing.Point(18, 82)));

        // ---- 底部按钮 ----
        _okButton = PrimaryButton(palette, "确定", new System.Drawing.Point(224, 440), new System.Drawing.Size(84, 34));
        _okButton.DialogResult = System.Windows.Forms.DialogResult.OK;
        _cancelButton = CardButton(palette, "取消", new System.Drawing.Point(314, 440), new System.Drawing.Size(74, 34));
        _cancelButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;

        Controls.AddRange(
        [
            title, close, appearanceCard, behaviorCard, snapshotCard, _okButton, _cancelButton,
        ]);
        AcceptButton = _okButton;
        CancelButton = _cancelButton;
    }

    protected override void OnKeyDown(System.Windows.Forms.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == System.Windows.Forms.Keys.Escape)
            Close();
    }

    protected override void OnPaint(System.Windows.Forms.PaintEventArgs e)
    {
        base.OnPaint(e);
        // 无边框窗的外框:1px 细边
        var palette = ThemeHelper.GetPalette(SelectedTheme);
        using var pen = new System.Drawing.Pen(palette.CardBorder, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private static System.Windows.Forms.Label Label(ThemeHelper.Palette palette, string text, System.Drawing.Point location, float size = 9.5f, bool bold = false) => new()
    {
        Text = text,
        Location = location,
        AutoSize = true,
        BackColor = System.Drawing.Color.Transparent,
        ForeColor = palette.TitleText,
        Font = new System.Drawing.Font("Microsoft YaHei UI", size, bold ? System.Drawing.FontStyle.Bold : System.Drawing.FontStyle.Regular),
    };

    private static System.Windows.Forms.Label Hint(ThemeHelper.Palette palette, string text, System.Drawing.Point location) => new()
    {
        Text = text,
        Location = location,
        AutoSize = true,
        BackColor = palette.CardBack,
        ForeColor = palette.SecondaryText,
        Font = new System.Drawing.Font("Microsoft YaHei UI", 8f),
    };

    private static CardPanel Card(ThemeHelper.Palette palette, string title, System.Drawing.Point location, System.Drawing.Size size) => new()
    {
        Title = title,
        Location = location,
        Size = size,
        WindowBack = palette.WindowBack,
        Fill = palette.CardBack,
        BorderColor = palette.CardBorder,
        TitleColor = palette.SecondaryText,
    };

    private static void StyleSwitch(ToggleSwitch sw, ThemeHelper.Palette palette)
    {
        sw.Surface = palette.CardBack;
        sw.TrackOn = palette.Accent;
        sw.TrackOff = palette.CardBorder;
    }

    private static RoundedButton CardButton(ThemeHelper.Palette palette, string text, System.Drawing.Point location, System.Drawing.Size size)
    {
        return new RoundedButton
        {
            Text = text,
            Location = location,
            Size = size,
            Surface = palette.CardBack,
            Face = palette.CardBack,
            FaceHover = palette.TitleBarFill,
            Border = palette.CardBorder,
            Fore = palette.TitleText,
        };
    }

    private static RoundedButton PrimaryButton(ThemeHelper.Palette palette, string text, System.Drawing.Point location, System.Drawing.Size size)
    {
        return new RoundedButton
        {
            Text = text,
            Location = location,
            Size = size,
            Surface = palette.WindowBack,
            Face = palette.Accent,
            FaceHover = palette.Accent,
            Border = palette.Accent,
            Fore = System.Drawing.Color.FromArgb(20, 24, 32),
        };
    }
}

internal static class ColorExtensions
{
    /// <summary>彩色底上的文字色:亮底用深字、暗底用白字。</summary>
    public static System.Drawing.Color InvertAccentText(System.Drawing.Color accent) =>
        (accent.R * 299 + accent.G * 587 + accent.B * 114) / 1000 > 150
            ? System.Drawing.Color.FromArgb(20, 24, 32)
            : System.Drawing.Color.White;
}
