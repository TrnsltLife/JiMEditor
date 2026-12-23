# Cross-publish a self-contained Mac build from Windows PowerShell / Cursor.
# Requires: .NET 9 SDK.
param(
  [ValidateSet("osx-arm64", "osx-x64")]
  [string] $Rid = "osx-arm64"
)

$ErrorActionPreference = "Stop"
$Root = $PSScriptRoot
$Project = Join-Path $Root "src\JiMEditor\JiMEditor.csproj"

dotnet publish $Project `
  -c Release `
  -r $Rid `
  --self-contained true `
  -p:UseAppHost=true

$Out = Join-Path $Root "bin\Release\$Rid\publish"
Write-Host "Published: $Out"
