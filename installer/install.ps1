Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

[System.Windows.Forms.Application]::EnableVisualStyles()

$installDir = Join-Path $env:LOCALAPPDATA "Programs\SQuickL"
$exeTarget = Join-Path $installDir "SQuickL.exe"
$sourceExe = Join-Path $PSScriptRoot "SQuickL.exe"

if (-not (Test-Path $sourceExe)) {
    [System.Windows.Forms.MessageBox]::Show(
        "Arquivo SQuickL.exe nao encontrado no pacote de instalacao.",
        "Instalador SQuickL",
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error
    ) | Out-Null
    exit 1
}

$form = New-Object System.Windows.Forms.Form
$form.Text = "Instalador — SQuickL"
$form.Size = New-Object System.Drawing.Size(440, 260)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.MaximizeBox = $false
$form.MinimizeBox = $false
$form.BackColor = [System.Drawing.Color]::FromArgb(30, 30, 30)
$form.ForeColor = [System.Drawing.Color]::FromArgb(220, 220, 220)
$form.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)

$title = New-Object System.Windows.Forms.Label
$title.Text = "Instalar SQuickL"
$title.Font = New-Object System.Drawing.Font("Segoe UI", 13, [System.Drawing.FontStyle]::Bold)
$title.Location = New-Object System.Drawing.Point(20, 18)
$title.AutoSize = $true

$pathLbl = New-Object System.Windows.Forms.Label
$pathLbl.Text = "Destino: $installDir"
$pathLbl.ForeColor = [System.Drawing.Color]::FromArgb(160, 160, 160)
$pathLbl.Location = New-Object System.Drawing.Point(20, 52)
$pathLbl.Size = New-Object System.Drawing.Size(390, 22)

$chkDesktop = New-Object System.Windows.Forms.CheckBox
$chkDesktop.Text = "Criar atalho na Area de Trabalho"
$chkDesktop.Checked = $true
$chkDesktop.Location = New-Object System.Drawing.Point(22, 86)
$chkDesktop.AutoSize = $true

$chkStartup = New-Object System.Windows.Forms.CheckBox
$chkStartup.Text = "Iniciar automaticamente com o Windows"
$chkStartup.Checked = $true
$chkStartup.Location = New-Object System.Drawing.Point(22, 114)
$chkStartup.AutoSize = $true

$chkLaunch = New-Object System.Windows.Forms.CheckBox
$chkLaunch.Text = "Abrir SQuickL ao concluir"
$chkLaunch.Checked = $true
$chkLaunch.Location = New-Object System.Drawing.Point(22, 142)
$chkLaunch.AutoSize = $true

$btnInstall = New-Object System.Windows.Forms.Button
$btnInstall.Text = "Instalar"
$btnInstall.Size = New-Object System.Drawing.Size(105, 32)
$btnInstall.Location = New-Object System.Drawing.Point(206, 178)
$btnInstall.FlatStyle = "Flat"
$btnInstall.BackColor = [System.Drawing.Color]::FromArgb(0, 122, 204)
$btnInstall.ForeColor = [System.Drawing.Color]::White
$btnInstall.FlatAppearance.BorderSize = 0
$btnInstall.DialogResult = [System.Windows.Forms.DialogResult]::OK

$btnCancel = New-Object System.Windows.Forms.Button
$btnCancel.Text = "Cancelar"
$btnCancel.Size = New-Object System.Drawing.Size(95, 32)
$btnCancel.Location = New-Object System.Drawing.Point(319, 178)
$btnCancel.FlatStyle = "Flat"
$btnCancel.BackColor = [System.Drawing.Color]::FromArgb(45, 45, 48)
$btnCancel.ForeColor = [System.Drawing.Color]::White
$btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel

$form.AcceptButton = $btnInstall
$form.CancelButton = $btnCancel
$form.Controls.AddRange(@($title, $pathLbl, $chkDesktop, $chkStartup, $chkLaunch, $btnInstall, $btnCancel))

if ($form.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    exit 0
}

# Stop running instance if updating
Get-Process -Name "SQuickL" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $sourceExe -Destination $exeTarget -Force

# Create Start Menu shortcut
$wsh = New-Object -ComObject WScript.Shell
$startMenuLnk = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\SQuickL.lnk"
$sc = $wsh.CreateShortcut($startMenuLnk)
$sc.TargetPath = $exeTarget
$sc.WorkingDirectory = $installDir
$sc.IconLocation = "$exeTarget,0"
$sc.Save()

# Optional Desktop shortcut
if ($chkDesktop.Checked) {
    $desktopLnk = Join-Path ([Environment]::GetFolderPath("Desktop")) "SQuickL.lnk"
    $dsc = $wsh.CreateShortcut($desktopLnk)
    $dsc.TargetPath = $exeTarget
    $dsc.WorkingDirectory = $installDir
    $dsc.IconLocation = "$exeTarget,0"
    $dsc.Save()
}

# Optional Windows Startup
$runRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if ($chkStartup.Checked) {
    Set-ItemProperty -Path $runRegPath -Name "SQuickL" -Value "`"$exeTarget`""
} else {
    Remove-ItemProperty -Path $runRegPath -Name "SQuickL" -ErrorAction SilentlyContinue
}

# Write uninstaller script and register in Apps & Features (HKCU)
$uninstallPs1 = Join-Path $installDir "uninstall.ps1"
@"
Get-Process -Name "SQuickL" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "SQuickL" -ErrorAction SilentlyContinue
Remove-Item "$startMenuLnk" -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath("Desktop")) "SQuickL.lnk") -Force -ErrorAction SilentlyContinue
Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SQuickL" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item "$installDir" -Recurse -Force -ErrorAction SilentlyContinue
"@ | Set-Content -Path $uninstallPs1 -Encoding UTF8

$uninstRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SQuickL"
New-Item -Path $uninstRegPath -Force | Out-Null
Set-ItemProperty -Path $uninstRegPath -Name "DisplayName" -Value "SQuickL"
Set-ItemProperty -Path $uninstRegPath -Name "DisplayVersion" -Value "1.0.0"
Set-ItemProperty -Path $uninstRegPath -Name "Publisher" -Value "SQuickL"
Set-ItemProperty -Path $uninstRegPath -Name "DisplayIcon" -Value $exeTarget
Set-ItemProperty -Path $uninstRegPath -Name "InstallLocation" -Value $installDir
Set-ItemProperty -Path $uninstRegPath -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$uninstallPs1`""
Set-ItemProperty -Path $uninstRegPath -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstRegPath -Name "NoRepair" -Value 1 -Type DWord

if ($chkLaunch.Checked) {
    Start-Process -FilePath $exeTarget -WorkingDirectory $installDir
}

[System.Windows.Forms.MessageBox]::Show(
    "SQuickL instalado com sucesso!`nAtalho padrão: Ctrl + Shift + Q (ícone na bandeja).",
    "SQuickL",
    [System.Windows.Forms.MessageBoxButtons]::OK,
    [System.Windows.Forms.MessageBoxIcon]::Information
) | Out-Null
