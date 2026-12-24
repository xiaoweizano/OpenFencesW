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

    /// <summary>栅栏各部位颜色(墨玻璃体系:壁纸取样模糊 + 遮罩 + 夜蓝强调)。</summary>
    public sealed class Palette
    {
        /// <summary>玻璃遮罩(叠在壁纸取样模糊层之上)。</summary>
        public required Color FenceFill { get; init; }

        /// <summary>栅栏边光(夜蓝)。</summary>
        public required Color FenceBorder { get; init; }

        /// <summary>上缘 1px 白内高光。</summary>
        public required Color InnerHighlight { get; init; }

        /// <summary>标题条遮罩。</summary>
        public required Color TitleBarFill { get; init; }

        /// <summary>标题条底边分隔。</summary>
        public required Color TitleBarBorder { get; init; }

        /// <summary>悬停高亮(深色主题用白、浅色主题用黑)。</summary>
        public required Color HoverColor { get; init; }

        /// <summary>Alt 编辑态整面底色(此时栅栏不再是穿透区)。</summary>
        public required Color EditModeFill { get; init; }

        public required Color TitleText { get; init; }

        public required Color SecondaryText { get; init; }

        /// <summary>唯一强调色(页码/勾选/按钮)。</summary>
        public required Color Accent { get; init; }

        /// <summary>边缘把手线(低透明度的强调色)。</summary>
        public required Color EdgeHandle { get; init; }

        /// <summary>对话框窗体底色。</summary>
        public required Color WindowBack { get; init; }

        /// <summary>对话框卡片底色。</summary>
        public required Color CardBack { get; init; }

        public required Color CardBorder { get; init; }
    }

    public static Palette GetPalette(AppTheme theme)
    {
        if (IsLight(theme))
        {
            return new Palette
            {
                FenceFill = Color.FromArgb(105, 248, 250, 253),
                FenceBorder = Color.FromArgb(190, 0, 120, 215),
                InnerHighlight = Color.FromArgb(180, 255, 255, 255),
                TitleBarFill = Color.FromArgb(240, 252, 253, 255),
                TitleBarBorder = Color.FromArgb(90, 110, 130, 150),
                TitleText = Color.FromArgb(235, 22, 32, 44),
                SecondaryText = Color.FromArgb(190, 60, 72, 88),
                Accent = Color.FromArgb(240, 0, 120, 215),
                EdgeHandle = Color.FromArgb(150, 0, 120, 215),
                HoverColor = Color.FromArgb(60, 0, 0, 0),
                EditModeFill = Color.FromArgb(200, 250, 252, 255),
                WindowBack = Color.FromArgb(255, 244, 247, 251),
                CardBack = Color.FromArgb(255, 255, 255, 255),
                CardBorder = Color.FromArgb(70, 16, 24, 32),
            };
        }

        return new Palette
        {
            FenceFill = Color.FromArgb(125, 11, 15, 22),
            FenceBorder = Color.FromArgb(210, 112, 205, 255),
            InnerHighlight = Color.FromArgb(40, 255, 255, 255),
            TitleBarFill = Color.FromArgb(150, 13, 18, 26),
            TitleBarBorder = Color.FromArgb(45, 255, 255, 255),
            TitleText = Color.FromArgb(235, 238, 243, 250),
            SecondaryText = Color.FromArgb(185, 176, 190, 205),
            Accent = Color.FromArgb(235, 112, 205, 255),
            EdgeHandle = Color.FromArgb(150, 112, 205, 255),
            HoverColor = Color.FromArgb(30, 255, 255, 255),
            EditModeFill = Color.FromArgb(200, 18, 24, 36),
            WindowBack = Color.FromArgb(255, 17, 22, 30),
            CardBack = Color.FromArgb(255, 28, 36, 46),
            CardBorder = Color.FromArgb(70, 255, 255, 255),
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
