<#
.SYNOPSIS
    Builds and packages a standalone Windows x64 release zip for XivCharViewer.
.DESCRIPTION
    1. Locates Godot 4.7.2 (.NET) console executable.
    2. Ensures Godot 4.7.2.stable.mono export templates are installed (auto-downloads from official Godot GitHub release if missing).
    3. Builds the .NET solution and runs Godot headless --export-release "Windows Desktop".
    4. Packages dist/XivCharViewer-<Version>-win-x64.zip + SHA256SUMS.txt ready for GitHub Releases.
.EXAMPLE
    .\scripts\build-release.ps1 -Version "0.5.0"
#>
param(
    [string]$Version = "0.5.0",
    [string]$GodotExe = "",
    [string]$GodotVersion = "4.7.2-stable",
    [string]$TemplateFolderName = "4.7.2.stable.mono"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$env:MSBUILDDISABLENODEREUSE = "1"
$env:DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER = "1"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$GodotProjectDir = Join-Path $RepoRoot "src\XivViewer.Godot"
$DistRoot = Join-Path $RepoRoot "dist"
$WinOutDir = Join-Path $DistRoot "windows"
$OutExe = Join-Path $WinOutDir "XivCharViewer.exe"
$ZipName = "XivCharViewer-v$Version-win-x64.zip"
$ZipPath = Join-Path $DistRoot $ZipName

function Resolve-GodotExecutable([string]$explicitPath) {
    if ($explicitPath -and (Test-Path $explicitPath)) {
        return $explicitPath
    }

    foreach ($cmd in @("godot-mono", "godot4", "godot")) {
        $found = Get-Command $cmd -ErrorAction SilentlyContinue
        if ($found) { return $found.Source }
    }

    $wingetBase = Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Packages"
    if (Test-Path $wingetBase) {
        $match = Get-ChildItem -Path $wingetBase -Recurse -Filter "*mono*console.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($match) { return $match.FullName }
    }

    throw "Godot 4.7 (.NET) executable not found. Pass -GodotExe <path-to-godot-mono-console.exe>."
}

function Ensure-ExportTemplates([string]$godotVer, [string]$tplFolder) {
    $tplRoot = Join-Path $env:APPDATA "Godot\export_templates"
    $tplDir = Join-Path $tplRoot $tplFolder
    $winTemplate = Join-Path $tplDir "windows_release_x86_64.exe"

    if (Test-Path $winTemplate) {
        Write-Host "[OK] Godot export templates found: $tplDir" -ForegroundColor Green
        return
    }

    Write-Host "[INFO] Export templates not found at $tplDir. Downloading official Godot $godotVer (.NET) templates..." -ForegroundColor Yellow
    $url = "https://github.com/godotengine/godot/releases/download/$godotVer/Godot_v${godotVer}_mono_export_templates.tpz"
    $tmpZip = Join-Path $env:TEMP "Godot_v${godotVer}_mono_export_templates.zip"
    $tmpExtract = Join-Path $env:TEMP "Godot_v${godotVer}_mono_templates_extract"

    if (Test-Path $tmpExtract) { Remove-Item -Recurse -Force $tmpExtract }
    if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
        & curl.exe -L --fail --progress-bar -o $tmpZip $url
        if ($LASTEXITCODE -ne 0) { throw "Failed to download Godot export templates from $url" }
    } else {
        Invoke-WebRequest -Uri $url -OutFile $tmpZip -UseBasicParsing
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory($tmpZip, $tmpExtract)

    New-Item -ItemType Directory -Force -Path $tplDir | Out-Null
    Copy-Item -Path (Join-Path $tmpExtract "templates\*") -Destination $tplDir -Recurse -Force

    Remove-Item -Force $tmpZip -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force $tmpExtract -ErrorAction SilentlyContinue

    if (-not (Test-Path $winTemplate)) {
        throw "Failed to install export templates to $tplDir."
    }
    Write-Host "[OK] Export templates installed to $tplDir" -ForegroundColor Green
}

Write-Host "=== XivCharViewer Release Builder (v$Version) ===" -ForegroundColor Cyan

$GodotExe = Resolve-GodotExecutable $GodotExe
Write-Host "[INFO] Using Godot: $GodotExe"

Ensure-ExportTemplates -godotVer $GodotVersion -tplFolder $TemplateFolderName

# Clean previous build output
if (Test-Path $WinOutDir) { Remove-Item -Recurse -Force $WinOutDir }
New-Item -ItemType Directory -Force -Path $WinOutDir | Out-Null

# Restore & build C# solution in Release mode
Write-Host "[STEP 1/4] Building .NET solution..." -ForegroundColor Cyan
dotnet build (Join-Path $RepoRoot "XivCharViewer.sln") -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }

# Import assets (ensures icon.png / shaders are imported cleanly on fresh checkouts)
Write-Host "[STEP 2/4] Importing Godot resources..." -ForegroundColor Cyan
& $GodotExe --headless --path $GodotProjectDir --import --quit
if ($LASTEXITCODE -ne 0) { throw "Godot resource import failed." }

# Export standalone Windows Desktop release
Write-Host "[STEP 3/4] Exporting Windows Desktop release..." -ForegroundColor Cyan
& $GodotExe --headless --path $GodotProjectDir --export-release "Windows Desktop" $OutExe --quit
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $OutExe)) {
    throw "Godot export failed. Expected output: $OutExe"
}

$dataDir = Get-ChildItem -Path $WinOutDir -Directory -Filter "data_*" | Select-Object -First 1
if (-not $dataDir -or -not (Test-Path (Join-Path $dataDir.FullName "XivViewer.Godot.dll"))) {
    throw "Godot .NET export data directory or XivViewer.Godot.dll missing in $WinOutDir"
}
Write-Host "[OK] Verified .NET assemblies in $($dataDir.Name)" -ForegroundColor Green

# Copy READMEs & LICENSE and package with .NET ZipFile (much faster than Compress-Archive on large DLL sets)
foreach ($doc in @("README.md", "README.pt-BR.md", "README.ja.md", "LICENSE")) {
    $srcDoc = Join-Path $RepoRoot $doc
    if (Test-Path $srcDoc) {
        Copy-Item $srcDoc (Join-Path $WinOutDir $doc) -Force
    }
}

Write-Host "[STEP 4/4] Packaging $ZipName..." -ForegroundColor Cyan
if (Test-Path $ZipPath) { Remove-Item -Force $ZipPath }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($WinOutDir, $ZipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$hash = (Get-FileHash -Algorithm SHA256 -Path $ZipPath).Hash.ToLowerInvariant()
$sumFile = Join-Path $DistRoot "SHA256SUMS.txt"
"$hash  $ZipName" | Out-File -FilePath $sumFile -Encoding ascii

$sizeMb = [Math]::Round((Get-Item $ZipPath).Length / 1MB, 2)
Write-Host ""
Write-Host "[SUCCESS] Release package ready:" -ForegroundColor Green
Write-Host "  ZIP:    $ZipPath ($sizeMb MB)"
Write-Host "  SHA256: $hash"
