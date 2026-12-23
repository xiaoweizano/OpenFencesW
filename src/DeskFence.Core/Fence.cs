namespace DeskFence.Core;

/// <summary>Fence 内成员的排序方式。</summary>
public enum FenceSortMode
{
    /// <summary>按进入顺序(位置制下即当前位置,行优先)。</summary>
    EntryOrder,

    /// <summary>按标签名称(当前区域文化,不区分层面的简单字典序)。</summary>
    Name,
}

/// <summary>栅栏:桌面上一个带标题的矩形区域。成员归属由位置决定(位置制),本类型只保存矩形与标题。</summary>
public sealed class Fence
{
    public required Guid Id { get; init; }

    public required string Name { get; set; }

    public Rect Rect { get; set; }

    public FenceSortMode SortMode { get; set; } = FenceSortMode.EntryOrder;
}
