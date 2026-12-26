[CmdletBinding()]
param(
    [string]$IdentityName = '',
    [string]$Publisher = '',
    [string]$PublisherDisplayName = '',
    [string]$Version = '1.0.0.0',
    [string]$OutputDir = '.\release-msix',
    [string]$MakeAppxPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$csprojPath = Join-Path $repoRoot 'SmartClip.csproj'
$manifestTemplatePath = Join-Path $PSScriptRoot 'AppxManifest.xml'
$assetsSourceDir = Join-Path $PSScriptRoot 'Assets'

# Normalize version to 4-part Major.Minor.Build.0 (Microsoft Store requires Revision = 0)
$cleanVer = $Version.TrimStart('v', 'V')
$parts = $cleanVer.Split('.')
while ($parts.Count -lt 3) { $parts += '0' }
$msixVersion = "$($parts[0]).$($parts[1]).$($parts[2]).0"

# Resolve output and staging directories
$resolvedOutputDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
    $OutputDir
} else {
    Join-Path $repoRoot $OutputDir
}
$stagingDir = Join-Path $resolvedOutputDir 'layout'

if (Test-Path $stagingDir) {
    Remove-Item -Recurse -Force $stagingDir
}
New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null

Write-Host "Publishing SmartClip (self-contained win-x64, MSIX layout) version $msixVersion..."
dotnet publish $csprojPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -p:Version="$($parts[0]).$($parts[1]).$($parts[2])" `
    -p:FileVersion="$msixVersion" `
    -p:AssemblyVersion="$msixVersion" `
    -o $stagingDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# Copy visual assets
$stagingAssetsDir = Join-Path $stagingDir 'Assets'
New-Item -ItemType Directory -Force -Path $stagingAssetsDir | Out-Null
Copy-Item -Path (Join-Path $assetsSourceDir '*.png') -Destination $stagingAssetsDir -Force

# Prepare AppxManifest.xml
[xml]$manifest = Get-Content -Raw -Encoding UTF8 $manifestTemplatePath

$manifest.Package.Identity.Version = $msixVersion
if (-not [string]::IsNullOrWhiteSpace($IdentityName)) {
    $manifest.Package.Identity.Name = $IdentityName.Trim()
}
if (-not [string]::IsNullOrWhiteSpace($Publisher)) {
    $manifest.Package.Identity.Publisher = $Publisher.Trim()
}
if (-not [string]::IsNullOrWhiteSpace($PublisherDisplayName)) {
    $manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName.Trim()
}

# Validate required Partner Center identity fields
foreach ($val in @(
    @{ Label = 'Identity.Name'; Value = $manifest.Package.Identity.Name },
    @{ Label = 'Identity.Publisher'; Value = $manifest.Package.Identity.Publisher },
    @{ Label = 'Properties.PublisherDisplayName'; Value = $manifest.Package.Properties.PublisherDisplayName }
)) {
    if ([string]::IsNullOrWhiteSpace($val.Value) -or $val.Value -match '^__.*__$') {
        throw "Missing Microsoft Store value for $($val.Label). Set it in Packaging/AppxManifest.xml or pass it via parameters."
    }
}

$stagingManifestPath = Join-Path $stagingDir 'AppxManifest.xml'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$xmlSettings = New-Object System.Xml.XmlWriterSettings
$xmlSettings.Indent = $true
$xmlSettings.Encoding = $utf8NoBom
$writer = [System.Xml.XmlWriter]::Create($stagingManifestPath, $xmlSettings)
try {
    $manifest.Save($writer)
} finally {
    $writer.Close()
}

# Locate makeappx.exe
if ([string]::IsNullOrWhiteSpace($MakeAppxPath)) {
    $cmd = Get-Command makeappx.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        $MakeAppxPath = $cmd.Source
    } else {
        $kitsRoot = 'C:\Program Files (x86)\Windows Kits\10\bin'
        if (Test-Path $kitsRoot) {
            $found = Get-ChildItem -Path $kitsRoot -Directory |
                Where-Object { $_.Name -like '10.*' } |
                Sort-Object Name -Descending |
                ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
                Where-Object { Test-Path $_ } |
                Select-Object -First 1
            if ($found) {
                $MakeAppxPath = $found
            }
        }
    }
}

if ([string]::IsNullOrWhiteSpace($MakeAppxPath) -or -not (Test-Path $MakeAppxPath)) {
    throw "Could not locate makeappx.exe. Install Windows 10/11 SDK or run this script on GitHub Actions (windows-latest)."
}

$msixPath = Join-Path $resolvedOutputDir "SmartClip_${msixVersion}_x64.msix"
Write-Host "Packing MSIX using $MakeAppxPath -> $msixPath"
& $MakeAppxPath pack /o /d $stagingDir /p $msixPath /v
if ($LASTEXITCODE -ne 0) {
    throw "makeappx.exe failed with exit code $LASTEXITCODE"
}

Write-Host "MSIX package created successfully: $msixPath"
