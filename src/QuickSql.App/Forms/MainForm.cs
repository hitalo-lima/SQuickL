using System.Drawing;
using System.Windows.Forms;
using QuickSql.App.Controls;
using QuickSql.App.Interop;
using QuickSql.App.Theme;
using QuickSql.Core.Filtering;
using QuickSql.Core.Formatting;
using QuickSql.Core.Models;
using QuickSql.Core.Security;
using QuickSql.Core.Sql;
using QuickSql.Core.Storage;
using QuickSql.Core.Updates;

namespace QuickSql.App.Forms;

/// <summary>
/// SQuickL floating SQL utility window: lives in the System Tray, toggles via global hotkey,
/// uses custom dark window chrome, opens focused on the SQL editor, and filters cached/live results.
/// </summary>
public sealed class MainForm : Form
{
    private const string AdHocCacheKey = "adhoc";

    private sealed class QueryComboItem(string? queryId, string display)
    {
        public string? QueryId { get; } = queryId;
        public string Display { get; } = display;
        public override string ToString() => Display;
    }

    private readonly SettingsStore _settingsStore;
    private readonly QueryCacheStore _cacheStore;
    private readonly SqlExecutionService _sqlService;
    private readonly SchemaMetadataService _schemaService;
    private readonly GlobalHotkeyManager _hotkeyManager = new();
    private readonly GitHubUpdateService _updateService = new();
    private UpdateCheckResult? _availableUpdate;

    private AppSettings _settings;
    private bool _allowShow;
    private bool _isExplicitExit;
    private bool _isPinned;
    private bool _suppressAutoHide;
    private bool _suppressComboEvents;

    private CancellationTokenSource? _queryCts;
    private CancellationTokenSource? _schemaCts;

    private QueryResultTable? _currentResult;
    private List<int> _filteredIndices = [];
    private SchemaMetadataCache? _currentSchema;

    // UI Controls
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu;
    private readonly CustomTitleBar _titleBar;
    private readonly ComboBox _connectionCombo;
    private readonly ComboBox _databaseCombo;
    private readonly ComboBox _queryCombo;
    private readonly NumericUpDown _topRowsInput;
    private readonly Button _runButton;
    private readonly Button _saveQueryButton;
    private readonly Button _refreshSchemaButton;
    private readonly Button _updateButton;
    private readonly Button _pinButton;
    private readonly Button _settingsButton;

    private readonly SplitContainer _splitContainer;
    private readonly SqlEditorControl _sqlEditor;
    private readonly TextBox _filterBox;
    private readonly Button _clearFilterButton;
    private readonly Label _statusLabel;
    private readonly DarkDataGridView _grid;
    private readonly ContextMenuStrip _gridMenu;
    private readonly System.Windows.Forms.Timer _filterTimer;
    private readonly System.Windows.Forms.Timer _toastTimer;
    private string _baseStatusText = "Pronto";
    private Color _baseStatusColor = DBeaverDarkTheme.MutedForeground;

    public MainForm(
        SettingsStore settingsStore,
        QueryCacheStore cacheStore,
        SqlExecutionService sqlService,
        SchemaMetadataService schemaService)
    {
        _settingsStore = settingsStore;
        _cacheStore = cacheStore;
        _sqlService = sqlService;
        _schemaService = schemaService;
        _settings = _settingsStore.Load();
        _allowShow = !_settings.StartMinimizedToTray;

        Icon appIcon = TrayIconFactory.CreateAppIcon();

        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "SQuickL";
        Icon = appIcon;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(820, 480);
        Size = new Size(
            Math.Clamp(_settings.WindowWidth, 820, 2400),
            Math.Clamp(_settings.WindowHeight, 480, 1600));
        ShowInTaskbar = false;
        BackColor = DBeaverDarkTheme.BorderColor;
        Padding = new Padding(1);
        ForeColor = DBeaverDarkTheme.Foreground;
        Font = DBeaverDarkTheme.CreateUiFont();

        var root = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.WindowBackground
        };

