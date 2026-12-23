using System.IO;

namespace DeskFence.Core;

public enum IconCategory
{
    App,
    Folder,
    File,
}

/// <summary>
/// 一键整理的图标分类:扫描桌面文件夹,按文件类型归类(快捷方式→应用,目录→文件夹,其余→文件)。
/// </summary>
public static class AutoGroup
{
    public const string AppsFenceName = "应用";
    public const string FoldersFenceName = "文件夹";
    public const string FilesFenceName = "文件";

    /// <summary>扫描桌面目录,产出「文件名 → 类别」映射。多个目录时后者覆盖前者。</summary>
    public static IReadOnlyDictionary<string, IconCategory> ScanDesktopFolders(params string[] directories)
    {
        var map = new Dictionary<string, IconCategory>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in directories)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (FileSystemInfo item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                map[item.Name] = item is DirectoryInfo
                    ? IconCategory.Folder
                    : item.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        ? IconCategory.App
                        : IconCategory.File;
            }
        }

        return map;
    }

    /// <summary>
    /// 把列表标签匹配到类别。匹配顺序:精确文件名 → 补 .lnk → 去掉「 - 快捷方式」后缀再试。
    /// 匹配不到返回 null(该图标保持游离)。
    /// </summary>
    public static IconCategory? CategoryFor(string label, IReadOnlyDictionary<string, IconCategory> map)
    {
        if (map.TryGetValue(label, out IconCategory direct))
            return direct;

        if (map.TryGetValue(label + ".lnk", out IconCategory asLnk))
            return asLnk;

        const string ShortcutSuffix = " - 快捷方式";
        if (label.EndsWith(ShortcutSuffix, StringComparison.Ordinal))
        {
            string bare = label[..^ShortcutSuffix.Length];
            if (map.TryGetValue(bare, out IconCategory bareDirect))
                return bareDirect;
            if (map.TryGetValue(bare + ".lnk", out IconCategory bareLnk))
                return bareLnk;
        }

        return null;
    }
}
