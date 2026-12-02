using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Statusinator.Models;
using DrawingColor = System.Drawing.Color;
using DrawingFont = System.Drawing.Font;

namespace Statusinator.Services;

public static class TrayIconFactory
{
    public static Icon Create(HealthLevel level)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var font = new DrawingFont("Segoe UI Symbol", 25, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(GetColor(level)))
        {
            graphics.Clear(DrawingColor.Transparent);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(GetGlyph(level), font, brush, 1, -2);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static string GetGlyph(HealthLevel level) => level switch
    {
        HealthLevel.Operational => "✓",
        HealthLevel.Degraded => "⚠",
        HealthLevel.PartialOutage => "!",
        HealthLevel.MajorOutage => "✕",
        _ => "?"
    };

    private static DrawingColor GetColor(HealthLevel level) => level switch
    {
        HealthLevel.Operational => DrawingColor.FromArgb(34, 197, 94),
        HealthLevel.Degraded => DrawingColor.FromArgb(234, 179, 8),
        HealthLevel.PartialOutage => DrawingColor.FromArgb(249, 115, 22),
        HealthLevel.MajorOutage => DrawingColor.FromArgb(239, 68, 68),
        _ => DrawingColor.FromArgb(148, 163, 184)
    };

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
