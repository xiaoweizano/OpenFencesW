using System;
using System.Windows.Forms;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 系统托盘图标:右键菜单 = 新建栅栏 / 暂停·恢复 / 退出。
/// 用 WinForms NotifyIcon + ContextMenuStrip:托盘菜单的前台激活 hack 微软已内置,
/// 手写 Shell_NotifyIcon + TrackPopupMenu 会踩"菜单弹出即消失"的深坑(实测踩过)。
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _deleteMenu;

    public event Action? NewFenceRequested;
    public event Action? AutoOrganizeRequested;
    public event Action? PauseToggled;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    /// <summary>打开菜单时拉取当前栅栏列表(用于"删除栅栏"子菜单;返回空则隐藏子菜单)。</summary>
    public event Func<IReadOnlyList<(Guid Id, string Name)>>? DeleteFencesRequested;

    /// <summary>用户在"删除栅栏"子菜单里选中了某个栅栏(按 Id,防重名删错)。</summary>
    public event Action<Guid>? DeleteFenceRequested;

    /// <summary>暂停状态;菜单打开时文本随之切换为"恢复"。</summary>
    public bool Paused { get; set; }

    /// <summary>菜单当前是否可见(自测用)。</summary>
    public bool MenuVisible => _menu.Visible;

    /// <summary>托盘气泡提示(拖动创建被拒等场景)。</summary>
    public void ShowBalloon(string text) =>
        _notifyIcon.ShowBalloonTip(3000, "DeskFence", text, System.Windows.Forms.ToolTipIcon.Info);

    /// <summary>编程触发菜单弹出(等价于右键的显示路径,自测用)。</summary>
    public void ShowMenuForTest() => _menu.Show(System.Windows.Forms.Cursor.Position);

    public TrayIcon()
    {
        _menu = new ContextMenuStrip();
        _ = _menu.Items.Add("新建栅栏", null, (_, _) => NewFenceRequested?.Invoke());
        _ = _menu.Items.Add("一键整理桌面", null, (_, _) => AutoOrganizeRequested?.Invoke());
        var deleteMenu = new ToolStripMenuItem("删除栅栏");
        _deleteMenu = deleteMenu;
        _ = _menu.Items.Add(deleteMenu);
        _ = _menu.Items.Add("暂停", null, (_, _) => PauseToggled?.Invoke());
        _ = _menu.Items.Add("设置", null, (_, _) => SettingsRequested?.Invoke());
        _ = _menu.Items.Add("退出", null, (_, _) => ExitRequested?.Invoke());
        _menu.Opening += (_, _) =>
        {
            _menu.Items[3].Text = Paused ? "恢复" : "暂停";

            // 动态填充"删除栅栏"子菜单:当前每个栅栏一项
            deleteMenu.DropDownItems.Clear();
            IReadOnlyList<(Guid Id, string Name)> names = DeleteFencesRequested?.Invoke() ?? [];
            foreach ((Guid id, string name) in names)
            {
                var item = new ToolStripMenuItem(name, null, (_, _) => DeleteFenceRequested?.Invoke(id));
                _ = deleteMenu.DropDownItems.Add(item);
            }

            deleteMenu.Visible = names.Count > 0;
        };

        _notifyIcon = new NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "DeskFence",
            ContextMenuStrip = _menu,
            Visible = true,
        };
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
    }
}