        // Tray Menu & Icon
        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.Add("Abrir SQuickL", null, (_, _) => ShowAndFocus());
        _trayMenu.Items.Add("Configurações...", null, (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Sair", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Icon = appIcon,
            Text = $"SQuickL ({_settings.Hotkey.FormatDisplay()})",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ToggleWindow();

        // Custom Window Title Bar
        _titleBar = new CustomTitleBar("SQuickL", _settings.Hotkey.FormatDisplay(), showMinMax: true);
        _titleBar.MinimizeClicked += (_, _) => HideToTray();
        _titleBar.MaximizeRestoreClicked += (_, _) => ToggleMaximize();
        _titleBar.CloseClicked += (_, _) => HideToTray();

        // --- TOP BAR ROW 1: Connection, Table, Saved Query, Pin, Settings ---
        var barRow1 = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DBeaverDarkTheme.ToolbarBackground,
            Padding = new Padding(8, 5, 8, 3)
        };
        barRow1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        barRow1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var leftFlow1 = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        _connectionCombo = CreateDarkCombo(145);
        _connectionCombo.SelectedIndexChanged += async (_, _) => await OnConnectionChangedAsync();
        _connectionCombo.DropDown += (_, _) => _suppressAutoHide = true;
        _connectionCombo.DropDownClosed += (_, _) => _suppressAutoHide = false;

        _databaseCombo = CreateDarkCombo(165);
        _databaseCombo.SelectedIndexChanged += async (_, _) => await OnDatabaseChangedAsync();
        _databaseCombo.DropDown += (_, _) => _suppressAutoHide = true;
        _databaseCombo.DropDownClosed += (_, _) => _suppressAutoHide = false;

        _queryCombo = CreateDarkCombo(165);
        _queryCombo.SelectedIndexChanged += async (_, _) => await OnSavedQueryChangedAsync();
        _queryCombo.DropDown += (_, _) => _suppressAutoHide = true;
        _queryCombo.DropDownClosed += (_, _) => _suppressAutoHide = false;

        _saveQueryButton = CreateToolbarButton("Salvar", DBeaverDarkTheme.PanelBackground);
        _saveQueryButton.Click += (_, _) => SaveCurrentQuery();

        leftFlow1.Controls.AddRange([
            CreateFlowLabel("Conexão:"), _connectionCombo,
            CreateFlowLabel("Banco:"), _databaseCombo,
            CreateFlowLabel("Query:"), _queryCombo,
            _saveQueryButton
        ]);

        var rightFlow1 = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        _updateButton = CreateToolbarButton("⬇ Atualizar", DBeaverDarkTheme.AccentBlue);
        _updateButton.ForeColor = Color.White;
        _updateButton.FlatAppearance.BorderSize = 0;
        _updateButton.Visible = false;
        _updateButton.Click += async (_, _) => await InstallAvailableUpdateAsync();

        _pinButton = CreateToolbarButton("📌 Fixar", DBeaverDarkTheme.PanelBackground);
        _pinButton.Click += (_, _) => TogglePin();

        _settingsButton = CreateToolbarButton("⚙ Config", DBeaverDarkTheme.PanelBackground);
        _settingsButton.Click += (_, _) => OpenSettings();

        rightFlow1.Controls.AddRange([_updateButton, _pinButton, _settingsButton]);
        barRow1.Controls.Add(leftFlow1, 0, 0);
        barRow1.Controls.Add(rightFlow1, 1, 0);

        // --- TOP BAR ROW 2: Execute, TOP N, Refresh Schema, Shortcut Hint ---
        var barRow2 = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DBeaverDarkTheme.PanelBackground,
            Padding = new Padding(8, 4, 8, 5)
        };
        barRow2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        barRow2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var leftFlow2 = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        _runButton = CreateToolbarButton("▶ Executar (F5)", DBeaverDarkTheme.AccentGreen);
        _runButton.ForeColor = Color.White;
        _runButton.FlatAppearance.BorderSize = 0;
        _runButton.Click += async (_, _) => await RunOrCancelAsync();

