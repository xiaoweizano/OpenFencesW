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
    private static List<(int Index, Point Position)>? _savedPositionsBeforeTest;
    private static List<(int Index, Point Position)>? _selftestAfter;
    private static bool _creatingFence;
    private static Point _creatingStart;
    private static Rect? _selectionRect;
    private static long _lastSelectionRender;
    private static bool _altState;

    private enum DragState
    {
        Idle,
        Pressed,
        Released,
    }

    private static DragState _dragState = DragState.Idle;
    private static Point _dragStart;
    private static Point _dragCurrent;
    private static Size _screen;
    private static Size _cell;
    private static Point _gridOrigin;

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
        _gridOrigin = ComputeGridOrigin(_icons.GetAll(), _cell);

        _backdrop = BackdropWindow.CreateAndShow();
        _backdrop.Theme = _settings.Theme;
        foreach (Fence fence in Fences)
            CreateChrome(fence);
        RenderBackdrop();

        _tray = new TrayIcon();
        _tray.NewFenceRequested += OnNewFence;
        _tray.AutoOrganizeRequested += OnAutoOrganize;
        _tray.ToggleHideIconsRequested += () => OnDesktopDoubleClicked(0, 0);
        _tray.PauseToggled += OnPauseToggled;
        _tray.SettingsRequested += OnSettings;
        _tray.ExitRequested += OnExit;
        _tray.DeleteFencesRequested += () => Fences.Select(f => (f.Id, f.Name)).ToList();
        _tray.DeleteFenceRequested += OnDeleteFenceById;

        _messageWindow = new MessageWindow();
        _messageWindow.StartTimer(1, 300);
        _messageWindow.TimerTick += OnTimerTick;
        _messageWindow.CustomPosted += OnCustomPosted;
        _messageWindow.HotKeyPressed += OnHotKey;
        bool hotkeyOrganize = _messageWindow.RegisterHotKey(1, 0x0003 /* Ctrl+Alt */, 0x4F /* O */);
        bool hotkeyHide = _messageWindow.RegisterHotKey(2, 0x0003 /* Ctrl+Alt */, 0x48 /* H */);
        Console.WriteLine($"[热键] Ctrl+Alt+O 整理={hotkeyOrganize} Ctrl+Alt+H 隐藏/恢复={hotkeyHide}");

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

        if (Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST") == "delete")
        {
            Console.WriteLine("[selftest] 删除自测:1.2 秒后建栅栏并删除,验证窗口销毁/清单清理/json 清理");
            _messageWindow.StartTimer(4, 1200);
        }

        if (Environment.GetEnvironmentVariable("DESKFENCE_SELFTEST") == "chromemenu")
        {
            Console.WriteLine("[selftest] 标题条右键菜单自测:1.5 秒后向标题条投递右键,1 秒后统计 WinForms 弹层窗口");
            _messageWindow.StartTimer(4, 1500);
        }

        try
        {
            _mouseHook = new GlobalMouseHook();
            // 钩子回调有超时限制(~300ms),里面只允许"记坐标 + 投递消息",重活(重绘/建栅栏/弹窗)全在主循环
            _mouseHook.DesktopDoubleClicked += (x, y) => OnDesktopDoubleClicked(x, y);
            _mouseHook.LeftButtonDown += (x, y) =>
            {
                _dragState = DragState.Pressed;
                _dragStart = new Point(x, y);
                _dragCurrent = _dragStart;
                _messageWindow?.PostCustom(1);
            };
            _mouseHook.LeftButtonMove += (x, y) =>
            {
                if (_dragState != DragState.Pressed)
                    return;
                _dragCurrent = new Point(x, y);
                _messageWindow?.PostCustom(1);
            };
            _mouseHook.LeftButtonUp += (x, y) =>
            {
                if (_dragState != DragState.Pressed)
                    return;
                _dragState = DragState.Released;
                _dragCurrent = new Point(x, y);
                _messageWindow?.PostCustom(1);
            };
        }
        catch (Win32Exception ex)
        {
            Console.WriteLine($"鼠标钩子不可用(双击隐藏/拖动建栅栏失效):{ex.Message}");
            _tray?.ShowBalloon("鼠标钩子安装失败:双击隐藏与拖动建栅栏不可用(其他功能正常)。");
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
        // Alt 编辑态:按住 Alt 所有栅栏整体浮现为可编辑对象(每 tick 查询,500ms 延迟可接受)
        if (timerId == 1)
        {
            bool altDown = DesktopShell.IsAltDown();
            if (altDown != _altState)
            {
                _altState = altDown;
                foreach (FenceChromeWindow chrome in Chrome.Values)
                    chrome.EditMode = altDown;
            }
        }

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

            if (mode == "delete")
            {
                Fence fence = CreateFence("待删栅栏");
                RenderBackdrop();
                Store.Save(Fences);
                FenceChromeWindow chrome = Chrome[fence.Id];
                IntPtr hwnd = chrome.WindowHandle;
                int before = Fences.Count;
                OnDelete(chrome);
                Console.WriteLine($"[selftest] 建后栅栏数={before};删除后 Chrome={Chrome.Count},Fences={Fences.Count},窗口存活={DesktopShell.IsWindowAlive(hwnd)},json={Store.Load().Count}");
                OnExit();
                return;
            }

            if (mode == "chromemenu")
            {
                if (_icons is null)
                    return;
                Fence fence = Fences.Count > 0 ? Fences[0] : CreateFence("菜单测试栅栏");
                FenceChromeWindow chrome = Chrome[fence.Id];
                Console.WriteLine($"[selftest] 向「{fence.Name}」标题条(60,14)投递右键消息");
                DesktopShell.PostRightClick(chrome.WindowHandle, 60, 14);
                _savedPositionsBeforeTest = null;
                _messageWindow?.StartTimer(3, 1000);
                return;
            }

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
                Console.WriteLine($"[selftest] 已塞入 {moved} 个图标;栅栏内 = {inFence},溢出 = {Fences[0].OverflowCount},容量 = {Packing.CapacityOf(Fences[0].Rect, _cell, _gridOrigin).Capacity}");
                _selftestAfter = after.Select(i => (i.Index, i.Position)).ToList();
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
            else if (mode == "chromemenu")
            {
                int popups = DesktopShell.CountWinFormsPopupWindows();
                Console.WriteLine($"[selftest] WinForms 弹层窗口数 = {popups}(>0 即右键菜单已弹出)");
                if (Fences.Count > 0 && Chrome.TryGetValue(Fences[0].Id, out FenceChromeWindow? c) && Fences[0].Name == "菜单测试栅栏")
                    OnDelete(c);
            }
            else if (mode == "paging" && Fences.Count > 0)
            {
                Console.WriteLine($"[selftest] 栅栏「{Fences[0].Name}」页数 = {Fences[0].TotalPages},当前页 = {Fences[0].CurrentPage + 1}");
                if (_selftestAfter is not null && _icons is not null)
                {
                    DesktopIcon[] now = _icons.GetAll();
                    var changedIcons = now.Where(i =>
                        _selftestAfter.First(s => s.Index == i.Index).Position != i.Position).ToList();
                    Console.WriteLine($"[selftest] 6 秒对比①:位置变化图标数 = {changedIcons.Count}");
                    foreach (DesktopIcon c in changedIcons)
                    {
                        Point before = _selftestAfter.First(s => s.Index == c.Index).Position;
                        Console.WriteLine($"[selftest]   变化 [{c.Index}]「{c.Label}」({before.X},{before.Y}) -> ({c.Position.X},{c.Position.Y})");
                    }

                    // 再等 5 秒做对比②:两段都无变化才是真稳态
                    _selftestAfter = now.Select(i => (i.Index, i.Position)).ToList();
                    _messageWindow?.StartTimer(5, 5000);
                    return;
                }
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

        if (timerId == 5) // 自测:第二次稳态对比后恢复并退出
        {
            _messageWindow?.StopTimer(5);
            if (_selftestAfter is not null && _icons is not null)
            {
                DesktopIcon[] now = _icons.GetAll();
                int changed = now.Count(i =>
                    _selftestAfter.First(s => s.Index == i.Index).Position != i.Position);
                Console.WriteLine($"[selftest] 5 秒对比②:位置变化图标数 = {changed}(0 = 真稳态)");
                _selftestAfter = null;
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
        _gridOrigin = ComputeGridOrigin(_icons.GetAll(), _cell);

        // Explorer 重启后列表窗口是新的(可见),隐藏状态清零
        _iconsHidden = false;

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

        // 热路径只读位置;标签仅在名称排序时按需读取(消除每 300ms 的跨进程读文本卡顿)
        DesktopIcon[] icons = _icons.GetPositions();
        foreach (Fence fence in Fences)
        {
            if (Chrome.TryGetValue(fence.Id, out FenceChromeWindow? chrome) && chrome.IsDragging)
                continue;

            // 全序 = 在场成员(矩形内)。排序键与列优先布局一致(先 X 后 Y),保证压紧结果下一轮不变(稳态)。
            IEnumerable<DesktopIcon> inside = icons.Where(i => fence.Rect.Contains(i.Position));
            List<DesktopIcon> members;
            if (fence.SortMode == FenceSortMode.Name)
            {
                members = inside
                    .Select(i => (icon: i, label: _icons.GetLabel(i.Index)))
                    .OrderBy(x => x.label, StringComparer.CurrentCulture)
                    .ThenBy(x => x.icon.Position.X).ThenBy(x => x.icon.Position.Y)
                    .Select(x => x.icon with { Label = x.label })
                    .ToList();
            }
            else
            {
                members = inside
                    .OrderBy(i => i.Position.X).ThenBy(i => i.Position.Y)
                    .ToList();
            }

            (_, _, int capacity) = Packing.CapacityOf(fence.Rect, _cell, _gridOrigin);
            fence.TotalPages = Math.Max(1, (members.Count + capacity - 1) / capacity);
            fence.CurrentPage = Math.Clamp(fence.CurrentPage, 0, fence.TotalPages - 1);
            fence.OverflowCount = Math.Max(0, members.Count - capacity);
            fence.MemberCount = members.Count;

            List<DesktopIcon> pageMembers = members
                .Skip(fence.CurrentPage * capacity)
                .Take(capacity)
                .ToList();

            Packing.Result result = Packing.Arrange(fence.Rect, _cell, pageMembers, _gridOrigin);
            foreach (Packing.Placement placement in result.Placements)
            {
                DesktopIcon icon = pageMembers.Single(m => m.Index == placement.IconIndex);
                if (icon.Position != placement.Position)
                    _icons.SetPosition(placement.IconIndex, placement.Position);
            }

            // 溢出成员:推到栅栏外最近的网格空位(离开矩形即游离,不再参与下轮;留在原位会与写入位重叠)
            if (members.Count > capacity)
            {
                var snapshot = icons.ToList();
                foreach (DesktopIcon icon in members.Skip(capacity))
                {
                    Point? spot = FenceEngine.FindFreeSpot(snapshot, Fences, _cell, _screen, icon.Position, _gridOrigin);
                    if (spot is Point target && icon.Position != target)
                    {
                        _icons.SetPosition(icon.Index, target);
                        int idx = snapshot.FindIndex(s => s.Index == icon.Index);
                        snapshot[idx] = icon with { Position = target };
                    }
                }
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
        {
            fence.Rect = chrome.DragStartRect; // 禁止重叠(见共识):撞上即回弹
            _tray?.ShowBalloon("栅栏不能与其他栅栏重叠,已回到原位。");
        }

        // F7 成员跟随(位置制承诺,ADR 0002/GLOSSARY):拖动前矩形内的成员按位移量平移。
        // 写入的任意坐标随后由 RearrangeAll 对齐系统网格(防 snap 振荡)。
        if (_icons is not null)
        {
            Rect start = chrome.DragStartRect;
            int dx = fence.Rect.X - start.X;
            int dy = fence.Rect.Y - start.Y;
            if (dx != 0 || dy != 0)
            {
                foreach (DesktopIcon icon in _icons.GetAll())
                {
                    if (start.Contains(icon.Position))
                        _icons.SetPosition(icon.Index, new Point(icon.Position.X + dx, icon.Position.Y + dy));
                }
            }
        }

        PushAwayLooseIcons(fence.Rect);
        chrome.MoveTo(fence.Rect);
        RenderBackdrop();
        Store.Save(Fences);
        RearrangeAll();
    }

    /// <summary>评审 F14 让位:把栅栏视觉矩形(上缘扩一行,含标题条上方)压到的游离图标推到最近空网格位。</summary>
    private static void PushAwayLooseIcons(Rect fenceRect)
    {
        if (_icons is null)
            return;

        var visual = new Rect(fenceRect.X, fenceRect.Y - _cell.Height, fenceRect.Width, fenceRect.Height + _cell.Height);
        DesktopIcon[] icons = _icons.GetAll();
        var snapshot = icons.ToList();
        foreach (DesktopIcon icon in icons)
        {
            if (!visual.Contains(icon.Position))
                continue;
            if (Fences.Any(f => f.Rect.Contains(icon.Position)))
                continue; // 成员由压紧处理,只推游离
            Point? spot = FenceEngine.FindFreeSpot(snapshot, Fences, _cell, _screen, icon.Position, _gridOrigin);
            if (spot is Point target && icon.Position != target)
            {
                _icons.SetPosition(icon.Index, target);
                snapshot[snapshot.FindIndex(s => s.Index == icon.Index)] = icon with { Position = target };
            }
        }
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
        {
            fence.Rect = chrome.DragStartRect; // 缩放撞上其他栅栏:回弹
            _tray?.ShowBalloon("栅栏不能与其他栅栏重叠,已回到原大小。");
        }

        PushAwayLooseIcons(fence.Rect);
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

        // 先统计:哪些游离图标将被整理、各多少个(F4:moved==0 时不建栅栏,结果可见)
        DesktopIcon[] icons = _icons.GetAll();
        var plan = new List<(DesktopIcon icon, IconCategory category)>();
        int unmatched = 0;
        foreach (DesktopIcon icon in icons)
        {
            if (Fences.Any(f => f.Rect.Contains(icon.Position)))
                continue; // 已收纳的不动

            IconCategory? category = AutoGroup.CategoryFor(icon.Label, map);
            if (category is null)
            {
                unmatched++;
                continue; // 无法识别的标签保持游离
            }

            plan.Add((icon, category.Value));
        }

        if (plan.Count == 0)
        {
            _tray?.ShowBalloon(unmatched > 0
                ? $"没有需要整理的游离图标({unmatched} 个无法识别类型,保持原位)。"
                : "没有需要整理的游离图标。");
            return;
        }

        int apps = plan.Count(p => p.category == IconCategory.App);
        int folders = plan.Count(p => p.category == IconCategory.Folder);
        int files = plan.Count(p => p.category == IconCategory.File);
        int newFences = new[] { AutoGroup.AppsFenceName, AutoGroup.FoldersFenceName, AutoGroup.FilesFenceName }
            .Count(n => !Fences.Any(f => f.Name == n));

        // 报价确认制(评审问题 3):先预告将要发生什么,确认后才执行
        string offer =
            $"将收纳 {plan.Count} 个游离图标:\n应用 {apps} / 文件夹 {folders} / 文件 {files}\n" +
            (newFences > 0 ? $"并新建 {newFences} 个栅栏(应用 / 文件夹 / 文件)\n" : string.Empty) +
            (unmatched > 0 ? $"无法识别 {unmatched} 个(保持原位)\n" : string.Empty) +
            "\n整理前自动备份当前布局,可在 设置→快照 还原。\n确认整理?";
        var answer = System.Windows.Forms.MessageBox.Show(offer, "一键整理",
            System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question);
        if (answer != System.Windows.Forms.DialogResult.Yes)
            return;

        // F18:整理前自动备份当前布局(可回退)
        SnapshotStore.Save(icons.ToDictionary(i => i.Label, i => i.Position));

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

        // 游离图标按类别放进目标栅栏矩形内,交给重排引擎压紧
        foreach ((DesktopIcon icon, IconCategory category) in plan)
        {
            Fence target = targets[category];
            _icons.SetPosition(icon.Index, new Point(
                target.Rect.X + Packing.DefaultPadding,
                target.Rect.Y + Packing.DefaultPadding + Packing.DefaultTitleBarHeight));
        }

        Store.Save(Fences);
        RenderBackdrop();
        RearrangeAll();

        string report = $"已收纳 {plan.Count} 个图标(应用 {apps} / 文件夹 {folders} / 文件 {files})。整理前布局已自动备份,可在 设置→快照 还原。";
        _tray?.ShowBalloon(report);
        Console.WriteLine($"[一键整理] {report} 未识别 {unmatched} 个保持原位");
    }

    /// <summary>创建并挂载一个新栅栏;rect 为空时位置自动避开现有栅栏。</summary>
    private static Fence CreateFence(string name, Rect? rect = null)
    {
        var fence = new Fence
        {
            Id = Guid.NewGuid(),
            Name = name,
            Rect = rect ?? FindNewFenceRect(),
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
        RearrangeAll(); // 框内图标立即收纳压紧(位置制:落进矩形即成员)
        PromptNaming(fence);
    }

    /// <summary>新建后弹出重命名对话框(定位在栅栏标题条旁,焦点可靠)。</summary>
    private static void PromptNaming(Fence fence)
    {
        if (Chrome.TryGetValue(fence.Id, out FenceChromeWindow? chrome))
            chrome.BeginRename();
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
            if (_iconsHidden && _icons is not null)
            {
                DesktopShell.SetDesktopIconsVisible(_icons.ListViewHandle, true);
                _iconsHidden = false;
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
        int members = fence.MemberCount;
        chrome.Dispose();
        Chrome.Remove(fence.Id);
        Fences.Remove(fence);
        RenderBackdrop();
        Store.Save(Fences);
        _tray?.ShowBalloon(members > 0
            ? $"栅栏「{fence.Name}」已删除,{members} 个图标保留在原位。"
            : $"栅栏「{fence.Name}」已删除。");
    }

    /// <summary>托盘"删除栅栏"子菜单入口:按 Id 删除(重名栅栏不会删错)。</summary>
    private static void OnDeleteFenceById(Guid id)
    {
        Fence? fence = Fences.FirstOrDefault(f => f.Id == id);
        if (fence is not null && Chrome.TryGetValue(id, out FenceChromeWindow? chrome))
            OnDelete(chrome);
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
        chrome.TintChanged += (_, _) =>
        {
            Store.Save(Fences);
            RenderBackdrop();
        };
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

    /// <summary>消费钩子投递的拖动事件(主循环):预览与创建。钩子回调只记坐标,不做任何重活。</summary>
    private static void OnHotKey(int id)
    {
        if (id == 1)
            OnAutoOrganize();
        else if (id == 2)
            OnDesktopDoubleClicked(0, 0);
    }

    private static void OnCustomPosted(long id)
    {
        if (id != 1)
            return;

        switch (_dragState)
        {
            case DragState.Pressed:
                OnDesktopLeftDown(_dragStart.X, _dragStart.Y);
                ProcessDragPreview();
                break;
            case DragState.Released:
                ProcessDragPreview();
                OnDesktopLeftUp(_dragCurrent.X, _dragCurrent.Y);
                _dragState = DragState.Idle;
                break;
        }
    }

    /// <summary>拖动建栅栏:桌面空白处按下 → 拖出预览框 → 松手创建(与现有栅栏重叠则拒绝)。</summary>
    private static void OnDesktopLeftDown(int x, int y)
    {
        if (_exiting || _iconsHidden)
            return;
        if (_paused)
        {
            _tray?.ShowBalloon("DeskFence 已暂停,请在托盘菜单恢复后再创建栅栏。");
            return;
        }
        _creatingFence = true;
        _creatingStart = new Point(x, y);
        _selectionRect = null;
    }

    /// <summary>建栅栏最小尺寸:约 2×2 图标格——普通框选选图标不会误建(评审 F6)。</summary>
    private const int MinCreateSize = 150;

    private static void ProcessDragPreview()
    {
        if (!_creatingFence || _paused || _exiting)
            return;

        Rect rect = NormalizeRect(_creatingStart, _dragCurrent);
        if (rect.Width < 40 || rect.Height < 40)
            return;

        _selectionRect = rect;
        long now = Environment.TickCount64;
        if (now - _lastSelectionRender >= 30) // 节流:预览重绘 30ms 一次
        {
            _lastSelectionRender = now;
            RenderBackdrop();
        }
    }

    private static void OnDesktopLeftUp(int x, int y)
    {
        if (!_creatingFence)
            return;
        _creatingFence = false;
        _selectionRect = null;

        if (_paused || _icons is null)
        {
            RenderBackdrop();
            return;
        }

        Rect rect = NormalizeRect(_creatingStart, new Point(x, y));
        if (rect.Width < MinCreateSize || rect.Height < MinCreateSize)
        {
            RenderBackdrop(); // 太小:当作框选,不创建(评审 F6)
            return;
        }

        if (Fences.Any(f => f.Rect.Intersects(rect)))
        {
            _tray?.ShowBalloon("与现有栅栏重叠,未创建。请拖到空白区域。");
            RenderBackdrop();
            return;
        }

        _ = CreateFence($"栅栏 {Fences.Count + 1}", rect);
        RenderBackdrop();
        Store.Save(Fences);
        RearrangeAll(); // 位置制:框内图标立即收纳压紧
        Console.WriteLine($"[拖动建栅栏] 已在 ({rect.X},{rect.Y}) 创建 {rect.Width}x{rect.Height} 的栅栏");
        _tray?.ShowBalloon("栅栏已创建。右键标题条或点 ⋯ 可重命名/排序/删除。");
        PromptNaming(Fences[^1]);
    }

    private static Rect NormalizeRect(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    /// <summary>双击桌面空白:隐藏桌面图标列表窗口本身(Explorer 不允许图标停在屏幕外,隐藏窗口才是标准手法);再双击恢复。</summary>
    private static void OnDesktopDoubleClicked(int x, int y)
    {
        if (_icons is null || _exiting || !_settings.HideIconsOnDoubleClick)
            return;

        _iconsHidden = !_iconsHidden;
        DesktopShell.SetDesktopIconsVisible(_icons.ListViewHandle, !_iconsHidden);
        if (_iconsHidden)
        {
            _tray?.ShowBalloon("桌面图标已隐藏,再次双击桌面空白恢复。");
            Console.WriteLine("[双击隐藏] 图标已隐藏,再次双击桌面空白恢复");
        }
        else
        {
            Console.WriteLine("[双击隐藏] 图标已恢复");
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
            _backdrop.Render(Fences, _selectionRect);
    }

    /// <summary>
    /// 推出系统图标网格的相位:所有合法图标坐标满足 x ≡ originX (mod cellW)、y ≡ originY (mod cellH)。
    /// 取现有图标坐标模 spacing 的众数(大多数图标落在网格上),写位置时对齐它,避免 Explorer snap 引起轮询振荡。
    /// </summary>
    private static Point ComputeGridOrigin(IReadOnlyList<DesktopIcon> icons, Size cell)
    {
        if (icons.Count == 0 || cell.Width <= 0 || cell.Height <= 0)
            return default;

        int Mode(IEnumerable<int> values)
        {
            var counts = new Dictionary<int, int>();
            foreach (int v in values)
            {
                counts[v] = counts.TryGetValue(v, out int c) ? c + 1 : 1;
            }

            return counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        }

        int originX = Mode(icons.Select(i => ((i.Position.X % cell.Width) + cell.Width) % cell.Width));
        int originY = Mode(icons.Select(i => ((i.Position.Y % cell.Height) + cell.Height) % cell.Height));
        return new Point(originX, originY);
    }
}
