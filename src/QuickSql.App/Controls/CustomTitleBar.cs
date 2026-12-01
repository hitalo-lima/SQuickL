using System.Drawing;
using System.Windows.Forms;
using QuickSql.App.Interop;
using QuickSql.App.Theme;

namespace QuickSql.App.Controls;

/// <summary>
/// Custom dark window title bar replacing standard Windows chrome with drag support
/// and flat minimize, maximize/restore, and close buttons.
/// </summary>
public sealed class CustomTitleBar : Panel
{
    private readonly PictureBox _logoBox;
    private readonly Label _titleLabel;
    private readonly Label _subtitleLabel;
    private readonly Button? _minButton;
    private readonly Button? _maxButton;
    private readonly Button _closeButton;

    public event EventHandler? MinimizeClicked;
    public event EventHandler? MaximizeRestoreClicked;
    public event EventHandler? CloseClicked;

    public CustomTitleBar(string title, string? subtitle = null, bool showMinMax = true)
    {
        Dock = DockStyle.Top;
        Height = 34;
        BackColor = Color.FromArgb(24, 24, 26);
        Padding = new Padding(8, 0, 0, 0);

        var rightPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = BackColor
        };

        if (showMinMax)
        {
            _minButton = CreateChromeButton("—", "Ocultar para bandeja", isClose: false);
            _minButton.Click += (_, _) => MinimizeClicked?.Invoke(this, EventArgs.Empty);

            _maxButton = CreateChromeButton("□", "Maximizar / Restaurar", isClose: false);
            _maxButton.Click += (_, _) => MaximizeRestoreClicked?.Invoke(this, EventArgs.Empty);

            rightPanel.Controls.Add(_minButton);
            rightPanel.Controls.Add(_maxButton);
        }

        _closeButton = CreateChromeButton("✕", "Fechar / Ocultar", isClose: true);
        _closeButton.Click += (_, _) => CloseClicked?.Invoke(this, EventArgs.Empty);
        rightPanel.Controls.Add(_closeButton);

        var leftPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(4, 6, 0, 0),
            BackColor = BackColor
        };

        _logoBox = new PictureBox
        {
            Image = TrayIconFactory.CreateTitleBarLogo(20),
            Size = new Size(20, 20),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 1, 8, 0)
        };

        _titleLabel = new Label
        {
            Text = title,
            AutoSize = true,
            ForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateUiFont(9.5f, FontStyle.Bold),
            Margin = new Padding(0, 2, 10, 0)
        };

        _subtitleLabel = new Label
        {
            Text = subtitle ?? string.Empty,
            AutoSize = true,
            ForeColor = DBeaverDarkTheme.MutedForeground,
            Font = DBeaverDarkTheme.CreateUiFont(8.5f),
            Margin = new Padding(0, 3, 0, 0)
        };

        leftPanel.Controls.AddRange([_logoBox, _titleLabel, _subtitleLabel]);

        foreach (Control c in new Control[] { this, leftPanel, _logoBox, _titleLabel, _subtitleLabel })
        {
            c.MouseDown += OnDragMouseDown;
            if (showMinMax)
            {
                c.DoubleClick += (_, _) => MaximizeRestoreClicked?.Invoke(this, EventArgs.Empty);
            }
        }

        Controls.Add(leftPanel);
        Controls.Add(rightPanel);
    }

    public void UpdateSubtitle(string text)
    {
        _subtitleLabel.Text = text;
    }

    public void UpdateMaximizeGlyph(FormWindowState state)
    {
        if (_maxButton is not null)
        {
            _maxButton.Text = state == FormWindowState.Maximized ? "❐" : "□";
        }
    }

    private void OnDragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && FindForm() is Form form)
        {
            Win32Native.BeginDragWindow(form.Handle);
        }
    }

    private static Button CreateChromeButton(string glyph, string tooltip, bool isClose)
    {
        var btn = new Button
        {
            Text = glyph,
            Size = new Size(42, 34),
            Margin = Padding.Empty,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(24, 24, 26),
            ForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateUiFont(9.5f),
            Cursor = Cursors.Hand,
            TabStop = false
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = isClose
            ? Color.FromArgb(196, 43, 28)
            : Color.FromArgb(52, 52, 56);
        btn.FlatAppearance.MouseDownBackColor = isClose
            ? Color.FromArgb(165, 32, 20)
            : Color.FromArgb(68, 68, 72);

        var tt = new ToolTip();
        tt.SetToolTip(btn, tooltip);
        return btn;
    }
}
