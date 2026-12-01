param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Architecture = "win-x64"
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "MusicScape/MusicScape.csproj"
$destination = Join-Path $PSScriptRoot "artifacts/$Architecture"
dotnet publish $project -c Release -r $Architecture --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $destination
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Start Here.txt") -Destination $destination
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Licenses") -Destination $destination -Recurse -Force
Write-Host "Built MusicScape.exe in $destination"
