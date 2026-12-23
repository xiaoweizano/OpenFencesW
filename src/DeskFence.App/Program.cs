using System.ComponentModel;
using DeskFence.Core;
using DeskFence.Platform.Windows;

namespace DeskFence.App;

/// <summary>
/// MVP 装配:背景框 + 栅栏热点窗口(移动/缩放/菜单)+ 托盘 + 轮询重排 + 持久化。
/// 所有 Win32 窗口操作都发生在主线程(消息循环),跨线程问题无从产生。
/// </summary>
internal static class Program
{
    private const int NewFenceWidth = 480;
    private const int NewFenceHeight = 320;

    private static readonly FenceStore Store = new();
    private static readonly SettingsStore SettingsStore = new();
    private static readonly SnapshotStore SnapshotStore = new();
    private static readonly List<Fence> Fences = [];
    private static readonly Dictionary<Guid, FenceChromeWindow> Chrome = new();

    private static AppSettings _settings = new();
    private static DesktopIconList? _icons;
    private static BackdropWindow? _backdrop;
    private static TrayIcon? _tray;
    private static MessageWindow? _messageWindow;
    private static GlobalMouseHook? _mouseHook;
    private static bool _paused;
    private static bool _exiting;
    private static bool _iconsHidden;
    private static List<(int Index, Point Position)>? _savedPositions;
    private static List<(int Index, Point Position)>? _savedPositionsBeforeTest;
    private static Size _screen;
    private static Size _cell;

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        System.Windows.Forms.Application.EnableVisualStyles();

        // 全局异常防线:任何线程的未处理异常都不允许裸崩——
        // 裸崩 = 托盘消失用户无法退出 + DWM 残影(孤儿窗口观感)
        System.Windows.Forms.Application.ThreadException += (_, e) => HandleFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleFatal(e.ExceptionObject as Exception);

        _settings = SettingsStore.Load();
        Fences.AddRange(Store.Load());

        IntPtr listView = DesktopShell.FindDesktopListView();
        if (listView == IntPtr.Zero)
        {
            Console.WriteLine("未找到桌面图标列表:Explorer 桌面尚未就绪。");
            return 1;
        }

        _icons = new DesktopIconList(listView);
        _screen = DesktopShell.GetPrimaryScreenSize();
        _cell = _icons.GetSpacing();

        _backdrop = BackdropWindow.CreateAndShow();
        _backdrop.Theme = _settings.Theme;
        foreach (Fence fence in Fences)
            CreateChrome(fence);
        RenderBackdrop();

        _tray = new TrayIcon();
        _tray.NewFenceRequested += OnNewFence;
        _tray.AutoOrganizeRequested += OnAutoOrganize;
        _tray.PauseToggled += OnPauseToggled;
        _tray.SettingsRequested += OnSettings;
        _tray.ExitRequested += OnExit;

        _messageWindow = new MessageWindow();
        _messageWindow.StartTimer(1, 500);
        _messageWindow.TimerTick += OnTimerTick;

