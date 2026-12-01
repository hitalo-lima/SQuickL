using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using QuickSql.App.Interop;
using QuickSql.App.Theme;
using QuickSql.Core.Models;
using QuickSql.Core.Sql;

namespace QuickSql.App.Controls;

/// <summary>
/// Lightweight SQL editor with DBeaver-inspired syntax coloring and fast Tab/Enter Intellisense.
/// </summary>
public sealed class SqlEditorControl : UserControl
{
    private sealed class InnerRichTextBox : RichTextBox
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<Keys, bool>? KeyInterceptor { get; set; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (KeyInterceptor is not null && KeyInterceptor(keyData))
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private readonly InnerRichTextBox _editor;
    private readonly Panel _popupPanel;
    private readonly ListBox _popupList;
    private readonly System.Windows.Forms.Timer _highlightTimer;

    private SchemaMetadataCache? _schema;
    private IReadOnlySet<string>? _knownTables;
    private AutocompleteResult? _currentAutocomplete;
    private bool _suppressTextChanged;
    private bool _isHighlighting;

    public event EventHandler? ExecuteRequested;
    public event EventHandler? SqlTextChanged;

    public SqlEditorControl()
    {
        BackColor = DBeaverDarkTheme.InputBackground;
        Padding = new Padding(1);

        _editor = new InnerRichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateCodeFont(10.5f),
            AcceptsTab = true,
            Multiline = true,
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Both,
            DetectUrls = false,
            HideSelection = false,
            EnableAutoDragDrop = false,
            KeyInterceptor = HandleEditorKeyDown
        };

        _editor.TextChanged += OnEditorTextChanged;
        _editor.MouseDown += (_, _) => HideAutocomplete();
        _editor.LostFocus += (_, _) =>
        {
            // Keep popup open if clicking inside the popup list itself
            if (_popupList is not { Focused: true } && _popupPanel is not { Focused: true })
            {
                HideAutocomplete();
            }
        };

        _popupList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = DBeaverDarkTheme.PopupBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateUiFont(9.5f),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 24,
            IntegralHeight = false
        };
        _popupList.DrawItem += OnDrawAutocompleteItem;
        _popupList.MouseDoubleClick += (_, _) => CommitSelectedAutocomplete();
        _popupList.Click += (_, _) =>
        {
            _editor.Focus();
        };

        _popupPanel = new Panel
        {
            Visible = false,
            Width = 340,
            Height = 200,
            Padding = new Padding(1),
            BackColor = DBeaverDarkTheme.BorderColor
        };
        _popupPanel.Controls.Add(_popupList);

        _highlightTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _highlightTimer.Tick += (_, _) =>
        {
            _highlightTimer.Stop();
            ApplySyntaxHighlighting();
        };

        Controls.Add(_editor);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SqlText
    {
        get => _editor.Text;
        set
        {
            _suppressTextChanged = true;
            _editor.Text = value ?? string.Empty;
            _suppressTextChanged = false;
            HideAutocomplete();
            ApplySyntaxHighlighting();
        }
    }

    public string EffectiveSqlToRun
    {
        get
        {
            string selected = _editor.SelectedText;
            return string.IsNullOrWhiteSpace(selected) ? _editor.Text : selected;
        }
    }

    public void FocusEditor()
    {
        _editor.Focus();
    }

