using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>重命名输入对话框(WinForms 深色卡片,与设置窗口同一材质语言)。返回 null 表示取消。</summary>
public static class PromptWindow
{
    public static string? Show(string title, string initialValue, AppTheme theme)
    {
        var palette = ThemeHelper.GetPalette(theme);
        string? result = null;

        var form = new System.Windows.Forms.Form
        {
            Text = title,
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog,
            ClientSize = new System.Drawing.Size(330, 122),
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            BackColor = palette.WindowBack,
            ForeColor = palette.TitleText,
            Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5f),
        };

        var edit = new System.Windows.Forms.TextBox
        {
            Location = new System.Drawing.Point(14, 22),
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
            Location = new System.Drawing.Point(124, 66),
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
            Location = new System.Drawing.Point(222, 66),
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

        if (form.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            result = edit.Text.Trim();

        form.Dispose();
        return result;
    }
}
