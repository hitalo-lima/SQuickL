using System.Diagnostics;
using System.Drawing;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SQuickL.Setup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.Run(new SetupForm());
    }
}

internal sealed class SetupForm : Form
{
    private readonly CheckBox _chkDesktop;
    private readonly CheckBox _chkStartup;
    private readonly CheckBox _chkLaunch;
    private readonly Button _btnInstall;
    private readonly Button _btnCancel;
    private readonly Label _statusLabel;

    public SetupForm()
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Instalador — SQuickL";
        Icon = LoadIcon();
        ClientSize = new Size(440, 250);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(30, 30, 30);
        ForeColor = Color.FromArgb(220, 220, 220);
        Font = new Font("Segoe UI", 9.5f);

        string installDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "SQuickL");

        var title = new Label
        {
            Text = "Instalar SQuickL",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Location = new Point(20, 18),
            AutoSize = true
        };

        var pathLbl = new Label
        {
            Text = $"Destino: {installDir}",
            ForeColor = Color.FromArgb(155, 155, 155),
            Location = new Point(20, 50),
            Size = new Size(400, 22),
            AutoEllipsis = true
        };

        _chkDesktop = new CheckBox
        {
            Text = "Criar atalho na Área de Trabalho",
            Checked = true,
            Location = new Point(22, 82),
            AutoSize = true
        };

        _chkStartup = new CheckBox
        {
            Text = "Iniciar automaticamente com o Windows",
            Checked = true,
            Location = new Point(22, 110),
            AutoSize = true
        };

        _chkLaunch = new CheckBox
        {
            Text = "Abrir SQuickL ao concluir",
            Checked = true,
            Location = new Point(22, 138),
            AutoSize = true
        };

        _statusLabel = new Label
        {
            Text = string.Empty,
            ForeColor = Color.FromArgb(78, 201, 176),
            Location = new Point(22, 172),
            Size = new Size(396, 22)
        };

        _btnInstall = new Button
        {
            Text = "Instalar",
            Size = new Size(110, 32),
            Location = new Point(206, 202),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 122, 204),
            ForeColor = Color.White
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += async (_, _) => await InstallAsync(installDir);

        _btnCancel = new Button
        {
            Text = "Cancelar",
            Size = new Size(96, 32),
            Location = new Point(324, 202),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(45, 45, 48),
            ForeColor = Color.White,
            DialogResult = DialogResult.Cancel
        };
        _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(62, 62, 66);

        AcceptButton = _btnInstall;
        CancelButton = _btnCancel;

        Controls.AddRange([title, pathLbl, _chkDesktop, _chkStartup, _chkLaunch, _statusLabel, _btnInstall, _btnCancel]);
    }

    private async Task InstallAsync(string installDir)
    {
        _btnInstall.Enabled = false;
        _btnCancel.Enabled = false;
        _statusLabel.Text = "Instalando SQuickL...";

        try
        {
            await Task.Run(() =>
            {
                foreach (var proc in Process.GetProcessesByName("SQuickL"))
                {
                    try { proc.Kill(entireProcessTree: true); proc.WaitForExit(1500); } catch { }
                }

                Directory.CreateDirectory(installDir);
                string exeTarget = Path.Combine(installDir, "SQuickL.exe");

                var asm = Assembly.GetExecutingAssembly();
                string resName = asm.GetManifestResourceNames()
                    .First(n => n.EndsWith("SQuickL.exe.gz", StringComparison.OrdinalIgnoreCase));

                using (var resStream = asm.GetManifestResourceStream(resName)!)
                using (var gz = new GZipStream(resStream, CompressionMode.Decompress))
                using (var fs = File.Create(exeTarget))
                {
                    gz.CopyTo(fs);
                }

                string startMenuLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "SQuickL.lnk");
                CreateShortcut(startMenuLnk, exeTarget, installDir);

                if (_chkDesktop.Checked)
                {
                    string desktopLnk = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "SQuickL.lnk");
                    CreateShortcut(desktopLnk, exeTarget, installDir);
                }

                using var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (_chkStartup.Checked)
                {
                    runKey.SetValue("SQuickL", $"\"{exeTarget}\"");
                }
                else
                {
                    runKey.DeleteValue("SQuickL", throwOnMissingValue: false);
                }

                string uninstallPs1 = Path.Combine(installDir, "uninstall.ps1");
                string desktopPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "SQuickL.lnk");
                File.WriteAllText(uninstallPs1, $"""
                    Get-Process -Name "SQuickL" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
                    Start-Sleep -Milliseconds 300
                    Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "SQuickL" -ErrorAction SilentlyContinue
                    Remove-Item "{startMenuLnk}" -Force -ErrorAction SilentlyContinue
                    Remove-Item "{desktopPath}" -Force -ErrorAction SilentlyContinue
                    Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SQuickL" -Recurse -Force -ErrorAction SilentlyContinue
                    Remove-Item "{installDir}" -Recurse -Force -ErrorAction SilentlyContinue
                    """);

                using var uninstKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SQuickL");
                uninstKey.SetValue("DisplayName", "SQuickL");
                uninstKey.SetValue("DisplayVersion", "1.0.0");
                uninstKey.SetValue("Publisher", "SQuickL");
                uninstKey.SetValue("DisplayIcon", exeTarget);
                uninstKey.SetValue("InstallLocation", installDir);
                uninstKey.SetValue("UninstallString", $"powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{uninstallPs1}\"");
                uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);

                if (_chkLaunch.Checked)
                {
                    Process.Start(new ProcessStartInfo(exeTarget)
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    });
                }
            });

            MessageBox.Show(
                this,
                "SQuickL instalado com sucesso!\nAtalho padrão: Ctrl + Shift + Q (ícone na bandeja).",
                "SQuickL",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"Erro: {ex.Message}";
            _statusLabel.ForeColor = Color.FromArgb(244, 135, 113);
            _btnInstall.Enabled = true;
            _btnCancel.Enabled = true;
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.IconLocation = $"{targetPath},0";
        shortcut.Save();
    }

    private static Icon? LoadIcon()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
        if (name is null) return null;
        using var stream = asm.GetManifestResourceStream(name);
        return stream is null ? null : new Icon(stream);
    }
}
