using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 设置窗口(WinForms):主题、开机自启、双击隐藏开关、快照备份/还原。
/// ShowDialog 为模态弹出,确认后由调用方读属性应用。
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

    public SettingsDialog(AppSettings settings, bool autostart, bool snapshotExists)
    {
        SelectedTheme = settings.Theme;
        Text = "DeskFence 设置";
        FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
        AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
        ClientSize = new System.Drawing.Size(340, 260);

        var themeGroup = new System.Windows.Forms.GroupBox
        {
            Text = "主题",
            Location = new System.Drawing.Point(12, 12),
            Size = new System.Drawing.Size(316, 84),
        };
        _systemRadio.Checked = settings.Theme == AppTheme.System;
        _lightRadio.Checked = settings.Theme == AppTheme.Light;
        _darkRadio.Checked = settings.Theme == AppTheme.Dark;
        _systemRadio.Location = new System.Drawing.Point(16, 24);
        _lightRadio.Location = new System.Drawing.Point(120, 24);
        _darkRadio.Location = new System.Drawing.Point(196, 24);
        _themeGroupControls = [_systemRadio, _lightRadio, _darkRadio];
        foreach (System.Windows.Forms.Control control in _themeGroupControls)
            themeGroup.Controls.Add(control);

        _autostartCheck.Checked = autostart;
        _autostartCheck.Location = new System.Drawing.Point(16, 108);

        _hideCheck.Checked = settings.HideIconsOnDoubleClick;
        _hideCheck.Location = new System.Drawing.Point(16, 136);

        var snapshotGroup = new System.Windows.Forms.GroupBox
        {
            Text = snapshotExists ? "快照(已有备份)" : "快照(尚未备份)",
            Location = new System.Drawing.Point(12, 166),
            Size = new System.Drawing.Size(316, 52),
        };
        var saveButton = new System.Windows.Forms.Button
        {
            Text = "备份当前布局",
            Location = new System.Drawing.Point(16, 20),
            Size = new System.Drawing.Size(120, 26),
        };
        var restoreButton = new System.Windows.Forms.Button
        {
            Text = "还原上次备份",
            Location = new System.Drawing.Point(180, 20),
            Size = new System.Drawing.Size(120, 26),
            Enabled = snapshotExists,
        };
        saveButton.Click += (_, _) => SnapshotSaveRequested?.Invoke();
        restoreButton.Click += (_, _) => SnapshotRestoreRequested?.Invoke();
        snapshotGroup.Controls.Add(saveButton);
        snapshotGroup.Controls.Add(restoreButton);

        var okButton = new System.Windows.Forms.Button
        {
            Text = "确定",
            DialogResult = System.Windows.Forms.DialogResult.OK,
            Location = new System.Drawing.Point(160, 224),
            Size = new System.Drawing.Size(80, 28),
        };
        var cancelButton = new System.Windows.Forms.Button
        {
            Text = "取消",
            DialogResult = System.Windows.Forms.DialogResult.Cancel,
            Location = new System.Drawing.Point(248, 224),
            Size = new System.Drawing.Size(80, 28),
        };

        Controls.AddRange(
        [
            themeGroup, _autostartCheck, _hideCheck, snapshotGroup, okButton, cancelButton,
        ]);
        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    private readonly System.Windows.Forms.RadioButton[] _themeGroupControls;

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
