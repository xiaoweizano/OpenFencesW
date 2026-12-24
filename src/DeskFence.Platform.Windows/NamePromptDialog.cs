using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 重命名输入框(WinForms 深色卡片,定位在目标栅栏旁——评审 F21)。
/// 焦点由 WinForms 模态保证(内联 EDIT 在 NOACTIVATE 分层窗口上焦点不可靠,已弃用)。
/// 返回 null 表示取消。
/// </summary>
public static class NamePromptDialog
{
    public static string? Show(string title, string initialValue, AppTheme theme, Point anchor)
    {
        var palette = ThemeHelper.GetPalette(theme);
        string? result = null;

        var form = new System.Windows.Forms.Form
        {
            Text = title,
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog,
            ClientSize = new System.Drawing.Size(330, 118),
            StartPosition = System.Windows.Forms.FormStartPosition.Manual,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            BackColor = palette.WindowBack,
            ForeColor = palette.TitleText,
            Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5f),
        };

        // 定位到锚点(栅栏标题条下方),钳制在屏幕内
        Size screen = DesktopShell.GetPrimaryScreenSize();
        int x = Math.Clamp(anchor.X, 8, Math.Max(8, screen.Width - 346));
        int y = Math.Clamp(anchor.Y, 8, Math.Max(8, screen.Height - 158));
        form.Location = new System.Drawing.Point(x, y);

        var edit = new System.Windows.Forms.TextBox
        {
            Location = new System.Drawing.Point(14, 18),
            Size = new System.Drawing.Size(302, 26),
            Text = initialValue,
            BackColor = palette.CardBack,
            ForeColor = palette.TitleText,
            BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle,
        };

        var okButton = new System.Windows.Forms.Button
        {
            Text = "确定",
            DialogResult = System.Windows.Forms.DialogResult.OK,
            Location = new System.Drawing.Point(124, 62),
            Size = new System.Drawing.Size(88, 30),
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            BackColor = palette.CardBack,
            ForeColor = palette.TitleText,
        };
        okButton.FlatAppearance.BorderColor = palette.CardBorder;
        okButton.FlatAppearance.MouseOverBackColor = palette.TitleBarFill;

        var cancelButton = new System.Windows.Forms.Button
        {
            Text = "取消",
            DialogResult = System.Windows.Forms.DialogResult.Cancel,
            Location = new System.Drawing.Point(222, 62),
            Size = new System.Drawing.Size(88, 30),
            FlatStyle = System.Windows.Forms.FlatStyle.Flat,
            BackColor = palette.WindowBack,
            ForeColor = palette.SecondaryText,
        };
        cancelButton.FlatAppearance.BorderColor = palette.CardBorder;
        cancelButton.FlatAppearance.MouseOverBackColor = palette.TitleBarFill;

        form.Controls.AddRange([edit, okButton, cancelButton]);
        form.AcceptButton = okButton;
        form.CancelButton = cancelButton;
        form.Shown += (_, _) =>
        {
            edit.Focus();
            edit.SelectAll();
        };

        if (form.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            result = edit.Text.Trim();

        form.Dispose();
        return result;
    }
}
