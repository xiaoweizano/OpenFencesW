using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskFence.Core;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>应用级设置(config.json)。</summary>
public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>双击桌面空白隐藏全部图标。默认关闭——惊喜功能放在默认路径上会吓到用户(评审 F5)。</summary>
    public bool HideIconsOnDoubleClick { get; set; }
}

/// <summary>应用设置持久化(%APPDATA%\DeskFence\config.json)。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public SettingsStore(string? directory = null)
    {
        directory ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DeskFence");
        _ = Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "config.json");
    }

    public AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonOptions));
}

/// <summary>图标布局快照:标签 → 屏幕位置。还原时按标签匹配当前图标。</summary>
public sealed class IconSnapshot
{
    public Dictionary<string, Point> Positions { get; set; } = [];
}

/// <summary>快照持久化(snapshot.json):备份/还原整个桌面图标布局。</summary>
public sealed class SnapshotStore(string? directory = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _path = Path.Combine(
        directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DeskFence"),
        "snapshot.json");

    /// <summary>是否存在快照文件(设置窗口据此启用还原按钮)。</summary>
    public bool HasSnapshot() => File.Exists(_path);

    /// <summary>备份当前布局(覆盖上次快照)。</summary>
    public void Save(Dictionary<string, Point> positions) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(new IconSnapshot { Positions = positions }, JsonOptions));

    public bool TryLoad(out Dictionary<string, Point> positions)
    {
        positions = [];
        if (!File.Exists(_path))
            return false;

        try
        {
            var snapshot = JsonSerializer.Deserialize<IconSnapshot>(File.ReadAllText(_path), JsonOptions);
            if (snapshot is null)
                return false;
            positions = snapshot.Positions;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return false;
        }
    }
}
