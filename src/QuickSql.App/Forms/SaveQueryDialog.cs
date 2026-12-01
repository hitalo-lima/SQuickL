using System.Drawing;
using System.Windows.Forms;
using QuickSql.App.Controls;
using QuickSql.App.Theme;

namespace QuickSql.App.Forms;

/// <summary>
/// Compact borderless dark modal dialog to enter or edit the name of a saved query.
/// </summary>
public sealed class SaveQueryDialog : Form
{
    private readonly TextBox _nameBox;

    public string QueryName => _nameBox.Text.Trim();

    public SaveQueryDialog(string initialName = "")
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ClientSize = new Size(400, 165);
        BackColor = DBeaverDarkTheme.BorderColor;
        Padding = new Padding(1);
        ForeColor = DBeaverDarkTheme.Foreground;
        Font = DBeaverDarkTheme.CreateUiFont();

        var root = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.PanelBackground
        };

        var titleBar = new CustomTitleBar("Salvar Query — SQuickL", showMinMax: false);
        titleBar.CloseClicked += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(16, 14, 16, 14)
        };
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var label = new Label
        {
            Text = "Nome da query:",
            AutoSize = true,
            ForeColor = DBeaverDarkTheme.Foreground,
            Margin = new Padding(0, 0, 0, 6)
        };

        _nameBox = new TextBox
        {
            Dock = DockStyle.Top,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle,
            Text = initialName
        };

        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(0, 10, 0, 0)
        };

        var cancelBtn = new Button
        {
            Text = "Cancelar",
            DialogResult = DialogResult.Cancel,
            AutoSize = true,
            MinimumSize = new Size(88, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.ToolbarBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            Cursor = Cursors.Hand
        };
        cancelBtn.FlatAppearance.BorderColor = DBeaverDarkTheme.BorderColor;

        var saveBtn = new Button
        {
            Text = "Salvar",
            DialogResult = DialogResult.OK,
            AutoSize = true,
            MinimumSize = new Size(88, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.AccentBlue,
            ForeColor = Color.White,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0)
        };
        saveBtn.FlatAppearance.BorderSize = 0;
        saveBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_nameBox.Text))
            {
                DialogResult = DialogResult.None;
                _nameBox.Focus();
            }
        };

        btnRow.Controls.AddRange([cancelBtn, saveBtn]);

        body.Controls.Add(label, 0, 0);
        body.Controls.Add(_nameBox, 0, 1);
        body.Controls.Add(btnRow, 0, 2);

        root.Controls.Add(body);
        root.Controls.Add(titleBar);
        Controls.Add(root);

        AcceptButton = saveBtn;
        CancelButton = cancelBtn;
    }
}
