$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $repoRoot "dist\publish"
$setupProject = Join-Path $PSScriptRoot "SQuickL.Setup\SQuickL.Setup.csproj"
$payloadDir = Join-Path $PSScriptRoot "SQuickL.Setup\Payload"
$payloadGz = Join-Path $payloadDir "SQuickL.exe.gz"
$setupOutDir = Join-Path $repoRoot "dist\setup_tmp"
$finalSetup = Join-Path $repoRoot "dist\SQuickL-Setup.exe"

Write-Host "1. Publicando SQuickL.exe (win-x64 single-file)..."
dotnet publish (Join-Path $repoRoot "src\QuickSql.App\QuickSql.App.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $publishDir

$exePath = Join-Path $publishDir "SQuickL.exe"
if (-not (Test-Path $exePath)) {
    throw "SQuickL.exe nao encontrado em $publishDir"
}

Write-Host "2. Comprimindo payload para o instalador..."
New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null
$inStream = [System.IO.File]::OpenRead($exePath)
$outStream = [System.IO.File]::Create($payloadGz)
$gzStream = New-Object System.IO.Compression.GZipStream($outStream, [System.IO.Compression.CompressionLevel]::Optimal)
$inStream.CopyTo($gzStream)
$gzStream.Dispose()
$outStream.Dispose()
$inStream.Dispose()

Write-Host "3. Publicando SQuickL-Setup.exe..."
dotnet publish $setupProject `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $setupOutDir

Copy-Item (Join-Path $setupOutDir "SQuickL-Setup.exe") $finalSetup -Force
Remove-Item $setupOutDir -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Instalador gerado com sucesso: $finalSetup"
