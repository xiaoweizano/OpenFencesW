using DeskFence.Core;
using DeskFence.Platform.Windows;

namespace DeskFence.App;

/// <summary>
/// MVP 装配:背景框 + 标题栏交互 + 托盘 + 轮询重排 + fences.json 持久化。
/// 所有 Win32 窗口操作都发生在主线程(消息循环),跨线程问题无从产生。
/// </summary>
internal static class Program
{
    private const int NewFenceWidth = 480;
    private const int NewFenceHeight = 320;

    private static readonly FenceStore Store = new();
    private static readonly List<Fence> Fences = [];
    private static readonly Dictionary<Guid, FenceChromeWindow> Chrome = new();

    private static DesktopIconList? _icons;
    private static BackdropWindow? _backdrop;
    private static TrayIcon? _tray;
    private static MessageWindow? _messageWindow;
    private static bool _paused;
    private static bool _exiting;
    private static Size _screen;
    private static Size _cell;

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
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
        foreach (Fence fence in Fences)
            CreateChrome(fence);
        RenderBackdrop();

        _tray = new TrayIcon();
        _tray.NewFenceRequested += OnNewFence;
        _tray.PauseToggled += OnPauseToggled;
        _tray.ExitRequested += OnExit;

        _messageWindow = new MessageWindow();
        _messageWindow.StartTimer(500);
        _messageWindow.TimerTick += OnTimerTick;

        Console.WriteLine("DeskFence 运行中:托盘菜单可新建栅栏;拖动标题栏移动,右键重命名/删除。");
        BackdropWindow.RunMessageLoop();

        foreach (FenceChromeWindow chrome in Chrome.Values)
            chrome.Dispose();
        _backdrop.Dispose();
        _tray.Dispose();
        _messageWindow.Dispose();
        _icons.Dispose();
        return 0;
    }

    private static void OnTimerTick()
    {
        if (_paused || _exiting)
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

        _backdrop?.Dispose();
        _backdrop = BackdropWindow.CreateAndShow();
        RenderBackdrop();
    }

    /// <summary>位置制核心循环:每个 Fence 收纳框内成员并压紧排列,只写有变化的图标位置。</summary>
    private static void RearrangeAll()
    {
        if (_icons is null)
            return;

        DesktopIcon[] icons = _icons.GetAll();
        foreach (Fence fence in Fences)
        {
            if (Chrome.TryGetValue(fence.Id, out FenceChromeWindow? chrome) && chrome.IsDragging)
                continue;

            List<DesktopIcon> members = icons
                .Where(i => fence.Rect.Contains(i.Position))
                .OrderBy(i => i.Position.Y)
                .ThenBy(i => i.Position.X)
                .ToList();

            Packing.Result result = Packing.Arrange(fence.Rect, _cell, members);
            foreach (Packing.Placement placement in result.Placements)
            {
                DesktopIcon icon = members.Single(m => m.Index == placement.IconIndex);
                if (icon.Position != placement.Position)
                    _icons.SetPosition(placement.IconIndex, placement.Position);
            }
        }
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

    private static void OnNewFence()
    {
        var fence = new Fence
        {
            Id = Guid.NewGuid(),
            Name = $"栅栏 {Fences.Count + 1}",
            Rect = FindNewFenceRect(),
        };
        Fences.Add(fence);
        CreateChrome(fence);
        RenderBackdrop();
        Store.Save(Fences);
        AcquireIcons(fence);
    }

    private static void OnPauseToggled()
    {
        _paused = !_paused;
        if (_tray is not null)
            _tray.Paused = _paused;
    }

    private static void OnExit()
    {
        _exiting = true;
        Store.Save(Fences);
        BackdropWindow.QuitMessageLoop();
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
        var chrome = new FenceChromeWindow(fence);
        chrome.Moving += OnMoving;
        chrome.MoveCompleted += OnMoveCompleted;
        chrome.Renamed += (_, _) => Store.Save(Fences);
        chrome.DeleteRequested += OnDelete;
        Chrome[fence.Id] = chrome;
    }

    /// <summary>新建 Fence 时收纳框内图标;放不下的溢出图标让位推到最近空位。</summary>
    private static void AcquireIcons(Fence fence)
    {
        if (_icons is null)
            return;

        DesktopIcon[] icons = _icons.GetAll();
        List<DesktopIcon> members = icons
            .Where(i => fence.Rect.Contains(i.Position))
            .OrderBy(i => i.Position.Y)
            .ThenBy(i => i.Position.X)
            .ToList();

        Packing.Result result = Packing.Arrange(fence.Rect, _cell, members);
        foreach (Packing.Placement placement in result.Placements)
        {
            DesktopIcon icon = members.Single(m => m.Index == placement.IconIndex);
            if (icon.Position != placement.Position)
                _icons.SetPosition(placement.IconIndex, placement.Position);
        }

        // 溢出图标让位:每让出一个就更新本地快照,避免后续图标重复选中同一空位
        var snapshot = icons.ToList();
        foreach (int overflowIndex in result.OverflowIndices)
        {
            DesktopIcon icon = snapshot.Single(m => m.Index == overflowIndex);
            Point? spot = FenceEngine.FindFreeSpot(snapshot, Fences, _cell, _screen, icon.Position);
            if (spot is Point target)
            {
                _icons.SetPosition(overflowIndex, target);
                snapshot[snapshot.IndexOf(icon)] = icon with { Position = target };
            }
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
