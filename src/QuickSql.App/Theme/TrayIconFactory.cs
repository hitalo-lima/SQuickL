using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace QuickSql.App.Theme;

/// <summary>
/// Loads the embedded SQuickL multi-resolution icon for the System Tray, window chrome, and title bar.
/// </summary>
internal static class TrayIconFactory
{
    private const string EmbeddedIconSuffix = "Assets.app.ico";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateAppIcon()
    {
        var embedded = TryLoadEmbeddedIcon();
        if (embedded is not null)
        {
            return embedded;
        }

        return CreateFallbackIcon();
    }

    public static Bitmap CreateTitleBarLogo(int size = 20)
    {
        using var icon = CreateAppIcon();
        using var sized = new Icon(icon, new Size(size, size));
        return sized.ToBitmap();
    }

    private static Icon? TryLoadEmbeddedIcon()
    {
        var assembly = Assembly.GetExecutingAssembly();
        string? resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(EmbeddedIconSuffix, StringComparison.OrdinalIgnoreCase));

        if (resourceName is null) return null;

        using Stream? stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;

        return new Icon(stream);
    }

    private static Icon CreateFallbackIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(0, 122, 204));
        g.FillRectangle(bgBrush, 2, 2, 28, 28);

        using var font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        using var textBrush = new SolidBrush(Color.White);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("SQ", font, textBrush, new RectangleF(1, 2, 30, 29), sf);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
