namespace DeskFence.Core;

/// <summary>栅栏:桌面上一个带标题的矩形区域。成员归属由位置决定(位置制),本类型只保存矩形与标题。</summary>
public sealed class Fence
{
    public required Guid Id { get; init; }

    public required string Name { get; set; }

    public Rect Rect { get; set; }
}