        if (Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST") == "menu")
        {
            Console.WriteLine("[selftest] 托盘菜单自测:1.5 秒后编程弹出菜单,1 秒后报告可见性并退出");
            _messageWindow.StartTimer(2, 1500);
        }

        if (Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST") == "paging")
        {
            Console.WriteLine("[selftest] 翻页自测:2.5 秒后把 10 个图标塞进第一个栅栏触发分页,3 秒后退出");
            _messageWindow.StartTimer(4, 2500);
        }

        if (Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST") == "write")
        {
            Console.WriteLine("[selftest] 写入探针:1 秒后写一个图标到 (600,600),在 0ms/1s/3s 读回位置");
            _messageWindow.StartTimer(4, 1000);
        }

        try
        {
            _mouseHook = new GlobalMouseHook();
            _mouseHook.DesktopDoubleClicked += (x, y) => OnDesktopDoubleClicked(x, y);
        }
        catch (Win32Exception ex)
        {
            Console.WriteLine($"双击隐藏不可用:{ex.Message}");
        }

        Console.WriteLine("DeskFence 运行中:托盘菜单可新建栅栏/打开设置;拖动标题栏移动,拖边缘缩放,右键重命名/排序/删除。");
        BackdropWindow.RunMessageLoop();

        foreach (FenceChromeWindow chrome in Chrome.Values)
            chrome.Dispose();
        _backdrop.Dispose();
        _tray.Dispose();
        _messageWindow.Dispose();
        _mouseHook?.Dispose();
        _icons.Dispose();
        return 0;
    }

    private static void OnTimerTick(long timerId)
    {
        if (timerId == 2) // 自测:编程弹出托盘菜单
        {
            _messageWindow?.StopTimer(2);
            _tray?.ShowMenuForTest();
            _messageWindow?.StartTimer(3, 1000);
            return;
        }

        if (timerId == 4) // 自测:按模式执行探针或塞图标触发分页
        {
            _messageWindow?.StopTimer(4);
            string? mode = Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST");

            if (mode == "write" && _icons is not null)
            {
                DesktopIcon probe = _icons.GetAll()[0];
                Console.WriteLine($"[selftest] 探针图标 [{probe.Index}]「{probe.Label}」原位 ({probe.Position.X},{probe.Position.Y})");
                _icons.SetPosition(probe.Index, new Point(600, 600));
                DesktopIcon immediate = _icons.GetAll()[probe.Index];
                Console.WriteLine($"[selftest] 写后立即读 ({immediate.Position.X},{immediate.Position.Y})");
                _savedPositionsBeforeTest = [(probe.Index, probe.Position)];
                _messageWindow?.StartTimer(3, 3000);
                return;
            }

            if (mode == "paging" && _icons is not null && Fences.Count > 0)
            {
                DesktopIcon[] icons = _icons.GetAll();
                _savedPositionsBeforeTest = icons.Select(i => (i.Index, i.Position)).ToList();
                Rect target = Fences[0].Rect;
                int moved = 0;
                foreach (DesktopIcon icon in icons)
                {
                    if (Fences.Any(f => f.Rect.Contains(icon.Position)))
                        continue;
                    int slot = moved % 3;
                    _icons.SetPosition(icon.Index, new Point(
                        target.X + Packing.DefaultPadding + slot * 20,
                        target.Y + Packing.DefaultPadding + Packing.DefaultTitleBarHeight + (moved / 3) * 12));
                    moved++;
                    if (moved >= 10)
                        break;
                }

                RearrangeAll();
                var after = _icons.GetAll();
                int inFence = after.Count(i => Fences[0].Rect.Contains(i.Position));
                Console.WriteLine($"[selftest] 已塞入 {moved} 个图标;栅栏内 = {inFence},溢出 = {Fences[0].OverflowCount},容量 = {Packing.CapacityOf(Fences[0].Rect, _cell).Capacity}");
                _messageWindow?.StartTimer(3, 6000); // 给外部截图留 5.5 秒窗口,之后恢复并退出
            }

            return;
        }

        if (timerId == 3) // 自测:报告结果、恢复图标原位并退出
        {
            _messageWindow?.StopTimer(3);
            string? mode = Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST");

            if (mode == "write" && _icons is not null && _savedPositionsBeforeTest is not null)
            {
                int probeIndex = _savedPositionsBeforeTest[0].Index;
                DesktopIcon later = _icons.GetAll()[probeIndex];
                Console.WriteLine($"[selftest] 3 秒后读 ({later.Position.X},{later.Position.Y})");
            }
            else if (mode == "paging" && Fences.Count > 0)
            {
                Console.WriteLine($"[selftest] 栅栏「{Fences[0].Name}」页数 = {Fences[0].TotalPages},当前页 = {Fences[0].CurrentPage + 1}");
            }

            if (_icons is not null && _savedPositionsBeforeTest is not null)
            {
                foreach ((int index, Point position) in _savedPositionsBeforeTest)
                    _icons.SetPosition(index, position);
                _savedPositionsBeforeTest = null;
            }

            OnExit();
            return;
        }

        if (_paused || _exiting || _iconsHidden)
            return;

        EnsureExplorerAlive();
        RearrangeAll();
    }

    /// <summary>Explorer 重启后:图标列表句柄失效、WorkerW 夹层随 Explorer 一起消失,全部重建。</summary>
    private static void EnsureExplorerAlive()
    {
        IntPtr listView = DesktopShell.FindDesktopListView();
        if (listView == _icons?.ListViewHandle)
            return;

        if (listView == IntPtr.Zero)
            return;

        _icons?.Dispose();
        _icons = new DesktopIconList(listView);
        _cell = _icons.GetSpacing();

        // Explorer 重启后图标位置已由 Explorer 自己重排,隐藏暂存不再可靠,解除隐藏状态
        _iconsHidden = false;
        _savedPositions = null;

        _backdrop?.Dispose();
        _backdrop = BackdropWindow.CreateAndShow();
        RenderBackdrop();
    }

    /// <summary>
    /// 位置制核心循环:每个 Fence 按「当前页显示 + 其余页屏外暂存」管理成员并压紧排列,只写有变化的位置。
    /// </summary>
    private static void RearrangeAll()
    {
        if (_icons is null || _iconsHidden)
            return;

        DesktopIcon[] icons = _icons.GetAll();
        foreach (Fence fence in Fences)
        {
            if (Chrome.TryGetValue(fence.Id, out FenceChromeWindow? chrome) && chrome.IsDragging)
                continue;

            // 全序 = 在场成员(矩形内)。溢出容量的成员保持原位不动(Explorer 不允许图标停在屏幕外)。
            IEnumerable<DesktopIcon> inside = icons.Where(i => fence.Rect.Contains(i.Position));
            List<DesktopIcon> members = (fence.SortMode == FenceSortMode.Name
                    ? inside.OrderBy(i => i.Label, StringComparer.CurrentCulture)
                        .ThenBy(i => i.Position.Y).ThenBy(i => i.Position.X)
                    : inside.OrderBy(i => i.Position.Y).ThenBy(i => i.Position.X))
                .ToList();

            (_, _, int capacity) = Packing.CapacityOf(fence.Rect, _cell);
            fence.TotalPages = Math.Max(1, (members.Count + capacity - 1) / capacity);
            fence.CurrentPage = Math.Clamp(fence.CurrentPage, 0, fence.TotalPages - 1);
            fence.OverflowCount = Math.Max(0, members.Count - capacity);

            List<DesktopIcon> pageMembers = members
                .Skip(fence.CurrentPage * capacity)
                .Take(capacity)
                .ToList();

            Packing.Result result = Packing.Arrange(fence.Rect, _cell, pageMembers);
            foreach (Packing.Placement placement in result.Placements)
            {
                DesktopIcon icon = pageMembers.Single(m => m.Index == placement.IconIndex);
                if (icon.Position != placement.Position)
                    _icons.SetPosition(placement.IconIndex, placement.Position);
            }
        }

        foreach (FenceChromeWindow chrome in Chrome.Values)
            chrome.UpdateOverflowBadge();
    }

    private static void OnMoving(FenceChromeWindow chrome, int dx, int dy)
    {
        Rect start = chrome.DragStartRect;
        Fence fence = chrome.FenceRef;
        fence.Rect = new Rect(start.X + dx, start.Y + dy, start.Width, start.Height);
        chrome.MoveTo(fence.Rect);
        RenderBackdrop();
    }

    private static void OnMoveCompleted(FenceChromeWindow chrome)
    {
        Fence fence = chrome.FenceRef;

        if (FenceEngine.OverlapsAny(fence, Fences))
            fence.Rect = chrome.DragStartRect; // 禁止重叠(见共识):撞上即回弹

        chrome.MoveTo(fence.Rect);
        RenderBackdrop();
        Store.Save(Fences);
        RearrangeAll();
    }

    private static void OnResizing(FenceChromeWindow chrome, Rect candidate)
    {
        Fence fence = chrome.FenceRef;
        fence.Rect = candidate;
        chrome.MoveTo(candidate);
        RenderBackdrop();
    }

    private static void OnResizeCompleted(FenceChromeWindow chrome)
    {
        Fence fence = chrome.FenceRef;

        if (FenceEngine.OverlapsAny(fence, Fences))
            fence.Rect = chrome.DragStartRect; // 缩放撞上其他栅栏:回弹

        chrome.MoveTo(fence.Rect);
        RenderBackdrop();
        Store.Save(Fences);
        RearrangeAll();
    }

    private static void OnAutoOrganize()
    {
        if (_icons is null || _iconsHidden)
            return;

        // 扫描两个桌面目录(用户桌面 + 公共桌面),构建「文件名 → 类别」映射
        string userDesktop = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");
        string commonDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        IReadOnlyDictionary<string, IconCategory> map = AutoGroup.ScanDesktopFolders(userDesktop, commonDesktop);

        // 每类一个栅栏(已有同名则复用),按需新建
        Dictionary<IconCategory, Fence> targets = [];
        foreach ((IconCategory category, string name) in new[]
                 {
                     (IconCategory.App, AutoGroup.AppsFenceName),
                     (IconCategory.Folder, AutoGroup.FoldersFenceName),
                     (IconCategory.File, AutoGroup.FilesFenceName),
                 })
        {
            Fence? existing = Fences.FirstOrDefault(f => f.Name == name);
            targets[category] = existing ?? CreateFence(name);
        }

        // 游离图标按类别放进目标栅栏矩形内,交给重排引擎压紧分页
        DesktopIcon[] icons = _icons.GetAll();
        int moved = 0;
        foreach (DesktopIcon icon in icons)
        {
            if (Fences.Any(f => f.Rect.Contains(icon.Position)))
                continue; // 已收纳的不动

            IconCategory? category = AutoGroup.CategoryFor(icon.Label, map);
            if (category is null)
                continue; // 无法识别的标签保持游离

            Fence target = targets[category.Value];
            _icons.SetPosition(icon.Index, new Point(
                target.Rect.X + Packing.DefaultPadding,
                target.Rect.Y + Packing.DefaultPadding + Packing.DefaultTitleBarHeight));
            moved++;
        }

        if (moved > 0)
        {
            Store.Save(Fences);
            RenderBackdrop();
            RearrangeAll();
        }

        Console.WriteLine($"[一键整理] 已分类 {moved} 个游离图标(应用/文件夹/文件)");
    }

    /// <summary>创建并挂载一个新栅栏,位置自动避开现有栅栏。</summary>
    private static Fence CreateFence(string name)
    {
        var fence = new Fence
        {
            Id = Guid.NewGuid(),
            Name = name,
            Rect = FindNewFenceRect(),
        };
        Fences.Add(fence);
        CreateChrome(fence);
        return fence;
    }

    private static void OnNewFence()
    {
        Fence fence = CreateFence($"栅栏 {Fences.Count + 1}");
        RenderBackdrop();
        Store.Save(Fences);
        RearrangeAll(); // 框内图标立即收纳压紧分页(位置制:落进矩形即成员)
    }

    private static void OnPauseToggled()
    {
        _paused = !_paused;
        if (_tray is not null)
            _tray.Paused = _paused;
    }

    private static void OnSettings()
    {
        bool autostart = Autostart.IsEnabled();
        using var dialog = new SettingsDialog(_settings, autostart, SnapshotStore.HasSnapshot(), _settings.Theme);
        dialog.SnapshotSaveRequested += () =>
        {
            if (_icons is null)
                return;
            Dictionary<string, Point> positions = _icons.GetAll()
                .GroupBy(i => i.Label)
                .ToDictionary(g => g.Key, g => g.First().Position);
            SnapshotStore.Save(positions);
            System.Windows.Forms.MessageBox.Show(
                dialog, $"已备份 {positions.Count} 个图标位置。", "快照",
                System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
        };
        dialog.SnapshotRestoreRequested += () =>
        {
            if (_icons is null || _iconsHidden)
                return;
            if (!SnapshotStore.TryLoad(out Dictionary<string, Point> positions))
            {
                System.Windows.Forms.MessageBox.Show(
                    dialog, "没有可用的快照。", "快照",
                    System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
                return;
            }

            int restored = 0;
            foreach (DesktopIcon icon in _icons.GetAll())
            {
                if (positions.TryGetValue(icon.Label, out Point target) && icon.Position != target)
                {
                    _icons.SetPosition(icon.Index, target);
                    restored++;
                }
            }

            System.Windows.Forms.MessageBox.Show(
                dialog, $"已按快照还原 {restored} 个图标位置。", "快照",
                System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return;

        // 应用设置
        bool themeChanged = _settings.Theme != dialog.SelectedTheme;
        _settings.Theme = dialog.SelectedTheme;
        _settings.HideIconsOnDoubleClick = dialog.HideIconsOnDoubleClick;
        SettingsStore.Save(_settings);

        if (dialog.AutostartEnabled != autostart)
        {
            try
            {
                Autostart.SetEnabled(dialog.AutostartEnabled);
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine($"开机自启设置失败:{ex.Message}");
            }
        }

        if (themeChanged)
        {
            if (_backdrop is not null)
                _backdrop.Theme = _settings.Theme;
            foreach (FenceChromeWindow chrome in Chrome.Values)
                chrome.Theme = _settings.Theme;
            RenderBackdrop();
        }
    }

    private static void OnExit()
    {
        if (_exiting)
            return;
        _exiting = true;

        // 可靠退出:模态窗口(设置/输入框)打开时 PostQuitMessage 会被模态循环吞掉,
        // 导致"点退出没反应"。所以保存现场后直接结束进程,不依赖消息循环。
        TryRestoreHiddenIcons();
        try
        {
            Store.Save(Fences);
        }
        catch (IOException)
        {
        }

        try
        {
            _tray?.Dispose();
        }
        catch
        {
        }

        Environment.Exit(0);
    }

    /// <summary>崩溃兜底:尽力恢复现场后立刻退出,不留无法关闭的托盘与残影。</summary>
    private static void HandleFatal(Exception? ex)
    {
        Console.WriteLine($"[fatal] {ex}");
        TryRestoreHiddenIcons();
        TryCleanup();
        Environment.Exit(1);
    }

    private static void TryRestoreHiddenIcons()
    {
        try
        {
            if (_iconsHidden && _icons is not null && _savedPositions is not null)
            {
                foreach ((int index, Point position) in _savedPositions)
                    _icons.SetPosition(index, position);
            }
        }
        catch
        {
            // 崩溃兜底不再抛
        }
    }

    private static void TryCleanup()
    {
        try
        {
            _tray?.Dispose();
        }
        catch
        {
            // 崩溃兜底不再抛
        }
    }

    private static void OnDelete(FenceChromeWindow chrome)
    {
        Fence fence = chrome.FenceRef;
        chrome.Dispose();
        Chrome.Remove(fence.Id);
        Fences.Remove(fence);
        RenderBackdrop();
        Store.Save(Fences);
    }

    private static void CreateChrome(Fence fence)
    {
        var chrome = new FenceChromeWindow(fence, _settings.Theme);
        chrome.Moving += OnMoving;
        chrome.MoveCompleted += OnMoveCompleted;
        chrome.Resizing += OnResizing;
        chrome.ResizeCompleted += OnResizeCompleted;
        chrome.Renamed += (_, _) => Store.Save(Fences);
        chrome.SortModeToggled += OnSortModeToggled;
        chrome.DeleteRequested += OnDelete;
        Chrome[fence.Id] = chrome;
    }

    private static void OnSortModeToggled(FenceChromeWindow chrome)
    {
        Fence fence = chrome.FenceRef;
        fence.SortMode = fence.SortMode == FenceSortMode.EntryOrder ? FenceSortMode.Name : FenceSortMode.EntryOrder;
        Store.Save(Fences);
        RearrangeAll();
    }

    /// <summary>双击桌面空白:全部图标移出屏幕暂存(栅栏框保留);再次双击原位恢复。</summary>
    private static void OnDesktopDoubleClicked(int x, int y)
    {
        if (_icons is null || _exiting || !_settings.HideIconsOnDoubleClick)
            return;

        if (!_iconsHidden)
        {
            DesktopIcon[] icons = _icons.GetAll();
            _savedPositions = icons.Select(i => (i.Index, i.Position)).ToList();
            foreach (DesktopIcon icon in icons)
                _icons.SetPosition(icon.Index, new Point(-32000, -32000));
            _iconsHidden = true;
            Console.WriteLine($"[双击隐藏] 已隐藏 {icons.Length} 个图标,再次双击桌面空白恢复");
        }
        else
        {
            if (_savedPositions is not null)
            {
                foreach ((int index, Point position) in _savedPositions)
                    _icons.SetPosition(index, position);
            }

            _iconsHidden = false;
            _savedPositions = null;
            Console.WriteLine("[双击隐藏] 图标已恢复原位");
        }
    }

    private static Rect FindNewFenceRect()
    {
        const int margin = 16;
        const int step = 40;
        for (int y = margin; y + NewFenceHeight <= _screen.Height - margin; y += step)
        {
            for (int x = margin; x + NewFenceWidth <= _screen.Width - margin; x += step)
            {
                var candidate = new Rect(x, y, NewFenceWidth, NewFenceHeight);
                if (!Fences.Any(f => f.Rect.Intersects(candidate)))
                    return candidate;
            }
        }

        return new Rect(
            (_screen.Width - NewFenceWidth) / 2,
            (_screen.Height - NewFenceHeight) / 2,
            NewFenceWidth, NewFenceHeight);
    }

    private static void RenderBackdrop()
    {
        if (_backdrop is not null)
            _backdrop.Render(Fences);
    }
}
