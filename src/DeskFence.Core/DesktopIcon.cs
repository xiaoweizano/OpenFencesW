namespace DeskFence.Core;

/// <summary>桌面图标的快照。<see cref="Index"/> 是宿主列表中的序号,每次枚举都可能变化,不在会话之间复用。</summary>
public readonly record struct DesktopIcon(int Index, string Label, Point Position);
