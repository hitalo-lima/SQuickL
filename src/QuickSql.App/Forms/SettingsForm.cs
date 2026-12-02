using System.Diagnostics;
using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using QuickSql.App.Controls;
using QuickSql.App.Interop;
using QuickSql.App.Theme;
using QuickSql.Core.Models;
using QuickSql.Core.Security;
using QuickSql.Core.Sql;
using QuickSql.Core.Storage;
using QuickSql.Core.Updates;

namespace QuickSql.App.Forms;

/// <summary>
/// Dark-themed settings dialog for managing SQL Server connections (DPAPI-protected),
/// saved queries, global hotkey, cache folder shortcut, and safety options.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly SqlExecutionService _sqlService;
    private readonly QueryCacheStore _cacheStore;
    private readonly AppSettings _workingCopy;

    public AppSettings UpdatedSettings => _workingCopy;

    private readonly Button[] _tabButtons;
    private readonly Panel[] _tabPanels;

    // Connections tab
    private readonly ListBox _connList;
    private readonly TableLayoutPanel _connRight;
    private readonly Button _delConnBtn;
    private readonly TextBox _connNameBox;
    private readonly TextBox _connServerBox;
    private readonly TextBox _connDbBox;
    private readonly ComboBox _connAuthCombo;
    private readonly TextBox _connUserBox;
    private readonly TextBox _connPassBox;
    private readonly CheckBox _connTrustCertCheck;
    private readonly CheckBox _connEncryptCheck;
    private readonly CheckBox _connReadOnlyIntentCheck;
    private readonly TextBox _connCustomBox;
    private readonly Label _connTestStatus;
    private bool _loadingConnFields;

    // Saved queries tab
    private readonly ListBox _queryList;
    private readonly TableLayoutPanel _queryRight;
    private readonly Button _delQueryBtn;
    private readonly TextBox _queryNameBox;
    private readonly ComboBox _queryConnCombo;
    private readonly ComboBox _queryDbCombo;
    private readonly NumericUpDown _queryTopOverride;
    private readonly CheckBox _queryUseCustomTop;
    private readonly SqlEditorControl _querySqlEditor;
    private bool _loadingQueryFields;

    // General & Hotkey tab
    private readonly CheckBox _hkCtrlCheck;
    private readonly CheckBox _hkShiftCheck;
    private readonly CheckBox _hkAltCheck;
    private readonly CheckBox _hkWinCheck;
    private readonly TextBox _hkKeyBox;
    private uint _hkVirtualKey;
    private readonly NumericUpDown _defaultMaxRowsInput;
    private readonly NumericUpDown _connTimeoutInput;
    private readonly NumericUpDown _cmdTimeoutInput;
    private readonly CheckBox _startMinimizedCheck;

    public SettingsForm(
        AppSettings currentSettings,
        SqlExecutionService sqlService,
        QueryCacheStore cacheStore)
    {
        _sqlService = sqlService;
        _cacheStore = cacheStore;
        _workingCopy = JsonSerializer.Deserialize<AppSettings>(
            JsonSerializer.Serialize(currentSettings)) ?? new AppSettings();

        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ClientSize = new Size(840, 580);
        BackColor = DBeaverDarkTheme.BorderColor;
        Padding = new Padding(1);
        ForeColor = DBeaverDarkTheme.Foreground;
        Font = DBeaverDarkTheme.CreateUiFont();

        var root = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.WindowBackground
        };

        var titleBar = new CustomTitleBar("Configurações — SQuickL", showMinMax: false);
        titleBar.CloseClicked += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        // Dark pill tab bar
        var tabBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = DBeaverDarkTheme.ToolbarBackground,
            Padding = new Padding(12, 6, 12, 6),
            WrapContents = false
        };

        var tabConnBtn = CreateTabButton("Conexões SQL Server", 0);
        var tabQueriesBtn = CreateTabButton("Queries Salvas", 1);
        var tabGeneralBtn = CreateTabButton("Geral & Atalho", 2);
        _tabButtons = [tabConnBtn, tabQueriesBtn, tabGeneralBtn];
        tabBar.Controls.AddRange(_tabButtons);

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.PanelBackground,
            Padding = new Padding(12)
        };

        // --- TAB 1: CONNECTIONS ---
        var panelConn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DBeaverDarkTheme.PanelBackground
        };
        panelConn.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        panelConn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var connLeft = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 12, 0) };
        _connList = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle
        };
        _connList.SelectedIndexChanged += (_, _) => LoadSelectedConnection();
        Win32Native.ApplyDarkScrollbars(_connList);

        var connLeftBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 38,
            Padding = new Padding(0, 8, 0, 0),
            WrapContents = false
        };
        var addConnBtn = CreateButton("Nova", 92, DBeaverDarkTheme.AccentBlue, Color.White);
        addConnBtn.Click += (_, _) => AddNewConnection();
        _delConnBtn = CreateButton("Excluir", 92, DBeaverDarkTheme.ToolbarBackground);
        _delConnBtn.Margin = new Padding(8, 0, 0, 0);
        _delConnBtn.Click += (_, _) => DeleteSelectedConnection();
        connLeftBtns.Controls.AddRange([addConnBtn, _delConnBtn]);
        connLeft.Controls.Add(_connList);
        connLeft.Controls.Add(connLeftBtns);

        _connRight = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 9,
            Padding = new Padding(4, 0, 0, 0)
        };
        var connRight = _connRight;
        connRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        connRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _connNameBox = CreateTextBox();
        _connServerBox = CreateTextBox();
        _connDbBox = CreateTextBox();
        _connAuthCombo = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground
        };
        _connAuthCombo.Items.AddRange(["Windows (Integrada)", "SQL Server (Usuário/Senha)"]);
        _connAuthCombo.SelectedIndexChanged += (_, _) =>
        {
            UpdateAuthInputsEnabled();
            SaveCurrentConnectionFields();
        };

        _connUserBox = CreateTextBox();
        _connPassBox = CreateTextBox();
        _connPassBox.UseSystemPasswordChar = true;

        var checksFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 6, 0, 6)
        };
        _connTrustCertCheck = CreateCheck("TrustServerCertificate");
        _connEncryptCheck = CreateCheck("Encrypt");
        _connReadOnlyIntentCheck = CreateCheck("ApplicationIntent=ReadOnly");
        checksFlow.Controls.AddRange([_connTrustCertCheck, _connEncryptCheck, _connReadOnlyIntentCheck]);

        _connCustomBox = CreateTextBox();
        _connCustomBox.PlaceholderText = "Connection String customizada (opcional)";

        var testFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 10, 0, 0)
        };
        var testConnBtn = CreateButton("Testar Conexão", 136, DBeaverDarkTheme.AccentGreen, Color.White);
        testConnBtn.Click += async (_, _) => await TestSelectedConnectionAsync();
        _connTestStatus = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            ForeColor = DBeaverDarkTheme.MutedForeground,
            Text = string.Empty,
            Margin = new Padding(12, 6, 0, 0)
        };
        testFlow.Controls.AddRange([testConnBtn, _connTestStatus]);

        foreach (var tb in new[] { _connNameBox, _connServerBox, _connDbBox, _connUserBox, _connPassBox, _connCustomBox })
        {
            tb.TextChanged += (_, _) => SaveCurrentConnectionFields();
        }
        foreach (var chk in new[] { _connTrustCertCheck, _connEncryptCheck, _connReadOnlyIntentCheck })
        {
            chk.CheckedChanged += (_, _) => SaveCurrentConnectionFields();
        }

        AddField(connRight, 0, 0, "Nome da conexão:", _connNameBox);
        AddField(connRight, 1, 0, "Servidor / IP:", _connServerBox);
        AddField(connRight, 0, 1, "Banco (Database):", _connDbBox);
        AddField(connRight, 1, 1, "Autenticação:", _connAuthCombo);
        AddField(connRight, 0, 2, "Usuário:", _connUserBox);
        AddField(connRight, 1, 2, "Senha (DPAPI):", _connPassBox);

        connRight.Controls.Add(checksFlow, 0, 3);
        connRight.SetColumnSpan(checksFlow, 2);

        AddField(connRight, 0, 4, "Connection String customizada (opcional):", _connCustomBox, colSpan: 2);

        connRight.Controls.Add(testFlow, 0, 5);
        connRight.SetColumnSpan(testFlow, 2);

        var securityHintLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            ForeColor = DBeaverDarkTheme.MutedForeground,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
            Margin = new Padding(0, 10, 0, 0),
            Text = "Dica de segurança: use um login SQL com permissão apenas db_datareader (ApplicationIntent=ReadOnly só atua em AlwaysOn AG)."
        };
        connRight.Controls.Add(securityHintLabel, 0, 6);
        connRight.SetColumnSpan(securityHintLabel, 2);

        panelConn.Controls.Add(connLeft, 0, 0);
        panelConn.Controls.Add(connRight, 1, 0);

        // --- TAB 2: SAVED QUERIES ---
        var panelQueries = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DBeaverDarkTheme.PanelBackground,
            Visible = false
        };
        panelQueries.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        panelQueries.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var queryLeft = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 12, 0) };
        _queryList = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle
        };
        _queryList.SelectedIndexChanged += (_, _) => LoadSelectedQuery();
        Win32Native.ApplyDarkScrollbars(_queryList);

        var queryLeftBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 38,
            Padding = new Padding(0, 8, 0, 0),
            WrapContents = false
        };
        var addQueryBtn = CreateButton("Nova", 92, DBeaverDarkTheme.AccentBlue, Color.White);
        addQueryBtn.Click += (_, _) => AddNewQuery();
        _delQueryBtn = CreateButton("Excluir", 92, DBeaverDarkTheme.ToolbarBackground);
        _delQueryBtn.Margin = new Padding(8, 0, 0, 0);
        _delQueryBtn.Click += (_, _) => DeleteSelectedQuery();
        queryLeftBtns.Controls.AddRange([addQueryBtn, _delQueryBtn]);
        queryLeft.Controls.Add(_queryList);
        queryLeft.Controls.Add(queryLeftBtns);

        _queryRight = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(4, 0, 0, 0)
        };
        var queryRight = _queryRight;
        queryRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        queryRight.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        queryRight.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        queryRight.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        queryRight.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        queryRight.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _queryNameBox = CreateTextBox();
        _queryConnCombo = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground
        };

        _queryDbCombo = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDown,
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground
        };

        var topOverrideFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 18, 0, 4)
        };
        _queryUseCustomTop = CreateCheck("Sobrescrever TOP:");
        _queryUseCustomTop.Margin = new Padding(0, 4, 8, 0);
        _queryTopOverride = new NumericUpDown
        {
            Width = 85,
            Minimum = 1,
            Maximum = 5000,
            Value = 50,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle
        };
        topOverrideFlow.Controls.AddRange([_queryUseCustomTop, _queryTopOverride]);

        _querySqlEditor = new SqlEditorControl
        {
            Dock = DockStyle.Fill
        };

        _queryNameBox.TextChanged += (_, _) => SaveCurrentQueryFields();
        _queryConnCombo.SelectedIndexChanged += async (_, _) =>
        {
            SaveCurrentQueryFields();
            await LoadDatabasesForQueryConnectionAsync();
        };
        _queryDbCombo.TextChanged += (_, _) => SaveCurrentQueryFields();
        _queryDbCombo.SelectedIndexChanged += (_, _) => SaveCurrentQueryFields();
        _queryUseCustomTop.CheckedChanged += (_, _) =>
        {
            _queryTopOverride.Enabled = _queryUseCustomTop.Checked;
            SaveCurrentQueryFields();
        };
        _queryTopOverride.ValueChanged += (_, _) => SaveCurrentQueryFields();
        _querySqlEditor.SqlTextChanged += (_, _) => SaveCurrentQueryFields();

        AddField(queryRight, 0, 0, "Nome da query:", _queryNameBox);
        AddField(queryRight, 1, 0, "Conexão:", _queryConnCombo);
        AddField(queryRight, 0, 1, "Banco (Database):", _queryDbCombo);

        queryRight.Controls.Add(topOverrideFlow, 1, 1);
        queryRight.Controls.Add(_querySqlEditor, 0, 2);
        queryRight.SetColumnSpan(_querySqlEditor, 2);

        panelQueries.Controls.Add(queryLeft, 0, 0);
        panelQueries.Controls.Add(queryRight, 1, 0);

        // --- TAB 3: GENERAL & HOTKEY ---
        var panelGeneral = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = DBeaverDarkTheme.PanelBackground,
            Padding = new Padding(8)
        };

        var hkLabel = CreateMutedLabel("Atalho Global:");
        var hkFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 4, 0, 14)
        };
        _hkCtrlCheck = CreateCheck("Ctrl");
        _hkShiftCheck = CreateCheck("Shift");
        _hkAltCheck = CreateCheck("Alt");
        _hkWinCheck = CreateCheck("Win");
        _hkVirtualKey = _workingCopy.Hotkey.VirtualKey;
        _hkKeyBox = new TextBox
        {
            Width = 100,
            ReadOnly = true,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = HorizontalAlignment.Center,
            Text = ((Keys)_hkVirtualKey).ToString(),
            Margin = new Padding(6, 2, 8, 0)
        };
        _hkKeyBox.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
                return;
            _hkVirtualKey = (uint)e.KeyCode;
            _hkKeyBox.Text = e.KeyCode.ToString();
            if (e.Control) _hkCtrlCheck.Checked = true;
            if (e.Shift) _hkShiftCheck.Checked = true;
            if (e.Alt) _hkAltCheck.Checked = true;
        };

        var presetCtrlShiftQ = CreateButton("Usar Ctrl+Shift+Q", 136, DBeaverDarkTheme.ToolbarBackground);
        presetCtrlShiftQ.Margin = new Padding(4, 0, 6, 0);
        presetCtrlShiftQ.Click += (_, _) =>
        {
            _hkCtrlCheck.Checked = true;
            _hkShiftCheck.Checked = true;
            _hkAltCheck.Checked = false;
            _hkWinCheck.Checked = false;
            _hkVirtualKey = (uint)Keys.Q;
            _hkKeyBox.Text = "Q";
        };

        var presetWinQ = CreateButton("Tentar Win+Q", 114, DBeaverDarkTheme.ToolbarBackground);
        presetWinQ.Click += (_, _) =>
        {
            _hkCtrlCheck.Checked = false;
            _hkShiftCheck.Checked = false;
            _hkAltCheck.Checked = false;
            _hkWinCheck.Checked = true;
            _hkVirtualKey = (uint)Keys.Q;
            _hkKeyBox.Text = "Q";
        };
        hkFlow.Controls.AddRange([_hkCtrlCheck, _hkShiftCheck, _hkAltCheck, _hkWinCheck, _hkKeyBox, presetCtrlShiftQ, presetWinQ]);

        var limitsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0, 0, 0, 10)
        };
        limitsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        limitsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _defaultMaxRowsInput = CreateNumeric(1, 5000, _workingCopy.DefaultMaxRows);
        _connTimeoutInput = CreateNumeric(1, 60, _workingCopy.ConnectionTimeoutSeconds);
        _cmdTimeoutInput = CreateNumeric(1, 120, _workingCopy.CommandTimeoutSeconds);

        limitsGrid.Controls.Add(CreateMutedLabel("Limite padrão de linhas (TOP):"), 0, 0);
        limitsGrid.Controls.Add(_defaultMaxRowsInput, 1, 0);
        limitsGrid.Controls.Add(CreateMutedLabel("Timeout de conexão (segundos):"), 0, 1);
        limitsGrid.Controls.Add(_connTimeoutInput, 1, 1);
        limitsGrid.Controls.Add(CreateMutedLabel("Timeout de comando (segundos):"), 0, 2);
        limitsGrid.Controls.Add(_cmdTimeoutInput, 1, 2);

        _startMinimizedCheck = CreateCheck("Iniciar minimizado na bandeja do sistema (System Tray)");
        _startMinimizedCheck.Checked = _workingCopy.StartMinimizedToTray;
        _startMinimizedCheck.Margin = new Padding(0, 6, 0, 14);

        // Cache location shortcut
        var cacheLabel = CreateMutedLabel("Pasta do cache local:");
        var cacheFlow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Width = 760,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 4, 0, 10)
        };
        cacheFlow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cacheFlow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        cacheFlow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var cachePathBox = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = DBeaverDarkTheme.InputBackground,
            ForeColor = DBeaverDarkTheme.SqlTable,
            BorderStyle = BorderStyle.FixedSingle,
            Text = AppPaths.QueryCacheDirectory,
            Margin = new Padding(0, 3, 8, 0)
        };

        var openCacheBtn = CreateButton("Abrir Pasta", 104, DBeaverDarkTheme.AccentBlue, Color.White);
        openCacheBtn.Margin = new Padding(0, 0, 6, 0);
        openCacheBtn.Click += (_, _) => OpenCacheFolder();

        var copyCacheBtn = CreateButton("Copiar", 76, DBeaverDarkTheme.ToolbarBackground);
        copyCacheBtn.Click += (_, _) => Clipboard.SetText(AppPaths.QueryCacheDirectory);

        cacheFlow.Controls.Add(cachePathBox, 0, 0);
        cacheFlow.Controls.Add(openCacheBtn, 1, 0);
        cacheFlow.Controls.Add(copyCacheBtn, 2, 0);

        var clearCacheBtn = CreateButton("Limpar Cache Local de Queries", 230, DBeaverDarkTheme.ToolbarBackground);
        clearCacheBtn.Margin = new Padding(0, 8, 0, 0);
        clearCacheBtn.Click += (_, _) =>
        {
            _cacheStore.ClearAll();
            MessageBox.Show(this, "Cache local limpo com sucesso.", "SQuickL", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        panelGeneral.Controls.Add(hkLabel, 0, 0);
        panelGeneral.Controls.Add(hkFlow, 0, 1);
        panelGeneral.Controls.Add(limitsGrid, 0, 2);
        panelGeneral.Controls.Add(_startMinimizedCheck, 0, 3);
        panelGeneral.Controls.Add(cacheLabel, 0, 4);
        panelGeneral.Controls.Add(cacheFlow, 0, 5);

        var generalWrap = new Panel { Dock = DockStyle.Fill, Visible = false };
        var clearFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 0, 0, 0), WrapContents = false };
        var checkUpdateBtn = CreateButton("Verificar Atualizações", 170, DBeaverDarkTheme.ToolbarBackground);
        checkUpdateBtn.Margin = new Padding(10, 8, 0, 0);
        var versionLbl = CreateMutedLabel($"Versão v{GitHubUpdateService.GetCurrentVersionString()}");
        versionLbl.Margin = new Padding(12, 13, 0, 0);
        checkUpdateBtn.Click += async (_, _) =>
        {
            checkUpdateBtn.Enabled = false;
            versionLbl.Text = "Verificando...";
            try
            {
                var updater = new GitHubUpdateService();
                var res = await updater.CheckForUpdatesAsync();
                if (!res.IsUpdateAvailable)
                {
                    versionLbl.Text = $"Versão v{res.CurrentVersion} (atualizada)";
                    versionLbl.ForeColor = DBeaverDarkTheme.SuccessForeground;
                }
                else
                {
                    versionLbl.Text = $"Nova versão v{res.LatestVersion} disponível!";
                    versionLbl.ForeColor = DBeaverDarkTheme.SqlTable;
                    var ask = MessageBox.Show(
                        this,
                        $"Nova versão v{res.LatestVersion} disponível! Deseja baixar e instalar agora?",
                        "Atualização SQuickL",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);
                    if (ask == DialogResult.Yes && !string.IsNullOrWhiteSpace(res.DownloadUrl))
                    {
                        await updater.DownloadAndLaunchInstallerAsync(res.DownloadUrl);
                        Application.Exit();
                    }
                }
            }
            catch (Exception ex)
            {
                versionLbl.Text = $"Erro: {ex.Message}";
                versionLbl.ForeColor = DBeaverDarkTheme.ErrorForeground;
            }
            finally
            {
                checkUpdateBtn.Enabled = true;
            }
        };

        clearFlow.Controls.AddRange([clearCacheBtn, checkUpdateBtn, versionLbl]);
        generalWrap.Controls.Add(clearFlow);
        generalWrap.Controls.Add(panelGeneral);

        _tabPanels = [panelConn, panelQueries, generalWrap];
        contentHost.Controls.AddRange(_tabPanels);

        // Footer
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = DBeaverDarkTheme.ToolbarBackground,
            Padding = new Padding(12, 9, 12, 9),
            WrapContents = false
        };

        var cancelBtn = CreateButton("Cancelar", 92, DBeaverDarkTheme.PanelBackground);
        cancelBtn.DialogResult = DialogResult.Cancel;

        var okBtn = CreateButton("Salvar Configurações", 160, DBeaverDarkTheme.AccentBlue, Color.White);
        okBtn.Margin = new Padding(0, 0, 8, 0);
        okBtn.Click += (_, _) => ApplyGeneralAndAccept();

        footer.Controls.AddRange([cancelBtn, okBtn]);

        root.Controls.Add(contentHost);
        root.Controls.Add(footer);
        root.Controls.Add(tabBar);
        root.Controls.Add(titleBar);
        Controls.Add(root);

        CancelButton = cancelBtn;

        SelectTab(0);
        LoadHotkeyControls();
        RefreshConnectionList();
        RefreshQueryList();
    }

    private void SelectTab(int index)
    {
        for (int i = 0; i < _tabPanels.Length; i++)
        {
            bool active = i == index;
            _tabPanels[i].Visible = active;
            _tabButtons[i].BackColor = active ? DBeaverDarkTheme.AccentBlue : DBeaverDarkTheme.PanelBackground;
            _tabButtons[i].ForeColor = active ? Color.White : DBeaverDarkTheme.Foreground;
        }
    }

    private Button CreateTabButton(string text, int index)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(120, 30),
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = DBeaverDarkTheme.PanelBackground,
            ForeColor = DBeaverDarkTheme.Foreground,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderColor = DBeaverDarkTheme.BorderColor;
        btn.Click += (_, _) => SelectTab(index);
        return btn;
    }

    private static void OpenCacheFolder()
    {
        Directory.CreateDirectory(AppPaths.QueryCacheDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.QueryCacheDirectory)
        {
            UseShellExecute = true
        });
    }

    private void LoadHotkeyControls()
    {
        uint m = _workingCopy.Hotkey.Modifiers;
        _hkCtrlCheck.Checked = (m & 2) != 0;
        _hkShiftCheck.Checked = (m & 4) != 0;
        _hkAltCheck.Checked = (m & 1) != 0;
        _hkWinCheck.Checked = (m & 8) != 0;
    }

    private void RefreshConnectionList(string? selectId = null)
    {
        _connList.Items.Clear();
        foreach (var c in _workingCopy.Connections)
        {
            _connList.Items.Add(c);
        }

        if (_connList.Items.Count > 0)
        {
            int idx = selectId is not null
                ? _workingCopy.Connections.FindIndex(c => c.Id == selectId)
                : 0;
            _connList.SelectedIndex = Math.Max(0, idx);
        }
        else
        {
            LoadSelectedConnection();
        }

        RefreshQueryConnectionCombo();
    }

    private void RefreshQueryConnectionCombo()
    {
        _loadingQueryFields = true;
        _queryConnCombo.Items.Clear();
        foreach (var c in _workingCopy.Connections)
        {
            _queryConnCombo.Items.Add(c);
        }
        _loadingQueryFields = false;
    }

    private void LoadSelectedConnection()
    {
        if (_loadingConnFields) return;
        _loadingConnFields = true;
        try
        {
            if (_connList.SelectedItem is not ConnectionProfile profile)
            {
                _connRight.Enabled = false;
                _delConnBtn.Enabled = false;
                _connNameBox.Text = string.Empty;
                _connServerBox.Text = string.Empty;
                _connDbBox.Text = string.Empty;
                _connAuthCombo.SelectedIndex = 0;
                _connUserBox.Text = string.Empty;
                _connPassBox.Text = string.Empty;
                _connCustomBox.Text = string.Empty;
                _connTrustCertCheck.Checked = true;
                _connEncryptCheck.Checked = false;
                _connReadOnlyIntentCheck.Checked = false;
                return;
            }

            _connRight.Enabled = true;
            _delConnBtn.Enabled = true;

            _connNameBox.Text = profile.Name;
            _connServerBox.Text = profile.Server;
            _connDbBox.Text = profile.Database;
            _connAuthCombo.SelectedIndex = profile.AuthMode == AuthMode.WindowsIntegrated ? 0 : 1;
            _connUserBox.Text = profile.Username;
            _connPassBox.Text = DpapiSecretProtector.Unprotect(profile.EncryptedPassword);
            _connCustomBox.Text = DpapiSecretProtector.Unprotect(profile.EncryptedCustomConnectionString);
            _connTrustCertCheck.Checked = profile.TrustServerCertificate;
            _connEncryptCheck.Checked = profile.Encrypt;
            _connReadOnlyIntentCheck.Checked = profile.ReadOnlyApplicationIntent;
            UpdateAuthInputsEnabled();
        }
        finally
        {
            _loadingConnFields = false;
        }
    }

    private void SaveCurrentConnectionFields()
    {
        if (_loadingConnFields || _connList.SelectedItem is not ConnectionProfile profile) return;

        string prevDisplay = profile.ToString();
        profile.Name = _connNameBox.Text.Trim();
        profile.Server = _connServerBox.Text.Trim();
        profile.Database = _connDbBox.Text.Trim();
        profile.AuthMode = _connAuthCombo.SelectedIndex == 0
            ? AuthMode.WindowsIntegrated
            : AuthMode.SqlAuthentication;
        profile.Username = _connUserBox.Text.Trim();
        profile.EncryptedPassword = string.IsNullOrEmpty(_connPassBox.Text)
            ? null
            : DpapiSecretProtector.Protect(_connPassBox.Text);
        profile.EncryptedCustomConnectionString = string.IsNullOrWhiteSpace(_connCustomBox.Text)
            ? null
            : DpapiSecretProtector.Protect(_connCustomBox.Text.Trim());
        profile.TrustServerCertificate = _connTrustCertCheck.Checked;
        profile.Encrypt = _connEncryptCheck.Checked;
        profile.ReadOnlyApplicationIntent = _connReadOnlyIntentCheck.Checked;

        if (!string.Equals(prevDisplay, profile.ToString(), StringComparison.Ordinal))
        {
            int idx = _connList.SelectedIndex;
            if (idx >= 0)
            {
                _loadingConnFields = true;
                try
                {
                    _connList.Items[idx] = profile;
                    _connList.SelectedIndex = idx;
                }
                finally
                {
                    _loadingConnFields = false;
                }
            }
        }
    }

    private void UpdateAuthInputsEnabled()
    {
        bool sqlAuth = _connAuthCombo.SelectedIndex == 1;
        _connUserBox.Enabled = sqlAuth;
        _connPassBox.Enabled = sqlAuth;
    }

    private void AddNewConnection()
    {
        var profile = new ConnectionProfile
        {
            Name = $"Conexão {_workingCopy.Connections.Count + 1}",
            Server = "localhost",
            Database = "master",
            AuthMode = AuthMode.WindowsIntegrated,
            TrustServerCertificate = true
        };
        _workingCopy.Connections.Add(profile);
        RefreshConnectionList(profile.Id);
    }

    private void DeleteSelectedConnection()
    {
        if (_connList.SelectedItem is not ConnectionProfile profile) return;
        _workingCopy.Connections.Remove(profile);
        RefreshConnectionList();
    }

    private async Task TestSelectedConnectionAsync()
    {
        SaveCurrentConnectionFields();
        if (_connList.SelectedItem is not ConnectionProfile profile) return;

        _connTestStatus.Text = "Testando conexão...";
        _connTestStatus.ForeColor = DBeaverDarkTheme.SqlVariable;

        try
        {
            await _sqlService.TestConnectionAsync(profile, (int)_connTimeoutInput.Value);
            _connTestStatus.Text = "Conexão bem-sucedida!";
            _connTestStatus.ForeColor = DBeaverDarkTheme.SuccessForeground;
        }
        catch (Exception ex)
        {
            _connTestStatus.Text = $"Falha: {ex.Message}";
            _connTestStatus.ForeColor = DBeaverDarkTheme.ErrorForeground;
        }
    }

    private void RefreshQueryList(string? selectId = null)
    {
        _queryList.Items.Clear();
        foreach (var q in _workingCopy.SavedQueries)
        {
            _queryList.Items.Add(q);
        }

        if (_queryList.Items.Count > 0)
        {
            int idx = selectId is not null
                ? _workingCopy.SavedQueries.FindIndex(q => q.Id == selectId)
                : 0;
            _queryList.SelectedIndex = Math.Max(0, idx);
        }
        else
        {
            LoadSelectedQuery();
        }
    }

    private void LoadSelectedQuery()
    {
        if (_loadingQueryFields) return;
        _loadingQueryFields = true;
        try
        {
            if (_queryList.SelectedItem is not SavedQuery query)
            {
                _queryRight.Enabled = false;
                _delQueryBtn.Enabled = false;
                _queryNameBox.Text = string.Empty;
                _queryDbCombo.Items.Clear();
                _queryDbCombo.Text = string.Empty;
                _querySqlEditor.SqlText = string.Empty;
                _queryUseCustomTop.Checked = false;
                _queryTopOverride.Enabled = false;
                return;
            }

            _queryRight.Enabled = true;
            _delQueryBtn.Enabled = true;

            _queryNameBox.Text = query.Name;
            _querySqlEditor.SqlText = query.Sql;
            _queryUseCustomTop.Checked = query.MaxRowsOverride.HasValue;
            _queryTopOverride.Enabled = query.MaxRowsOverride.HasValue;
            _queryTopOverride.Value = Math.Clamp(query.MaxRowsOverride ?? _workingCopy.DefaultMaxRows, 1, 5000);

            int connIdx = _workingCopy.Connections.FindIndex(c => c.Id == query.ConnectionId);
            _queryConnCombo.SelectedIndex = connIdx >= 0 ? connIdx : (_queryConnCombo.Items.Count > 0 ? 0 : -1);

            string effectiveDb = !string.IsNullOrWhiteSpace(query.Database)
                ? query.Database
                : (_queryConnCombo.SelectedItem as ConnectionProfile)?.Database ?? string.Empty;
            _queryDbCombo.Items.Clear();
            if (!string.IsNullOrWhiteSpace(effectiveDb))
            {
                _queryDbCombo.Items.Add(effectiveDb);
            }
            _queryDbCombo.Text = effectiveDb;
        }
        finally
        {
            _loadingQueryFields = false;
        }

        _ = LoadDatabasesForQueryConnectionAsync();
    }

    private async Task LoadDatabasesForQueryConnectionAsync()
    {
        if (_queryConnCombo.SelectedItem is not ConnectionProfile profile) return;

        string currentText = _queryDbCombo.Text;
        try
        {
            var dbs = await _sqlService.ListDatabasesAsync(profile, (int)_connTimeoutInput.Value);
            if (_queryConnCombo.SelectedItem is ConnectionProfile current && current.Id == profile.Id)
            {
                _loadingQueryFields = true;
                try
                {
                    _queryDbCombo.Items.Clear();
                    foreach (var db in dbs)
                    {
                        _queryDbCombo.Items.Add(db);
                    }
                    _queryDbCombo.Text = string.IsNullOrWhiteSpace(currentText) ? profile.Database : currentText;
                }
                finally
                {
                    _loadingQueryFields = false;
                }
            }
        }
        catch
        {
            // Keep manual/default database text if server is unreachable
        }
    }

    private void SaveCurrentQueryFields()
    {
        if (_loadingQueryFields || _queryList.SelectedItem is not SavedQuery query) return;

        string prevName = query.Name;
        query.Name = _queryNameBox.Text.Trim();
        query.Sql = _querySqlEditor.SqlText;
        query.ConnectionId = (_queryConnCombo.SelectedItem as ConnectionProfile)?.Id ?? string.Empty;
        query.Database = string.IsNullOrWhiteSpace(_queryDbCombo.Text) ? null : _queryDbCombo.Text.Trim();
        query.MaxRowsOverride = _queryUseCustomTop.Checked ? (int)_queryTopOverride.Value : null;

        if (!string.Equals(prevName, query.Name, StringComparison.Ordinal))
        {
            int idx = _queryList.SelectedIndex;
            if (idx >= 0)
            {
                _loadingQueryFields = true;
                try
                {
                    _queryList.Items[idx] = query;
                    _queryList.SelectedIndex = idx;
                }
                finally
                {
                    _loadingQueryFields = false;
                }
            }
        }
    }

    private void AddNewQuery()
    {
        var query = new SavedQuery
        {
            Name = $"Query {_workingCopy.SavedQueries.Count + 1}",
            ConnectionId = _workingCopy.Connections.FirstOrDefault()?.Id ?? string.Empty,
            Sql = "SELECT TOP 50 * FROM "
        };
        _workingCopy.SavedQueries.Add(query);
        RefreshQueryList(query.Id);
    }

    private void DeleteSelectedQuery()
    {
        if (_queryList.SelectedItem is not SavedQuery query) return;
        _workingCopy.SavedQueries.Remove(query);
        _cacheStore.Delete(query.Id);
        RefreshQueryList();
    }

    private void ApplyGeneralAndAccept()
    {
        SaveCurrentConnectionFields();
        SaveCurrentQueryFields();

        uint mods = 0;
        if (_hkAltCheck.Checked) mods |= 1;
        if (_hkCtrlCheck.Checked) mods |= 2;
        if (_hkShiftCheck.Checked) mods |= 4;
        if (_hkWinCheck.Checked) mods |= 8;

        if (mods == 0) mods = 2 | 4;

        _workingCopy.Hotkey = new HotkeySetting
        {
            Modifiers = mods,
            VirtualKey = _hkVirtualKey == 0 ? (uint)Keys.Q : _hkVirtualKey
        };

        _workingCopy.DefaultMaxRows = (int)_defaultMaxRowsInput.Value;
        _workingCopy.ConnectionTimeoutSeconds = (int)_connTimeoutInput.Value;
        _workingCopy.CommandTimeoutSeconds = (int)_cmdTimeoutInput.Value;
        _workingCopy.StartMinimizedToTray = _startMinimizedCheck.Checked;

        DialogResult = DialogResult.OK;
        Close();
    }

    private static void AddField(TableLayoutPanel grid, int col, int row, string labelText, Control input, int colSpan = 1)
    {
        var container = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            Margin = new Padding(0, 0, col == 0 && colSpan == 1 ? 10 : 0, 4)
        };
        var lbl = new Label
        {
            Text = labelText,
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = DBeaverDarkTheme.MutedForeground,
            Padding = new Padding(0, 0, 0, 3)
        };
        input.Dock = DockStyle.Top;
        container.Controls.Add(input);
        container.Controls.Add(lbl);

        grid.Controls.Add(container, col, row);
        if (colSpan > 1)
        {
            grid.SetColumnSpan(container, colSpan);
        }
    }

    private static Label CreateMutedLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = DBeaverDarkTheme.MutedForeground,
        Margin = new Padding(0, 5, 0, 4)
    };

    private static TextBox CreateTextBox() => new()
    {
        BackColor = DBeaverDarkTheme.InputBackground,
        ForeColor = DBeaverDarkTheme.Foreground,
        BorderStyle = BorderStyle.FixedSingle
    };

    private static CheckBox CreateCheck(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = DBeaverDarkTheme.Foreground,
        Margin = new Padding(0, 2, 14, 2)
    };

    private static NumericUpDown CreateNumeric(int min, int max, int value) => new()
    {
        Width = 90,
        Minimum = min,
        Maximum = max,
        Value = Math.Clamp(value, min, max),
        BackColor = DBeaverDarkTheme.InputBackground,
        ForeColor = DBeaverDarkTheme.Foreground,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 2, 0, 6)
    };

    private static Button CreateButton(string text, int width, Color back, Color? fore = null)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = false,
            Size = new Size(width, 30),
            Margin = Padding.Empty,
            Padding = new Padding(8, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = fore ?? DBeaverDarkTheme.Foreground,
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = back == DBeaverDarkTheme.ToolbarBackground || back == DBeaverDarkTheme.PanelBackground
            ? DBeaverDarkTheme.BorderColor
            : back;
        return btn;
    }
}
