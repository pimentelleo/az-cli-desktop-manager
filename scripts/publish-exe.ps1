param(
    [string]$OutputDir = "",
    [switch]$SelfContained,
    [switch]$CreateDesktopShortcut
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "publish\win-x64"
}

$projectPath = Join-Path $repoRoot "src\AzCliManager.App\AzCliManager.App.csproj"
$selfContainedFlag = if ($SelfContained) { "true" } else { "false" }

Write-Host "Compilando AzCliDesktopManager.exe (SelfContained=$selfContainedFlag)..." -ForegroundColor Cyan

dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained $selfContainedFlag `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $OutputDir

if ($LASTEXITCODE -ne 0) {
    throw "Falha ao publicar o executavel."
}

# Remove simbolos nativos (.pdb) desnecessarios em runtime
Get-ChildItem -Path $OutputDir -Filter "*.pdb" -ErrorAction SilentlyContinue | Remove-Item -Force

$exePath = Join-Path (Resolve-Path $OutputDir) "AzCliDesktopManager.exe"
Write-Host "Executavel gerado com sucesso: $exePath" -ForegroundColor Green

if ($CreateDesktopShortcut) {
    $desktopPath = [Environment]::GetFolderPath("Desktop")
    $shortcutPath = Join-Path $desktopPath "Az CLI Manager.lnk"

    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $exePath
    $shortcut.WorkingDirectory = Split-Path -Parent $exePath
    $shortcut.IconLocation = "$exePath,0"
    $shortcut.Description = "Gerenciador Desktop do Azure CLI"
    $shortcut.Save()

    Write-Host "Atalho criado na Area de Trabalho: $shortcutPath" -ForegroundColor Green
}
