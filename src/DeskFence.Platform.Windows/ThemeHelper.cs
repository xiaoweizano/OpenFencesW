using System.Drawing;
using DeskFence.Core;
using Microsoft.Win32;

namespace DeskFence.Platform.Windows;

/// <summary>主题解析与栅栏配色。</summary>
public static class ThemeHelper
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>把 System 主题解析为实际明暗(Win10 深色模式检测:AppsUseLightTheme=0 为深色)。</summary>
    public static bool IsLight(AppTheme theme)
    {
        if (theme == AppTheme.Light)
            return true;
        if (theme == AppTheme.Dark)
            return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is not 0; // 缺省按浅色
        }
        catch (System.Security.SecurityException)
        {
            return true;
        }
    }

    /// <summary>栅栏各部位颜色。</summary>
    public sealed class Palette
    {
        public required Color FenceFill { get; init; }
        public required Color FenceBorder { get; init; }
        public required Color TitleBarFill { get; init; }
        public required Color TitleText { get; init; }
        public required Color EdgeHandle { get; init; }
    }

    public static Palette GetPalette(AppTheme theme)
    {
        if (IsLight(theme))
        {
            return new Palette
            {
                FenceFill = Color.FromArgb(150, 250, 250, 252),
                FenceBorder = Color.FromArgb(90, 255, 255, 255),
                TitleBarFill = Color.FromArgb(185, 246, 246, 250),
                TitleText = Color.FromArgb(230, 35, 35, 42),
                EdgeHandle = Color.FromArgb(70, 255, 255, 255),
            };
        }

        return new Palette
        {
            FenceFill = Color.FromArgb(115, 18, 18, 22),
            FenceBorder = Color.FromArgb(80, 255, 255, 255),
            TitleBarFill = Color.FromArgb(160, 24, 24, 30),
            TitleText = Color.FromArgb(230, 255, 255, 255),
            EdgeHandle = Color.FromArgb(60, 255, 255, 255),
        };
    }
}

/// <summary>开机自启(HKCU Run 键,无 UAC)。</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeskFence";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is not null;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            string exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("无法定位主程序路径。");
            key.SetValue(ValueName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
