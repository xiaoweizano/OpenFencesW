using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 设置窗口(WinForms 深色卡片):主题、开机自启、双击隐藏开关、快照备份/还原。
/// 材质语言与栅栏一致(墨玻璃的对话框形态)。确认后由调用方读属性应用。
/// </summary>
public sealed class SettingsDialog : System.Windows.Forms.Form
{
    private readonly System.Windows.Forms.RadioButton _systemRadio = new() { Text = "跟随系统", AutoSize = true };
    private readonly System.Windows.Forms.RadioButton _lightRadio = new() { Text = "浅色", AutoSize = true };
    private readonly System.Windows.Forms.RadioButton _darkRadio = new() { Text = "深色", AutoSize = true };
    private readonly System.Windows.Forms.CheckBox _autostartCheck = new() { Text = "开机自启", AutoSize = true };
    private readonly System.Windows.Forms.CheckBox _hideCheck = new() { Text = "双击桌面空白隐藏全部图标", AutoSize = true };

    /// <summary>用户点了“备份布局”。</summary>
    public event Action? SnapshotSaveRequested;

    /// <summary>用户点了“还原布局”。</summary>
    public event Action? SnapshotRestoreRequested;

    public AppTheme SelectedTheme { get; private set; }

    public bool AutostartEnabled => _autostartCheck.Checked;

    public bool HideIconsOnDoubleClick => _hideCheck.Checked;

    public SettingsDialog(AppSettings settings, bool autostart, bool snapshotExists, AppTheme theme)
    {
        var palette = ThemeHelper.GetPalette(theme);

        SelectedTheme = settings.Theme;
        Text = "DeskFence 设置";
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
        AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
        Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new System.Drawing.Size(356, 342);
        BackColor = palette.WindowBack;
        ForeColor = palette.TitleText;

        var themeGroup = Section(theme, "主题", new System.Drawing.Point(14, 12), new System.Drawing.Size(328, 86));
        _systemRadio.Checked = settings.Theme == AppTheme.System;
        _lightRadio.Checked = settings.Theme == AppTheme.Light;
        _darkRadio.Checked = settings.Theme == AppTheme.Dark;
        _systemRadio.Location = new System.Drawing.Point(18, 28);
        _lightRadio.Location = new System.Drawing.Point(128, 28);
        _darkRadio.Location = new System.Drawing.Point(210, 28);
        themeGroup.Controls.AddRange([_systemRadio, _lightRadio, _darkRadio]);

        _autostartCheck.Checked = autostart;
        _autostartCheck.Location = new System.Drawing.Point(18, 108);

        var autostartHint = HintLabel(palette, "开机后自动启动 DeskFence", new System.Drawing.Point(38, 130));
        _hideCheck.Checked = settings.HideIconsOnDoubleClick;
        _hideCheck.Location = new System.Drawing.Point(18, 152);
        var hideHint = HintLabel(palette, "隐藏后可再次双击桌面空白恢复;热键 Ctrl+Alt+H", new System.Drawing.Point(38, 174));
        var hotkeyHint = HintLabel(palette, "热键:Ctrl+Alt+O 整理游离图标 · 按住 Alt 显示栅栏编辑态", new System.Drawing.Point(18, 280));

        var snapshotGroup = Section(theme, snapshotExists ? "快照(已有备份)" : "快照(尚未备份)", new System.Drawing.Point(14, 198), new System.Drawing.Size(328, 60));
        var saveButton = DialogButton(palette, "备份当前布局", new System.Drawing.Point(20, 24), new System.Drawing.Size(132, 30));
        var restoreButton = DialogButton(palette, "还原上次备份", new System.Drawing.Point(182, 24), new System.Drawing.Size(132, 30));
        restoreButton.Enabled = snapshotExists;
        saveButton.Click += (_, _) => SnapshotSaveRequested?.Invoke();
        restoreButton.Click += (_, _) => SnapshotRestoreRequested?.Invoke();
        snapshotGroup.Controls.AddRange([saveButton, restoreButton]);

        var okButton = DialogButton(palette, "确定", new System.Drawing.Point(172, 304), new System.Drawing.Size(82, 30));
        okButton.DialogResult = System.Windows.Forms.DialogResult.OK;
        var cancelButton = DialogButton(palette, "取消", new System.Drawing.Point(260, 304), new System.Drawing.Size(82, 30));
        cancelButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;

        Controls.AddRange(
        [
            themeGroup, _autostartCheck, autostartHint, _hideCheck, hideHint, snapshotGroup, hotkeyHint, okButton, cancelButton,
        ]);
        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    private static System.Windows.Forms.Label HintLabel(ThemeHelper.Palette palette, string text, System.Drawing.Point location) => new()
    {
        Text = text,
        Location = location,
        AutoSize = true,
        ForeColor = palette.SecondaryText,
        Font = new System.Drawing.Font("Microsoft YaHei UI", 8f),
    };

    private static System.Windows.Forms.Panel Section(AppTheme theme, string title, System.Drawing.Point location, System.Drawing.Size size)
    {
        var palette = ThemeHelper.GetPalette(theme);
        var panel = new System.Windows.Forms.Panel
        {
            Location = location,
            Size = size,
            BackColor = palette.WindowBack,
        };
        panel.Paint += (_, e) =>
        {
            using var border = new System.Drawing.Pen(palette.CardBorder, 1f);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            e.Graphics.DrawRectangle(border, 0, 0, panel.Width - 1, panel.Height - 1);
        };

        var header = new System.Windows.Forms.Label
        {
            Text = title,
            Location = new System.Drawing.Point(14, 4),
            AutoSize = true,
            ForeColor = palette.SecondaryText,
            Font = new System.Drawing.Font("Microsoft YaHei UI", 8f),
            BackColor = palette.WindowBack,
        };
        panel.Controls.Add(header);
        return panel;
    }

    private static System.Windows.Forms.Button DialogButton(ThemeHelper.Palette palette, string text, System.Drawing.Point location, System.Drawing.Size size)
    {
        var button = new System.Windows.Forms.Button
        {
            Text = text,
            Location = location,
            Size = size,
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            BackColor = palette.CardBack,
            ForeColor = palette.TitleText,
        };
        button.FlatAppearance.BorderColor = palette.CardBorder;
        button.FlatAppearance.MouseOverBackColor = palette.TitleBarFill;
        return button;
    }

    /// <summary>确定时收集主题选择。</summary>
    protected override void OnFormClosed(System.Windows.Forms.FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (DialogResult == System.Windows.Forms.DialogResult.OK)
        {
            SelectedTheme =
                _lightRadio.Checked ? AppTheme.Light :
                _darkRadio.Checked ? AppTheme.Dark :
                AppTheme.System;
        }
    }
}
