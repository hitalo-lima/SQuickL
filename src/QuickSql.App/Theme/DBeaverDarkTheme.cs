using System.Drawing;

namespace QuickSql.App.Theme;

/// <summary>
/// DBeaver Dark-inspired color palette and typography for QuickSql.
/// </summary>
public static class DBeaverDarkTheme
{
    // Surfaces
    public static readonly Color WindowBackground = Color.FromArgb(30, 30, 30);       // #1E1E1E
    public static readonly Color PanelBackground = Color.FromArgb(37, 37, 38);        // #252526
    public static readonly Color ToolbarBackground = Color.FromArgb(45, 45, 48);      // #2D2D30
    public static readonly Color InputBackground = Color.FromArgb(30, 30, 30);        // #1E1E1E
    public static readonly Color GridHeaderBackground = Color.FromArgb(45, 45, 48);   // #2D2D30
    public static readonly Color GridAltRowBackground = Color.FromArgb(35, 35, 37);   // #232325
    public static readonly Color BorderColor = Color.FromArgb(62, 62, 66);            // #3E3E42
    public static readonly Color AccentBlue = Color.FromArgb(0, 122, 204);            // #007ACC
    public static readonly Color AccentGreen = Color.FromArgb(56, 138, 62);           // #388A3E
    public static readonly Color SelectionBackground = Color.FromArgb(38, 79, 120);   // #264F78
    public static readonly Color PopupBackground = Color.FromArgb(37, 37, 38);        // #252526

    // Text
    public static readonly Color Foreground = Color.FromArgb(212, 212, 212);          // #D4D4D4
    public static readonly Color MutedForeground = Color.FromArgb(145, 145, 145);     // #919191
    public static readonly Color NullForeground = Color.FromArgb(128, 128, 128);      // #808080
    public static readonly Color ErrorForeground = Color.FromArgb(244, 135, 113);     // #F48771
    public static readonly Color SuccessForeground = Color.FromArgb(137, 209, 133);   // #89D185
    public static readonly Color WarningForeground = Color.FromArgb(220, 220, 170);   // #DCDCAA

    // DBeaver Dark SQL Token Colors
    public static readonly Color SqlKeyword = Color.FromArgb(86, 156, 214);           // #569CD6 (Blue)
    public static readonly Color SqlFunction = Color.FromArgb(197, 134, 192);         // #C586C0 (Purple)
    public static readonly Color SqlTable = Color.FromArgb(78, 201, 176);             // #4EC9B0 (Teal/Cyan)
    public static readonly Color SqlString = Color.FromArgb(206, 145, 120);           // #CE9178 (Salmon/Orange)
    public static readonly Color SqlNumber = Color.FromArgb(181, 206, 168);           // #B5CEA8 (Light Green)
    public static readonly Color SqlComment = Color.FromArgb(106, 153, 85);           // #6A9955 (Green)
    public static readonly Color SqlVariable = Color.FromArgb(156, 220, 254);         // #9CDCFE (Light Blue)
    public static readonly Color SqlOperator = Color.FromArgb(212, 212, 212);         // #D4D4D4
    public static readonly Color SqlColumnBadge = Color.FromArgb(156, 220, 254);      // #9CDCFE

    // Fonts
    public static Font CreateUiFont(float size = 9.5f, FontStyle style = FontStyle.Regular)
        => new("Segoe UI", size, style, GraphicsUnit.Point);

    public static Font CreateCodeFont(float size = 10.5f, FontStyle style = FontStyle.Regular)
    {
        try
        {
            return new Font("Cascadia Mono", size, style, GraphicsUnit.Point);
        }
        catch
        {
            return new Font("Consolas", size, style, GraphicsUnit.Point);
        }
    }
}
