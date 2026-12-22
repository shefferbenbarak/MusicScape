param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Architecture = "win-x64",
    [switch]$SkipDeploy
)

$ErrorActionPreference = "Stop"
$sourceRoot = $PSScriptRoot
$project = Join-Path $sourceRoot "MusicScape/MusicScape.csproj"
$destination = Join-Path $sourceRoot "artifacts/$Architecture"
$siblingAppRoot = Join-Path $sourceRoot "..\App"
$localAppRoot = Join-Path $sourceRoot "App"
$appRoot = if (Test-Path -LiteralPath $siblingAppRoot) { $siblingAppRoot } elseif (Test-Path -LiteralPath $localAppRoot) { $localAppRoot } else { $null }
$backupRoot = if ($null -ne $appRoot) { Join-Path (Split-Path $appRoot -Parent) "Backups" } else { $null }

$expectedExe = if ($null -ne $appRoot) {
    [IO.Path]::GetFullPath((Join-Path $appRoot "MusicScape.exe"))
} else { $null }
$running = @(Get-Process -Name "MusicScape" -ErrorAction SilentlyContinue | Where-Object {
    if ($null -eq $expectedExe) { return $true }
    try {
        $_.Path -and [StringComparer]::OrdinalIgnoreCase.Equals(
            [IO.Path]::GetFullPath($_.Path), $expectedExe)
    } catch { $false }
})
if ($running.Count -gt 0) {
    throw "MusicScape is running. Close it before building and deploying a new version."
}

dotnet restore $project -r $Architecture
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet publish $project -c Release -r $Architecture --self-contained true --no-restore `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $destination
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Start Here.txt") -Destination $destination
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Licenses") -Destination $destination -Recurse -Force

$builtExe = Join-Path $destination "MusicScape.exe"
if (-not (Test-Path -LiteralPath $builtExe -PathType Leaf)) {
    throw "Publish completed without producing $builtExe."
}

if ($SkipDeploy) {
    Write-Host "Built MusicScape.exe in $destination (deployment skipped)"
    exit 0
}

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$appRoot = if ($null -ne $appRoot) { $appRoot } else { throw "No App folder was found. Use -SkipDeploy when building from a repository checkout." }
$backup = Join-Path $backupRoot "MusicScape-$stamp-$Architecture"
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
New-Item -ItemType Directory -Path $backup -Force | Out-Null

if (Test-Path -LiteralPath $appRoot) {
    Get-ChildItem -LiteralPath $appRoot -Force | Copy-Item -Destination $backup -Recurse -Force
}

New-Item -ItemType Directory -Path $appRoot -Force | Out-Null
Get-ChildItem -LiteralPath $appRoot -Force | Remove-Item -Recurse -Force
Copy-Item -LiteralPath (Join-Path $destination "MusicScape.exe") -Destination $appRoot -Force
Copy-Item -LiteralPath (Join-Path $destination "Start Here.txt") -Destination $appRoot -Force
Copy-Item -LiteralPath (Join-Path $destination "Licenses") -Destination $appRoot -Recurse -Force

Write-Host "Built MusicScape.exe in $destination"
Write-Host "Backed up previous App folder to $backup"
Write-Host "Deployed verified build to $appRoot"
