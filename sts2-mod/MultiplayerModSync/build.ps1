# Multiplayer Mod Sync をビルドして、配布用 ZIP を作る（-Install でゲームの mods フォルダにも入れる）
# 例: powershell -ExecutionPolicy Bypass -File .\build.ps1 -Install
param([string]$GameDir = 'D:\SteamLibrary\steamapps\common\Slay the Spire 2', [switch]$Install)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet build -c Release -nologo -v q "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'ビルドに失敗しました' }

$out = Join-Path $PSScriptRoot 'dist\MultiplayerModSync'
Remove-Item (Join-Path $PSScriptRoot 'dist') -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item bin\Release\MultiplayerModSync.dll, MultiplayerModSync.json $out
$ver = (Get-Content MultiplayerModSync.json -Raw -Encoding UTF8 | ConvertFrom-Json).version
$zip = Join-Path $PSScriptRoot "dist\MultiplayerModSync_$ver.zip"
Compress-Archive -Path $out -DestinationPath $zip
Write-Host "作成しました: $zip"

if ($Install) {
    $dst = Join-Path $GameDir 'mods\MultiplayerModSync'
    New-Item -ItemType Directory -Force $dst | Out-Null
    Copy-Item "$out\*" $dst -Force
    Write-Host "ゲームに入れました: $dst"
}