    public void SetSchema(SchemaMetadataCache? schema)
    {
        _schema = schema;
        if (schema is null || schema.Tables.Count == 0)
        {
            _knownTables = null;
        }
        else
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in schema.Tables)
            {
                set.Add(t.Name);
                set.Add($"{t.Schema}.{t.Name}");
            }
            _knownTables = set;
        }

        ApplySyntaxHighlighting();
    }

    public void HideAutocomplete()
    {
        _popupPanel.Visible = false;
        _currentAutocomplete = null;
    }

    public bool IsAutocompleteOpen => _popupPanel.Visible;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Win32Native.ApplyDarkScrollbars(_editor);
        Win32Native.ApplyDarkScrollbars(_popupList);
        if (!string.IsNullOrEmpty(_editor.Text))
        {
            ApplySyntaxHighlighting();
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_isHighlighting || _suppressTextChanged) return;

        _highlightTimer.Stop();
        _highlightTimer.Start();

        SqlTextChanged?.Invoke(this, EventArgs.Empty);
        UpdateAutocomplete(forceShow: false);
    }

    private bool HandleEditorKeyDown(Keys keyData)
    {
        // Execute query: F5 or Ctrl+Enter
        if (keyData == Keys.F5 || keyData == (Keys.Control | Keys.Return))
        {
            HideAutocomplete();
            ExecuteRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        // Manual trigger: Ctrl+Space
        if (keyData == (Keys.Control | Keys.Space))
        {
            UpdateAutocomplete(forceShow: true);
            return true;
        }

        if (_popupPanel.Visible && _popupList.Items.Count > 0)
        {
            switch (keyData)
            {
                case Keys.Tab:
                case Keys.Enter:
                    CommitSelectedAutocomplete();
                    return true;

                case Keys.Down:
                    if (_popupList.SelectedIndex < _popupList.Items.Count - 1)
                        _popupList.SelectedIndex++;
                    else
                        _popupList.SelectedIndex = 0;
                    return true;

                case Keys.Up:
                    if (_popupList.SelectedIndex > 0)
                        _popupList.SelectedIndex--;
                    else
                        _popupList.SelectedIndex = _popupList.Items.Count - 1;
                    return true;

                case Keys.Escape:
                    HideAutocomplete();
                    return true;
            }
        }
        else if (keyData == Keys.Tab)
        {
            // Insert 4 spaces for clean SQL indentation
            _editor.SelectedText = "    ";
            return true;
        }

        return false;
    }

    private void UpdateAutocomplete(bool forceShow)
    {
        var result = SqlAutocompleteEngine.Suggest(
            _editor.Text,
            _editor.SelectionStart,
            _schema,
            forceShowAll: forceShow,
            maxItems: 14);

        if (result.Items.Count == 0)
        {
            HideAutocomplete();
            return;
        }

        // Don't reopen if the user already typed the exact complete single match
        if (!forceShow && result.Items.Count == 1)
        {
            string typed = _editor.Text.Substring(result.ReplaceStart, result.ReplaceLength);
            if (typed.Equals(result.Items[0].InsertText, StringComparison.OrdinalIgnoreCase))
            {
                HideAutocomplete();
                return;
            }
        }

        _currentAutocomplete = result;
        _popupList.BeginUpdate();
        _popupList.Items.Clear();
        foreach (var item in result.Items)
        {
            _popupList.Items.Add(item);
        }
        _popupList.SelectedIndex = 0;
        _popupList.EndUpdate();

        PositionAutocompletePopup();
    }

    private void PositionAutocompletePopup()
    {
        var hostForm = FindForm();
        if (hostForm is null) return;

        if (_popupPanel.Parent != hostForm)
        {
            hostForm.Controls.Add(_popupPanel);
        }

        Point caretPt = _editor.GetPositionFromCharIndex(_editor.SelectionStart);
        caretPt.Y += (int)(_editor.Font.Height * 1.25f) + 2;

        Point screenPt = _editor.PointToScreen(caretPt);
        Point formPt = hostForm.PointToClient(screenPt);

        int itemCount = Math.Min(_popupList.Items.Count, 8);
        int desiredHeight = (itemCount * _popupList.ItemHeight) + 4;
        _popupPanel.Height = Math.Max(30, desiredHeight);
        _popupPanel.Width = 350;

        // Clamp within form bounds
        if (formPt.X + _popupPanel.Width > hostForm.ClientSize.Width - 8)
        {
            formPt.X = Math.Max(8, hostForm.ClientSize.Width - _popupPanel.Width - 8);
        }
        if (formPt.Y + _popupPanel.Height > hostForm.ClientSize.Height - 8)
        {
            // Flip above caret if near bottom
            Point aboveScreen = _editor.PointToScreen(_editor.GetPositionFromCharIndex(_editor.SelectionStart));
            Point aboveForm = hostForm.PointToClient(aboveScreen);
            formPt.Y = Math.Max(8, aboveForm.Y - _popupPanel.Height - 4);
        }

        _popupPanel.Location = formPt;
        _popupPanel.Visible = true;
        _popupPanel.BringToFront();
    }

    private void CommitSelectedAutocomplete()
    {
        if (_currentAutocomplete is null || _popupList.SelectedItem is not AutocompleteItem selected)
        {
            HideAutocomplete();
            return;
        }

        int start = _currentAutocomplete.ReplaceStart;
        int length = _currentAutocomplete.ReplaceLength;
        string insert = selected.InsertText;

        _suppressTextChanged = true;
        _editor.Select(start, length);
        _editor.SelectedText = insert;

        // Place caret inside () if function completion
        int newCaret = insert.EndsWith("()", StringComparison.Ordinal)
            ? start + insert.Length - 1
            : start + insert.Length;
        _editor.Select(newCaret, 0);
        _suppressTextChanged = false;

        HideAutocomplete();
        ApplySyntaxHighlighting();
        SqlTextChanged?.Invoke(this, EventArgs.Empty);
        _editor.Focus();
    }

    private void OnDrawAutocompleteItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _popupList.Items.Count) return;
        if (_popupList.Items[e.Index] is not AutocompleteItem item) return;

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? DBeaverDarkTheme.SelectionBackground : DBeaverDarkTheme.PopupBackground;
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        (string tag, Color tagColor) = item.Kind switch
        {
            AutocompleteItemKind.Keyword => ("KW", DBeaverDarkTheme.SqlKeyword),
            AutocompleteItemKind.Function => ("FN", DBeaverDarkTheme.SqlFunction),
            AutocompleteItemKind.Table => ("TBL", DBeaverDarkTheme.SqlTable),
            AutocompleteItemKind.Column => ("COL", DBeaverDarkTheme.SqlColumnBadge),
            _ => ("?", DBeaverDarkTheme.MutedForeground)
        };

        var tagRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 4, 32, e.Bounds.Height - 8);
        using var tagFont = DBeaverDarkTheme.CreateUiFont(7.5f, FontStyle.Bold);
        using var tagBrush = new SolidBrush(tagColor);
        e.Graphics.DrawString(tag, tagFont, tagBrush, tagRect);

        var labelRect = new Rectangle(e.Bounds.X + 42, e.Bounds.Y + 3, e.Bounds.Width - 150, e.Bounds.Height - 4);
        using var labelBrush = new SolidBrush(DBeaverDarkTheme.Foreground);
        e.Graphics.DrawString(item.Label, e.Font ?? Font, labelBrush, labelRect);

        if (!string.IsNullOrEmpty(item.Detail))
        {
            var detailRect = new Rectangle(e.Bounds.Right - 110, e.Bounds.Y + 4, 104, e.Bounds.Height - 6);
            using var detailFont = DBeaverDarkTheme.CreateUiFont(8f);
            using var detailBrush = new SolidBrush(DBeaverDarkTheme.MutedForeground);
            using var sf = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter };
            e.Graphics.DrawString(item.Detail, detailFont, detailBrush, detailRect, sf);
        }
    }

    private void ApplySyntaxHighlighting()
    {
        if (!_editor.IsHandleCreated || _isHighlighting) return;

        string text = _editor.Text;
        if (string.IsNullOrEmpty(text)) return;

        _isHighlighting = true;
        int savedStart = _editor.SelectionStart;
        int savedLength = _editor.SelectionLength;
        Point savedScroll = Win32Native.GetScrollPos(_editor.Handle);
        IntPtr prevMask = Win32Native.SendMessage(_editor.Handle, Win32Native.EM_GETEVENTMASK, IntPtr.Zero, IntPtr.Zero);

        try
        {
            Win32Native.SendMessage(_editor.Handle, Win32Native.EM_SETEVENTMASK, IntPtr.Zero, IntPtr.Zero);
            Win32Native.SendMessage(_editor.Handle, Win32Native.WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);

            _editor.Select(0, text.Length);
            _editor.SelectionColor = DBeaverDarkTheme.Foreground;

            var tokens = SqlTokenizer.Tokenize(text, _knownTables);
            foreach (var token in tokens)
            {
                Color? color = token.Kind switch
                {
                    SqlTokenKind.Keyword => DBeaverDarkTheme.SqlKeyword,
                    SqlTokenKind.Function => DBeaverDarkTheme.SqlFunction,
                    SqlTokenKind.Table => DBeaverDarkTheme.SqlTable,
                    SqlTokenKind.String => DBeaverDarkTheme.SqlString,
                    SqlTokenKind.Number => DBeaverDarkTheme.SqlNumber,
                    SqlTokenKind.Comment => DBeaverDarkTheme.SqlComment,
                    SqlTokenKind.Variable => DBeaverDarkTheme.SqlVariable,
                    _ => null
                };

                if (color.HasValue)
                {
                    _editor.Select(token.Start, token.Length);
                    _editor.SelectionColor = color.Value;
                }
            }

            _editor.Select(Math.Min(savedStart, text.Length), savedLength);
            _editor.SelectionColor = DBeaverDarkTheme.Foreground;
            Win32Native.SetScrollPos(_editor.Handle, savedScroll);
        }
        finally
        {
            Win32Native.SendMessage(_editor.Handle, Win32Native.EM_SETEVENTMASK, IntPtr.Zero, prevMask);
            Win32Native.SendMessage(_editor.Handle, Win32Native.WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            _editor.Invalidate();
            _isHighlighting = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _highlightTimer.Dispose();
            _popupPanel.Dispose();
        }
        base.Dispose(disposing);
    }
}
