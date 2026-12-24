using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DeskFence.Core;

namespace DeskFence.Platform.Windows;

/// <summary>
/// Explorer 桌面图标列表(SysListView32)的跨进程读写。
/// LVM 消息涉及的缓冲区必须位于 Explorer 进程内存中,因此走 VirtualAllocEx + Read/WriteProcessMemory(经典手法)。
/// </summary>
public sealed class DesktopIconList : IDisposable
{
    private const int MaxLabelChars = 260;
    private const uint AllocType = NativeMethods.MEM_COMMIT | NativeMethods.MEM_RESERVE;

    private readonly IntPtr _listView;
    private readonly IntPtr _process;
    private readonly IntPtr _remoteItemText; // LVITEMW + 文本缓冲
    private readonly IntPtr _remotePoint;
    private readonly int _lvItemSize;
    private bool _disposed;

    public DesktopIconList(IntPtr listView)
    {
        if (listView == IntPtr.Zero)
            throw new ArgumentException("桌面图标列表句柄为空:Explorer 桌面尚未就绪。", nameof(listView));

        _listView = listView;
        _lvItemSize = Marshal.SizeOf<NativeMethods.LVITEMW>();
        int pointSize = Marshal.SizeOf<NativeMethods.POINT>();

        NativeMethods.GetWindowThreadProcessId(listView, out uint pid);
        _process = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_VM_OPERATION | NativeMethods.PROCESS_VM_READ | NativeMethods.PROCESS_VM_WRITE,
            bInheritHandle: false, pid);
        if (_process == IntPtr.Zero)
            throw new Win32Exception("无法打开 Explorer 进程(VirtualAllocEx 需要此句柄)。");

        _remoteItemText = NativeMethods.VirtualAllocEx(_process, IntPtr.Zero,
            (IntPtr)(_lvItemSize + MaxLabelChars * 2), AllocType, NativeMethods.PAGE_READWRITE);
        _remotePoint = NativeMethods.VirtualAllocEx(_process, IntPtr.Zero,
            (IntPtr)pointSize, AllocType, NativeMethods.PAGE_READWRITE);
        if (_remoteItemText == IntPtr.Zero || _remotePoint == IntPtr.Zero)
        {
            Dispose();
            throw new Win32Exception("在 Explorer 进程中分配远程内存失败。");
        }
    }

    /// <summary>底层 SysListView32 句柄,用于检测 Explorer 重启(句柄变化即需重建)。</summary>
    public IntPtr ListViewHandle => _listView;

    public int Count =>
        (int)NativeMethods.SendMessage(_listView, NativeMethods.LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);

    /// <summary>图标网格单元尺寸(压紧排列的对齐依据)。</summary>
    public Size GetSpacing()
    {
        uint packed = (uint)NativeMethods.SendMessage(_listView, NativeMethods.LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero);
        if (packed != 0)
            return new Size((short)(packed & 0xFFFF), (short)((packed >> 16) & 0xFFFF));

        // Win10 桌面 SysListView32 对 LVM_GETITEMSPACING 实测返回 0,退回系统图标间距参数
        int cx = 0;
        int cy = 0;
        _ = NativeMethods.SystemParametersInfoW(NativeMethods.SPI_ICONHORIZONTALSPACING, 0, ref cx, 0);
        _ = NativeMethods.SystemParametersInfoW(NativeMethods.SPI_ICONVERTICALSPACING, 0, ref cy, 0);
        return cx > 0 && cy > 0 ? new Size(cx, cy) : new Size(76, 94);
    }

    /// <summary>枚举全部桌面图标(序号、标签、当前位置)。低频路径(整理/快照)。</summary>
    public DesktopIcon[] GetAll()
    {
        int count = Count;
        var icons = new DesktopIcon[count];
        for (int i = 0; i < count; i++)
            icons[i] = new DesktopIcon(i, GetLabel(i), GetPosition(i));
        return icons;
    }

    /// <summary>只读位置、不读标签(轮询热路径:避免每个图标跨进程读文本)。Label 为空。</summary>
    public DesktopIcon[] GetPositions()
    {
        int count = Count;
        var icons = new DesktopIcon[count];
        for (int i = 0; i < count; i++)
            icons[i] = new DesktopIcon(i, string.Empty, GetPosition(i));
        return icons;
    }

    public void SetPosition(int index, Point position)
    {
        IntPtr lparam = (IntPtr)((uint)(ushort)position.X | ((uint)(ushort)position.Y << 16));
        NativeMethods.SendMessage(_listView, NativeMethods.LVM_SETITEMPOSITION, (IntPtr)index, lparam);
    }

    private Point GetPosition(int index)
    {
        NativeMethods.SendMessage(_listView, NativeMethods.LVM_GETITEMPOSITION, (IntPtr)index, _remotePoint);

        var buffer = new byte[Marshal.SizeOf<NativeMethods.POINT>()];
        if (!NativeMethods.ReadProcessMemory(_process, _remotePoint, buffer, (IntPtr)buffer.Length, out _))
            throw new Win32Exception($"读取图标 {index} 位置失败。");
        return new Point(BitConverter.ToInt32(buffer, 0), BitConverter.ToInt32(buffer, 4));
    }

    /// <summary>读取单个图标的标签(按需:名称排序/整理等低频路径)。</summary>
    public string GetLabel(int index)
    {
        var item = new NativeMethods.LVITEMW
        {
            mask = NativeMethods.LVIF_TEXT,
            iItem = index,
            iSubItem = 0,
            pszText = IntPtr.Add(_remoteItemText, _lvItemSize),
            cchTextMax = MaxLabelChars,
        };

        WriteRemote(_remoteItemText, MarshalToBytes(item));
        int chars = (int)NativeMethods.SendMessage(_listView, NativeMethods.LVM_GETITEMTEXTW, (IntPtr)index, _remoteItemText);
        if (chars <= 0)
            return string.Empty;

        var textBuffer = new byte[chars * 2];
        NativeMethods.ReadProcessMemory(_process, IntPtr.Add(_remoteItemText, _lvItemSize), textBuffer, (IntPtr)textBuffer.Length, out _);
        return Encoding.Unicode.GetString(textBuffer).TrimEnd('\0');
    }

    private static byte[] MarshalToBytes<T>(T structure) where T : struct
    {
        IntPtr local = Marshal.AllocHGlobal(Marshal.SizeOf<T>());
        try
        {
            Marshal.StructureToPtr(structure, local, fDeleteOld: false);
            var bytes = new byte[Marshal.SizeOf<T>()];
            Marshal.Copy(local, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Marshal.FreeHGlobal(local);
        }
    }

    private void WriteRemote(IntPtr remote, byte[] data)
    {
        if (!NativeMethods.WriteProcessMemory(_process, remote, data, (IntPtr)data.Length, out _))
            throw new Win32Exception("写入 Explorer 进程内存失败。");
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_remoteItemText != IntPtr.Zero)
            NativeMethods.VirtualFreeEx(_process, _remoteItemText, IntPtr.Zero, NativeMethods.MEM_RELEASE);
        if (_remotePoint != IntPtr.Zero)
            NativeMethods.VirtualFreeEx(_process, _remotePoint, IntPtr.Zero, NativeMethods.MEM_RELEASE);
        if (_process != IntPtr.Zero)
            NativeMethods.CloseHandle(_process);
    }
}
