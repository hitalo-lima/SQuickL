using System.Drawing;
using System.Windows.Forms;
using QuickSql.App.Theme;

namespace QuickSql.App.Controls;

/// <summary>
/// Double-buffered virtual DataGridView styled with the DBeaver Dark palette.
/// </summary>
public sealed class DarkDataGridView : DataGridView
{
    public DarkDataGridView()
    {
        DoubleBuffered = true;
        VirtualMode = true;
        ReadOnly = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        MultiSelect = true;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        RowHeadersVisible = true;
        RowHeadersWidth = 46;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        EnableHeadersVisualStyles = false;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.Single;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        BackgroundColor = DBeaverDarkTheme.WindowBackground;
        GridColor = DBeaverDarkTheme.BorderColor;
        ColumnHeadersHeight = 28;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;

        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DBeaverDarkTheme.WindowBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            SelectionBackColor = DBeaverDarkTheme.SelectionBackground,
            SelectionForeColor = Color.White,
            Font = DBeaverDarkTheme.CreateCodeFont(9.5f),
            Padding = new Padding(4, 2, 4, 2)
        };

        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DBeaverDarkTheme.GridAltRowBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            SelectionBackColor = DBeaverDarkTheme.SelectionBackground,
            SelectionForeColor = Color.White
        };

        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DBeaverDarkTheme.GridHeaderBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            SelectionBackColor = DBeaverDarkTheme.GridHeaderBackground,
            SelectionForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateUiFont(9f, FontStyle.Bold),
            Padding = new Padding(4, 2, 4, 2)
        };

        RowHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = DBeaverDarkTheme.GridHeaderBackground,
            ForeColor = DBeaverDarkTheme.MutedForeground,
            SelectionBackColor = DBeaverDarkTheme.SelectionBackground,
            SelectionForeColor = Color.White,
            Font = DBeaverDarkTheme.CreateUiFont(8f),
            Alignment = DataGridViewContentAlignment.MiddleRight
        };

        RowTemplate.Height = 24;

        ControlAdded += (_, e) =>
        {
            if (e.Control is ScrollBar)
            {
                Interop.Win32Native.ApplyDarkScrollbars(e.Control);
            }
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Interop.Win32Native.ApplyDarkScrollbars(this);
    }
}
