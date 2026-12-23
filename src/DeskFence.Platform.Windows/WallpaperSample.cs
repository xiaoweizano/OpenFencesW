using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Microsoft.Win32;

namespace DeskFence.Platform.Windows;

/// <summary>
/// 壁纸取样:把当前壁纸按屏幕尺寸重采样成一张整体模糊的底图。
 /// 多级降采样 + 高质量双三次放大等效一次大半径高斯模糊,且成本只在壁纸变化时付出一次。
/// </summary>
public sealed class WallpaperSample : IDisposable
{
    private static readonly object Gate = new();
    private static Bitmap? _cached;
    private static string _cachedSource = string.Empty;
    private static DateTime _cachedWriteUtc = DateTime.MinValue;

    private WallpaperSample()
    {
    }

    /// <summary>取全屏模糊底图(与桌面坐标 1:1 对齐,壁纸按拉伸填充映射)。</summary>
    public static Bitmap Get(int screenW, int screenH)
    {
        lock (Gate)
        {
            string path = FindWallpaperPath();
            DateTime writeUtc = path is null ? DateTime.MinValue : File.GetLastWriteTimeUtc(path);

            if (_cached is not null
                && _cached.Width == screenW
                && _cached.Height == screenH
                && path == _cachedSource
                && writeUtc == _cachedWriteUtc)
            {
                return _cached;
            }

            _cached?.Dispose();
            _cached = Render(path, screenW, screenH);
            _cachedSource = path ?? string.Empty;
            _cachedWriteUtc = writeUtc;
            return _cached;
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            _cached?.Dispose();
            _cached = null;
        }
    }

    private static string? FindWallpaperPath()
    {
        string transcoded = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        if (File.Exists(transcoded))
            return transcoded;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            return key?.GetValue("Wallpaper") as string is { Length: > 0 } wallpaper && File.Exists(wallpaper)
                ? wallpaper
                : null;
        }
        catch (System.Security.SecurityException)
        {
            return null;
        }
    }

    private static Bitmap Render(string? path, int screenW, int screenH)
    {
        Bitmap? original = TryLoad(path);
        if (original is null)
        {
            // 壁纸不可用时给一张静默的深蓝渐变,保持玻璃语言成立
            var fallback = new Bitmap(screenW, screenH);
            using (var g = Graphics.FromImage(fallback))
            {
                using var brush = new LinearGradientBrush(
                    new Rectangle(0, 0, screenW, screenH),
                    Color.FromArgb(26, 35, 64), Color.FromArgb(13, 18, 32), 45f);
                g.FillRectangle(brush, 0, 0, screenW, screenH);
            }

            return fallback;
        }

        try
        {
            Bitmap? current = original;
            Bitmap result;
            try
            {
                foreach (double factor in new[] { 0.25, 0.5, 0.5 })
                {
                    int w = Math.Max(1, (int)(current.Width * factor));
                    int h = Math.Max(1, (int)(current.Height * factor));
                    Bitmap next = ScaleTo(current, w, h);
                    if (!ReferenceEquals(current, original))
                        current.Dispose();
                    current = next;
                }

                result = ScaleTo(current, screenW, screenH);
            }
            finally
            {
                if (!ReferenceEquals(current, original))
                    current.Dispose();
            }

            return result;
        }
        finally
        {
            original.Dispose();
        }
    }

    private static Bitmap? TryLoad(string? path)
    {
        if (path is null)
            return null;
        try
        {
            return new Bitmap(path);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or OutOfMemoryException)
        {
            return null;
        }
    }

    private static Bitmap ScaleTo(Bitmap source, int w, int h)
    {
        var target = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(target);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
        return target;
    }
}