        _topRowsInput = new NumericUpDown
        {
            Width = 72,
            Minimum = 1,
            Maximum = 5000,
            Value = Math.Clamp(_settings.DefaultMaxRows, 1, 5000),
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 2, 10, 0)
        };
        _topRowsInput.ValueChanged += (_, _) => _settings.DefaultMaxRows = (int)_topRowsInput.Value;

        _refreshSchemaButton = CreateToolbarButton("↻ Atualizar Schema", DBeaverDarkTheme.ToolbarBackground);
        _refreshSchemaButton.Click += async (_, _) => await RefreshActiveSchemaAsync(force: true);

        leftFlow2.Controls.AddRange([
            _runButton,
            CreateFlowLabel("TOP:"), _topRowsInput,
            _refreshSchemaButton
        ]);

        var hintLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = string.Empty,
            ForeColor = DBeaverDarkTheme.MutedForeground
        };

        barRow2.Controls.Add(leftFlow2, 0, 0);
        barRow2.Controls.Add(hintLabel, 1, 0);

        // Main SplitContainer
        _splitContainer = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = DBeaverDarkTheme.BorderColor,
            SplitterWidth = 4,
            Panel1MinSize = 90,
            Panel2MinSize = 140
        };

        _sqlEditor = new SqlEditorControl { Dock = DockStyle.Fill };
        _sqlEditor.ExecuteRequested += async (_, _) => await RunOrCancelAsync();
        _splitContainer.Panel1.Controls.Add(_sqlEditor);

        // Filter Timer (created before filterBox TextChanged handler)
        _filterTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _filterTimer.Tick += (_, _) =>
        {
            _filterTimer.Stop();
            ApplyInMemoryFilter();
        };

        // Bottom Result Area (Filter Bar + Virtual Grid)
        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = DBeaverDarkTheme.PanelBackground,
            Padding = new Padding(8, 5, 8, 5)
        };
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310));
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _filterBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Filtrar...",
            Margin = new Padding(0, 1, 4, 0)
        };
        _filterBox.TextChanged += (_, _) =>
        {
            _filterTimer.Stop();
            _filterTimer.Start();
        };

        _clearFilterButton = new Button
        {
            Text = "×",
            Size = new Size(26, 23),
            Padding = Padding.Empty,
            TextAlign = ContentAlignment.MiddleCenter,
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.ToolbarBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            Font = DBeaverDarkTheme.CreateUiFont(10.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 1, 8, 0)
        };
        _clearFilterButton.FlatAppearance.BorderColor = DBeaverDarkTheme.BorderColor;
        _clearFilterButton.Click += (_, _) =>
        {
            _filterBox.Clear();
            _filterBox.Focus();
        };

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = DBeaverDarkTheme.MutedForeground,
            Text = "Pronto",
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true
        };

        filterBar.Controls.Add(_filterBox, 0, 0);
        filterBar.Controls.Add(_clearFilterButton, 1, 0);
        filterBar.Controls.Add(_statusLabel, 2, 0);

        _grid = new DarkDataGridView { Dock = DockStyle.Fill };
        _grid.CellValueNeeded += OnGridCellValueNeeded;
        _grid.CellFormatting += OnGridCellFormatting;
        _grid.CellDoubleClick += OnGridCellDoubleClick;
        _grid.RowPostPaint += OnGridRowPostPaint;

        _gridMenu = new ContextMenuStrip();
        _gridMenu.Opening += (_, _) => _suppressAutoHide = true;
        _gridMenu.Closed += (_, _) => _suppressAutoHide = false;
        _gridMenu.Items.Add("Copiar célula (Ctrl+C)", null, (_, _) => CopySelectedCells());
        _gridMenu.Items.Add("Copiar linha (TSV) (Ctrl+Shift+C)", null, (_, _) => CopySelectedRowsTsv(includeHeader: false));
        _gridMenu.Items.Add("Copiar linha com cabeçalho (TSV)", null, (_, _) => CopySelectedRowsTsv(includeHeader: true));
        _gridMenu.Items.Add("Copiar linha (CSV)", null, (_, _) => CopySelectedRowsCsv(includeHeader: true));
        _gridMenu.Items.Add(new ToolStripSeparator());
        _gridMenu.Items.Add("Copiar todas filtradas (TSV)", null, (_, _) => CopyAllFilteredTsv());
        _gridMenu.Items.Add("Copiar todas filtradas (CSV)", null, (_, _) => CopyAllFilteredCsv());
        _grid.ContextMenuStrip = _gridMenu;

        _splitContainer.Panel2.Controls.Add(_grid);
        _splitContainer.Panel2.Controls.Add(filterBar);

        root.Controls.Add(_splitContainer);
        root.Controls.Add(barRow2);
        root.Controls.Add(barRow1);
        root.Controls.Add(_titleBar);
        Controls.Add(root);

        _toastTimer = new System.Windows.Forms.Timer { Interval = 2200 };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _statusLabel.Text = _baseStatusText;
            _statusLabel.ForeColor = _baseStatusColor;
        };

        Deactivate += OnFormDeactivate;
        FormClosing += OnMainFormClosing;
        ResizeEnd += (_, _) => SaveWindowGeometry();
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!_allowShow && value)
        {
            CreateHandle();
            base.SetVisibleCore(false);
            return;
        }
        base.SetVisibleCore(value);
    }

    protected override async void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        RegisterConfiguredHotkey();
        _ = CheckForUpdatesSilentAsync();
        PopulateSelectors();
        await LoadInitialStateAsync();

        int split = Math.Clamp(_settings.SplitterDistance, 110, Math.Max(150, Height - 240));
        _splitContainer.SplitterDistance = split;
    }

    protected override void WndProc(ref Message m)
    {
        if (GlobalHotkeyManager.IsHotkeyMessage(ref m))
        {
            ToggleWindow();
            return;
        }

        if (m.Msg == Win32Native.WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            int x = (short)(m.LParam.ToInt64() & 0xFFFF);
            int y = (short)((m.LParam.ToInt64() >> 16) & 0xFFFF);
            int hit = Win32Native.HitTestResizeBorder(this, new Point(x, y));
            if (hit != 0)
            {
                m.Result = (IntPtr)hit;
                return;
            }
        }

        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (_sqlEditor.IsAutocompleteOpen)
            {
                _sqlEditor.HideAutocomplete();
                return true;
            }
            HideToTray();
            return true;
        }

        if (keyData == (Keys.Control | Keys.F))
        {
            _filterBox.Focus();
            _filterBox.SelectAll();
            return true;
        }

        if (keyData == (Keys.Control | Keys.E))
        {
            _sqlEditor.FocusEditor();
            return true;
        }

        if (keyData == Keys.F5 || keyData == (Keys.Control | Keys.Return))
        {
            _ = RunOrCancelAsync();
            return true;
        }

        if (keyData == (Keys.Control | Keys.S))
        {
            SaveCurrentQuery();
            return true;
        }

        if (_grid.Focused)
        {
            if (keyData == (Keys.Control | Keys.C))
            {
                CopySelectedCells();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.C))
            {
                CopySelectedRowsTsv(includeHeader: false);
                return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void ShowAndFocus()
    {
        _allowShow = true;
        if (!Visible)
        {
            Show();
        }
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Win32Native.SetForegroundWindow(Handle);
        Activate();
        BeginInvoke(() => _sqlEditor.FocusEditor());
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
        _titleBar.UpdateMaximizeGlyph(WindowState);
    }

    private void ToggleWindow()
    {
        if (Visible && ActiveForm == this)
        {
            HideToTray();
        }
        else
        {
            ShowAndFocus();
        }
    }

    private void HideToTray()
    {
        _sqlEditor.HideAutocomplete();
        PersistDraftState();
        Hide();
        Win32Native.TrimWorkingSet();
    }

    private void OnFormDeactivate(object? sender, EventArgs e)
    {
        if (!_isPinned && !_suppressAutoHide && Visible)
        {
            HideToTray();
        }
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_isExplicitExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        PersistDraftState();
        _hotkeyManager.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        Close();
    }

    private void RegisterConfiguredHotkey()
    {
        bool ok = _hotkeyManager.Register(Handle, _settings.Hotkey);
        string hkDisplay = _settings.Hotkey.FormatDisplay();
        _trayIcon.Text = $"SQuickL ({hkDisplay})";
        _titleBar.UpdateSubtitle(hkDisplay);

        if (!ok && _hotkeyManager.LastError is not null)
        {
            SetBaseStatus(_hotkeyManager.LastError, DBeaverDarkTheme.WarningForeground);
            _trayIcon.ShowBalloonTip(4000, "SQuickL - Atalho", _hotkeyManager.LastError, ToolTipIcon.Warning);
        }
    }

    private void PopulateSelectors()
    {
        _suppressComboEvents = true;

        _connectionCombo.Items.Clear();
        foreach (var conn in _settings.Connections)
        {
            _connectionCombo.Items.Add(conn);
        }

        if (_connectionCombo.Items.Count > 0)
        {
            int idx = _settings.Connections.FindIndex(c => c.Id == _settings.ActiveConnectionId);
            _connectionCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }

        _queryCombo.Items.Clear();
        _queryCombo.Items.Add(new QueryComboItem(null, "(Rascunho / Ad-hoc)"));
        foreach (var q in _settings.SavedQueries)
        {
            _queryCombo.Items.Add(new QueryComboItem(q.Id, q.Name));
        }

        int qIdx = -1;
        if (!string.IsNullOrEmpty(_settings.ActiveQueryId))
        {
            qIdx = _settings.SavedQueries.FindIndex(q => q.Id == _settings.ActiveQueryId) + 1;
        }
        _queryCombo.SelectedIndex = qIdx >= 1 ? qIdx : 0;

        _suppressComboEvents = false;
    }

    private async Task LoadDatabasesForActiveConnectionAsync()
    {
        if (_connectionCombo.SelectedItem is not ConnectionProfile profile)
        {
            _suppressComboEvents = true;
            _databaseCombo.Items.Clear();
            _suppressComboEvents = false;
            return;
        }

        string selectedDb = profile.Database;
        _suppressComboEvents = true;
        _databaseCombo.Items.Clear();
        if (!string.IsNullOrWhiteSpace(selectedDb))
        {
            _databaseCombo.Items.Add(selectedDb);
            _databaseCombo.SelectedIndex = 0;
        }
        _suppressComboEvents = false;

        try
        {
            var databases = await _sqlService.ListDatabasesAsync(profile, _settings.ConnectionTimeoutSeconds);
            if (_connectionCombo.SelectedItem is ConnectionProfile current && current.Id == profile.Id)
            {
                _suppressComboEvents = true;
                _databaseCombo.Items.Clear();
                foreach (var db in databases)
                {
                    _databaseCombo.Items.Add(db);
                }

                int idx = databases.FindIndex(d => d.Equals(profile.Database, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    _databaseCombo.SelectedIndex = idx;
                }
                else if (_databaseCombo.Items.Count > 0)
                {
                    _databaseCombo.SelectedIndex = 0;
                }
                _suppressComboEvents = false;
            }
        }
        catch
        {
            // Keep configured database in combo if server is unreachable
        }
    }

    private async Task LoadInitialStateAsync()
    {
        if (_queryCombo.SelectedItem is QueryComboItem item && item.QueryId is not null)
        {
            var saved = _settings.SavedQueries.FirstOrDefault(q => q.Id == item.QueryId);
            if (saved is not null)
            {
                _sqlEditor.SqlText = saved.Sql;
                await LoadCachedResultAsync(saved.Id);
            }
        }
        else
        {
            _sqlEditor.SqlText = _settings.LastAdHocSql;
            await LoadCachedResultAsync(AdHocCacheKey);
        }

        await LoadDatabasesForActiveConnectionAsync();
        await LoadAndMaybeRefreshSchemaAsync();
    }

    private async Task OnConnectionChangedAsync()
    {
        if (_suppressComboEvents) return;
        if (_connectionCombo.SelectedItem is ConnectionProfile profile)
        {
            _settings.ActiveConnectionId = profile.Id;
            _settingsStore.Save(_settings);
            await LoadDatabasesForActiveConnectionAsync();
            await LoadAndMaybeRefreshSchemaAsync();
        }
    }

    private async Task OnDatabaseChangedAsync()
    {
        if (_suppressComboEvents) return;
        if (_connectionCombo.SelectedItem is not ConnectionProfile profile) return;
        if (_databaseCombo.SelectedItem is not string dbName || string.IsNullOrWhiteSpace(dbName)) return;

        profile.Database = dbName;
        _settingsStore.Save(_settings);
        await LoadAndMaybeRefreshSchemaAsync();
    }

    private async Task OnSavedQueryChangedAsync()
    {
        if (_suppressComboEvents) return;
        if (_queryCombo.SelectedItem is not QueryComboItem item) return;

        _settings.ActiveQueryId = item.QueryId;

        if (item.QueryId is null)
        {
            _sqlEditor.SqlText = _settings.LastAdHocSql;
            await LoadCachedResultAsync(AdHocCacheKey);
            return;
        }

        var saved = _settings.SavedQueries.FirstOrDefault(q => q.Id == item.QueryId);
        if (saved is null) return;

        if (!string.IsNullOrEmpty(saved.ConnectionId))
        {
            int connIdx = _settings.Connections.FindIndex(c => c.Id == saved.ConnectionId);
            if (connIdx >= 0 && _connectionCombo.SelectedIndex != connIdx)
            {
                _suppressComboEvents = true;
                _connectionCombo.SelectedIndex = connIdx;
                _settings.ActiveConnectionId = saved.ConnectionId;
                _suppressComboEvents = false;
                await LoadDatabasesForActiveConnectionAsync();
            }
        }

        if (!string.IsNullOrWhiteSpace(saved.Database) &&
            _connectionCombo.SelectedItem is ConnectionProfile activeProfile)
        {
            activeProfile.Database = saved.Database;
            _suppressComboEvents = true;
            int dbIdx = -1;
            for (int i = 0; i < _databaseCombo.Items.Count; i++)
            {
                if (string.Equals(_databaseCombo.Items[i]?.ToString(), saved.Database, StringComparison.OrdinalIgnoreCase))
                {
                    dbIdx = i;
                    break;
                }
            }
            if (dbIdx >= 0)
            {
                _databaseCombo.SelectedIndex = dbIdx;
            }
            else
            {
                _databaseCombo.Items.Insert(0, saved.Database);
                _databaseCombo.SelectedIndex = 0;
            }
            _suppressComboEvents = false;
        }

        await LoadAndMaybeRefreshSchemaAsync();

        _sqlEditor.SqlText = saved.Sql;
        if (saved.MaxRowsOverride.HasValue)
        {
            _topRowsInput.Value = Math.Clamp(saved.MaxRowsOverride.Value, 1, 5000);
        }

        await LoadCachedResultAsync(saved.Id);
    }

    private async Task LoadCachedResultAsync(string cacheKey)
    {
        var cached = await _cacheStore.LoadAsync(cacheKey);
        if (cached is null)
        {
            ClearGrid();
            SetBaseStatus("Sem cache local ainda — pressione F5 para executar.", DBeaverDarkTheme.MutedForeground);
            return;
        }

        DisplayResult(cached.ToResultTable(fromCache: true));
    }

    private async Task RunOrCancelAsync()
    {
        if (_queryCts is not null)
        {
            _queryCts.Cancel();
            return;
        }

        if (_connectionCombo.SelectedItem is not ConnectionProfile profile)
        {
            SetBaseStatus("Configure uma conexão SQL Server em ⚙ Config antes de executar.", DBeaverDarkTheme.WarningForeground);
            return;
        }

        string sql = _sqlEditor.EffectiveSqlToRun;
        var validation = SqlReadOnlyValidator.Validate(sql);
        if (!validation.IsValid)
        {
            SetBaseStatus(validation.ErrorMessage ?? "Consulta bloqueada.", DBeaverDarkTheme.ErrorForeground);
            return;
        }

        _queryCts = new CancellationTokenSource();
        _runButton.Text = "■ Cancelar";
        _runButton.BackColor = Color.FromArgb(165, 55, 55);
        SetBaseStatus("Executando consulta assíncrona...", DBeaverDarkTheme.SqlVariable);

        try
        {
            int maxRows = (int)_topRowsInput.Value;
            string? activeDb = _databaseCombo.SelectedItem as string;
            var result = await _sqlService.ExecuteReadOnlyAsync(
                profile,
                sql,
                maxRows,
                _settings.ConnectionTimeoutSeconds,
                _settings.CommandTimeoutSeconds,
                _queryCts.Token,
                activeDb);

            DisplayResult(result);

            string cacheKey = GetActiveCacheKey();
            await _cacheStore.SaveAsync(cacheKey, profile.Id, _sqlEditor.SqlText, result);

            if (cacheKey != AdHocCacheKey)
            {
                var saved = _settings.SavedQueries.FirstOrDefault(q => q.Id == cacheKey);
                if (saved is not null)
                {
                    saved.Sql = _sqlEditor.SqlText;
                    saved.LastExecutedAt = result.ExecutedAt;
                    _settingsStore.Save(_settings);
                }
            }
        }
        catch (OperationCanceledException)
        {
            SetBaseStatus("Consulta cancelada.", DBeaverDarkTheme.WarningForeground);
        }
        catch (Exception ex)
        {
            SetBaseStatus($"Erro SQL: {ex.Message}", DBeaverDarkTheme.ErrorForeground);
        }
        finally
        {
            _queryCts.Dispose();
            _queryCts = null;
            _runButton.Text = "▶ Executar (F5)";
            _runButton.BackColor = DBeaverDarkTheme.AccentGreen;
        }
    }

    private async Task LoadAndMaybeRefreshSchemaAsync()
    {
        if (_connectionCombo.SelectedItem is not ConnectionProfile profile)
        {
            _currentSchema = null;
            _sqlEditor.SetSchema(null);
            return;
        }

        string? activeDb = _databaseCombo.SelectedItem as string ?? profile.Database;
        _currentSchema = await _schemaService.LoadCachedAsync(profile.Id, activeDb);
        _sqlEditor.SetSchema(_currentSchema);

        bool stale = _currentSchema is null || (DateTimeOffset.Now - _currentSchema.UpdatedAt) > TimeSpan.FromMinutes(20);
        if (stale)
        {
            await RefreshActiveSchemaAsync(force: false);
        }
    }

    private async Task RefreshActiveSchemaAsync(bool force)
    {
        if (_connectionCombo.SelectedItem is not ConnectionProfile profile) return;

        _schemaCts?.Cancel();
        _schemaCts = new CancellationTokenSource();
        var ct = _schemaCts.Token;
        string? activeDb = _databaseCombo.SelectedItem as string ?? profile.Database;

        try
        {
            if (force)
            {
                ShowToast("Atualizando tabelas/colunas...", DBeaverDarkTheme.SqlVariable);
            }

            var schema = await _schemaService.RefreshFromServerAsync(profile, _settings.ConnectionTimeoutSeconds, ct, activeDb);
            if (!ct.IsCancellationRequested &&
                _connectionCombo.SelectedItem is ConnectionProfile current &&
                current.Id == profile.Id)
            {
                _currentSchema = schema;
                _sqlEditor.SetSchema(schema);
                if (force)
                {
                    ShowToast($"Schema atualizado ({schema.Tables.Count} tabelas).", DBeaverDarkTheme.SuccessForeground);
                }
            }
        }
        catch
        {
            if (force)
            {
                ShowToast("Não foi possível atualizar metadados do schema.", DBeaverDarkTheme.WarningForeground);
            }
        }
    }

    private void DisplayResult(QueryResultTable result)
    {
        _currentResult = result;
        _grid.SuspendLayout();
        _grid.RowCount = 0;
        _grid.Columns.Clear();

        foreach (var col in result.Columns)
        {
            var gridCol = new DataGridViewTextBoxColumn
            {
                Name = col.Name,
                HeaderText = col.Name,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                Width = 140
            };

            if (col.IsNumeric)
            {
                gridCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }

            _grid.Columns.Add(gridCol);
        }

        ApplyInMemoryFilter();
        AutoFitColumnsFast();
        _grid.ResumeLayout();
    }

    private void ClearGrid()
    {
        _currentResult = null;
        _filteredIndices = [];
        _grid.RowCount = 0;
        _grid.Columns.Clear();
    }

    private void ApplyInMemoryFilter()
    {
        if (_currentResult is null)
        {
            _filteredIndices = [];
            _grid.RowCount = 0;
            return;
        }

        _filteredIndices = ResultFilter.FilterRowIndices(_currentResult, _filterBox.Text);
        _grid.RowCount = _filteredIndices.Count;
        _grid.Invalidate();

        string sourceTag = _currentResult.FromCache ? "Cache" : "Ao vivo";
        if (!string.IsNullOrWhiteSpace(_filterBox.Text))
        {
            SetBaseStatus(
                $"{sourceTag} • {_currentResult.ExecutedAt:dd/MM HH:mm:ss} • {_filteredIndices.Count}/{_currentResult.Rows.Count} filtradas",
                DBeaverDarkTheme.SqlTable);
        }
        else
        {
            string truncTag = _currentResult.Truncated ? " (limite)" : string.Empty;
            SetBaseStatus(
                $"{sourceTag} • {_currentResult.ExecutedAt:dd/MM HH:mm:ss} • {_currentResult.Rows.Count} linhas{truncTag} • {_currentResult.ElapsedMs} ms",
                _currentResult.FromCache ? DBeaverDarkTheme.MutedForeground : DBeaverDarkTheme.SuccessForeground);
        }
    }

    private void AutoFitColumnsFast()
    {
        if (_grid.Columns.Count == 0 || _currentResult is null) return;

        using var g = _grid.CreateGraphics();
        var font = _grid.DefaultCellStyle.Font ?? Font;
        int sampleRows = Math.Min(_currentResult.Rows.Count, 30);

        for (int c = 0; c < _grid.Columns.Count; c++)
        {
            int width = TextRenderer.MeasureText(g, _grid.Columns[c].HeaderText, _grid.ColumnHeadersDefaultCellStyle.Font ?? font).Width + 24;
            for (int r = 0; r < sampleRows; r++)
            {
                string? val = _currentResult.Rows[r][c];
                if (string.IsNullOrEmpty(val)) continue;
                string sample = val.Length > 60 ? val[..60] : val;
                int cellWidth = TextRenderer.MeasureText(g, sample, font).Width + 18;
                if (cellWidth > width) width = cellWidth;
            }
            _grid.Columns[c].Width = Math.Clamp(width, 65, 360);
        }
    }

    private void OnGridCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_currentResult is null || e.RowIndex < 0 || e.RowIndex >= _filteredIndices.Count) return;
        int realRow = _filteredIndices[e.RowIndex];
        if (e.ColumnIndex < 0 || e.ColumnIndex >= _currentResult.Columns.Count) return;
        e.Value = _currentResult.Rows[realRow][e.ColumnIndex];
    }

    private void OnGridCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.Value is null)
        {
            e.Value = "NULL";
            e.CellStyle ??= new DataGridViewCellStyle();
            e.CellStyle.ForeColor = DBeaverDarkTheme.NullForeground;
            e.CellStyle.Font = DBeaverDarkTheme.CreateCodeFont(9.5f, FontStyle.Italic);
            e.FormattingApplied = true;
        }
    }

    private void OnGridRowPostPaint(object? sender, DataGridViewRowPostPaintEventArgs e)
    {
        string rowNum = (e.RowIndex + 1).ToString();
        var bounds = new Rectangle(e.RowBounds.Left, e.RowBounds.Top, _grid.RowHeadersWidth - 4, e.RowBounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            rowNum,
            _grid.RowHeadersDefaultCellStyle.Font ?? Font,
            bounds,
            DBeaverDarkTheme.MutedForeground,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    private void OnGridCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || _currentResult is null) return;
        int realRow = _filteredIndices[e.RowIndex];
        string? raw = _currentResult.Rows[realRow][e.ColumnIndex];
        SetClipboardText(raw ?? string.Empty, "Célula copiada!");
    }

    private void CopySelectedCells()
    {
        if (_currentResult is null || _grid.SelectedCells.Count == 0) return;

        if (_grid.SelectedCells.Count == 1)
        {
            var cell = _grid.SelectedCells[0];
            int realRow = _filteredIndices[cell.RowIndex];
            string? raw = _currentResult.Rows[realRow][cell.ColumnIndex];
            SetClipboardText(raw ?? string.Empty, "Célula copiada!");
            return;
        }

        var byRow = _grid.SelectedCells.Cast<DataGridViewCell>()
            .GroupBy(c => c.RowIndex)
            .OrderBy(g => g.Key);

        var lines = new List<string>();
        foreach (var rowGroup in byRow)
        {
            int realRow = _filteredIndices[rowGroup.Key];
            var vals = rowGroup.OrderBy(c => c.ColumnIndex)
                .Select(c => (_currentResult.Rows[realRow][c.ColumnIndex] ?? string.Empty)
                    .Replace('\t', ' ')
                    .Replace('\r', ' ')
                    .Replace('\n', ' '));
            lines.Add(string.Join('\t', vals));
        }

        SetClipboardText(string.Join(Environment.NewLine, lines), "Seleção copiada (TSV)!");
    }

    private void CopySelectedRowsTsv(bool includeHeader)
    {
        var rows = GetSelectedRowPayloads();
        if (_currentResult is null || rows.Count == 0) return;
        string text = ClipboardFormatter.FormatRowsAsTsv(_currentResult.Columns, rows, includeHeader);
        SetClipboardText(text, includeHeader ? "Linha + cabeçalho copiados (TSV)!" : "Linha copiada (TSV)!");
    }

    private void CopySelectedRowsCsv(bool includeHeader)
    {
        var rows = GetSelectedRowPayloads();
        if (_currentResult is null || rows.Count == 0) return;
        string text = ClipboardFormatter.FormatRowsAsCsv(_currentResult.Columns, rows, includeHeader);
        SetClipboardText(text, "Linha copiada (CSV)!");
    }

    private void CopyAllFilteredTsv()
    {
        if (_currentResult is null || _filteredIndices.Count == 0) return;
        var rows = _filteredIndices.Select(i => _currentResult.Rows[i]);
        string text = ClipboardFormatter.FormatRowsAsTsv(_currentResult.Columns, rows, includeHeader: true);
        SetClipboardText(text, $"{_filteredIndices.Count} linhas copiadas (TSV)!");
    }

    private void CopyAllFilteredCsv()
    {
        if (_currentResult is null || _filteredIndices.Count == 0) return;
        var rows = _filteredIndices.Select(i => _currentResult.Rows[i]);
        string text = ClipboardFormatter.FormatRowsAsCsv(_currentResult.Columns, rows, includeHeader: true);
        SetClipboardText(text, $"{_filteredIndices.Count} linhas copiadas (CSV)!");
    }

    private List<string?[]> GetSelectedRowPayloads()
    {
        if (_currentResult is null) return [];

        var rowIndices = _grid.SelectedCells.Cast<DataGridViewCell>()
            .Select(c => c.RowIndex)
            .Distinct()
            .OrderBy(i => i)
            .ToList();

        if (rowIndices.Count == 0 && _grid.CurrentCell is not null)
        {
            rowIndices.Add(_grid.CurrentCell.RowIndex);
        }

        return rowIndices
            .Where(i => i >= 0 && i < _filteredIndices.Count)
            .Select(i => _currentResult.Rows[_filteredIndices[i]])
            .ToList();
    }

    private void SetClipboardText(string text, string toastMessage)
    {
        try
        {
            if (string.IsNullOrEmpty(text)) Clipboard.Clear();
            else Clipboard.SetText(text);
            ShowToast(toastMessage, DBeaverDarkTheme.SuccessForeground);
        }
        catch (Exception ex)
        {
            ShowToast($"Falha ao copiar: {ex.Message}", DBeaverDarkTheme.ErrorForeground);
        }
    }

    private void SaveCurrentQuery()
    {
        string sql = _sqlEditor.SqlText;
        if (string.IsNullOrWhiteSpace(sql))
        {
            ShowToast("Nada para salvar.", DBeaverDarkTheme.WarningForeground);
            return;
        }

        string? activeId = (_queryCombo.SelectedItem as QueryComboItem)?.QueryId;
        var existing = activeId is not null
            ? _settings.SavedQueries.FirstOrDefault(q => q.Id == activeId)
            : null;

        _suppressAutoHide = true;
        TopMost = false;
        try
        {
            using var dialog = new SaveQueryDialog(existing?.Name ?? string.Empty);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            string activeConnId = (_connectionCombo.SelectedItem as ConnectionProfile)?.Id ?? string.Empty;
            string? activeDb = _databaseCombo.SelectedItem as string;

            if (existing is not null && existing.Name.Equals(dialog.QueryName, StringComparison.OrdinalIgnoreCase))
            {
                existing.Sql = sql;
                existing.ConnectionId = activeConnId;
                existing.Database = activeDb;
                existing.MaxRowsOverride = (int)_topRowsInput.Value;
            }
            else
            {
                var created = new SavedQuery
                {
                    Name = dialog.QueryName,
                    ConnectionId = activeConnId,
                    Database = activeDb,
                    Sql = sql,
                    MaxRowsOverride = (int)_topRowsInput.Value
                };
                _settings.SavedQueries.Add(created);
                _settings.ActiveQueryId = created.Id;
            }

            _settingsStore.Save(_settings);
            PopulateSelectors();
            ShowToast("Query salva!", DBeaverDarkTheme.SuccessForeground);
        }
        finally
        {
            TopMost = _isPinned;
            _suppressAutoHide = false;
        }
    }

    private void OpenSettings()
    {
        _suppressAutoHide = true;
        TopMost = false;
        try
        {
            ShowAndFocus();
            using var settingsForm = new SettingsForm(_settings, _sqlService, _cacheStore);
            if (settingsForm.ShowDialog(this) == DialogResult.OK)
            {
                _settings = settingsForm.UpdatedSettings;
                _settingsStore.Save(_settings);
                _topRowsInput.Value = Math.Clamp(_settings.DefaultMaxRows, 1, 5000);
                RegisterConfiguredHotkey();
                PopulateSelectors();
                _ = LoadDatabasesForActiveConnectionAsync();
                _ = LoadAndMaybeRefreshSchemaAsync();
                ShowToast("Configurações salvas!", DBeaverDarkTheme.SuccessForeground);
            }
        }
        finally
        {
            TopMost = _isPinned;
            _suppressAutoHide = false;
        }
    }

    private void TogglePin()
    {
        _isPinned = !_isPinned;
        TopMost = _isPinned;
        _pinButton.BackColor = _isPinned ? DBeaverDarkTheme.AccentBlue : DBeaverDarkTheme.PanelBackground;
        _pinButton.ForeColor = _isPinned ? Color.White : DBeaverDarkTheme.Foreground;
        _pinButton.Text = _isPinned ? "📌 Fixado" : "📌 Fixar";
    }

    private async Task CheckForUpdatesSilentAsync()
    {
        try
        {
            var result = await _updateService.CheckForUpdatesAsync();
            if (!result.IsUpdateAvailable || IsDisposed) return;

            _availableUpdate = result;
            if (IsHandleCreated)
            {
                BeginInvoke(() =>
                {
                    _updateButton.Text = $"⬇ v{result.LatestVersion}";
                    _updateButton.Visible = true;
                    _updateButton.Parent?.Parent?.PerformLayout();
                    ShowToast($"Nova versão v{result.LatestVersion} disponível!", DBeaverDarkTheme.SqlTable);
                    _trayIcon.ShowBalloonTip(
                        4000,
                        "SQuickL — Atualização disponível",
                        $"Nova versão v{result.LatestVersion} disponível. Abra o SQuickL para atualizar.",
                        ToolTipIcon.Info);
                });
            }
        }
        catch
        {
            // Silent background check
        }
    }

    private async Task InstallAvailableUpdateAsync()
    {
        if (_availableUpdate is null || string.IsNullOrWhiteSpace(_availableUpdate.DownloadUrl)) return;

        _suppressAutoHide = true;
        TopMost = false;
        try
        {
            var confirm = MessageBox.Show(
                this,
                $"Deseja baixar e instalar a versão v{_availableUpdate.LatestVersion} agora?\n(Suas conexões e queries serão mantidas.)",
                "Atualizar SQuickL",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            _updateButton.Enabled = false;
            _updateButton.Text = "Baixando...";
            ShowToast("Baixando atualização...", DBeaverDarkTheme.SqlVariable);

            await _updateService.DownloadAndLaunchInstallerAsync(_availableUpdate.DownloadUrl);
            ExitApplication();
        }
        catch (Exception ex)
        {
            _updateButton.Enabled = true;
            _updateButton.Text = $"⬇ v{_availableUpdate.LatestVersion}";
            ShowToast($"Erro ao atualizar: {ex.Message}", DBeaverDarkTheme.ErrorForeground);
        }
        finally
        {
            TopMost = _isPinned;
            _suppressAutoHide = false;
        }
    }

    private string GetActiveCacheKey()
        => (_queryCombo.SelectedItem as QueryComboItem)?.QueryId ?? AdHocCacheKey;

    private void PersistDraftState()
    {
        if ((_queryCombo.SelectedItem as QueryComboItem)?.QueryId is null)
        {
            _settings.LastAdHocSql = _sqlEditor.SqlText;
        }
        _settings.DefaultMaxRows = (int)_topRowsInput.Value;
        SaveWindowGeometry();
    }

    private void SaveWindowGeometry()
    {
        if (WindowState == FormWindowState.Normal && IsHandleCreated)
        {
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
            _settings.SplitterDistance = _splitContainer.SplitterDistance;
        }
        _settingsStore.Save(_settings);
    }

    private void SetBaseStatus(string message, Color color)
    {
        _baseStatusText = message;
        _baseStatusColor = color;
        if (!_toastTimer.Enabled)
        {
            _statusLabel.Text = message;
            _statusLabel.ForeColor = color;
        }
    }

    private void ShowToast(string message, Color color)
    {
        _statusLabel.Text = message;
        _statusLabel.ForeColor = color;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private static Label CreateFlowLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = DBeaverDarkTheme.MutedForeground,
        Margin = new Padding(0, 6, 4, 0)
    };

    private static ComboBox CreateDarkCombo(int width) => new()
    {
        Width = width,
        DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat,
        BackColor = DBeaverDarkTheme.InputBackground,
        ForeColor = DBeaverDarkTheme.Foreground,
        Margin = new Padding(0, 2, 10, 0)
    };

    private static Button CreateToolbarButton(string text, Color backColor)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(0, 26),
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 1, 6, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = DBeaverDarkTheme.Foreground,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = DBeaverDarkTheme.BorderColor;
        return btn;
    }
}
