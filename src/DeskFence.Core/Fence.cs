using System.Text.Json.Serialization;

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

    /// <summary>当前显示页(0 起)。运行态,不持久化——重启回到第一页。</summary>
    [JsonIgnore]
    public int CurrentPage { get; set; }

    /// <summary>总页数(由排列引擎根据成员数与容量计算)。运行态,不持久化。</summary>
    [JsonIgnore]
    public int TotalPages { get; set; } = 1;

    /// <summary>超出栅栏容量、保持原位未排入的成员数。运行态,由排列引擎每轮更新。</summary>
    [JsonIgnore]
    public int OverflowCount { get; set; }

    /// <summary>矩形内成员数(空态引导文案用)。运行态,由排列引擎每轮更新。</summary>
    [JsonIgnore]
    public int MemberCount { get; set; }

    /// <summary>栅栏色调(null=默认夜蓝;Blue/Green/Purple/Orange/Red/Teal)。</summary>
    public string? Tint { get; set; }
}
