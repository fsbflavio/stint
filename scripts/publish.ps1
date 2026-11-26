#Requires -Version 7
<#
.SYNOPSIS
    Publishes stint as a single stint.exe into <repo>/publish, the folder meant to be on PATH.
#>
param([string]$Configuration = 'Release')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'publish'
New-Item -ItemType Directory -Force $out | Out-Null

# Terminal tabs opened by stint keep stint.exe running ('stint exec') for as long as the agent
# runs. Windows refuses to overwrite a running exe but allows renaming it, so a locked copy is
# moved aside and deleted by a later publish once its tabs are closed.
Get-ChildItem $out -Filter 'stint.old.*.exe' | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch {}
}
$exe = Join-Path $out 'stint.exe'
if (Test-Path $exe) {
    try { Remove-Item $exe -Force -ErrorAction Stop }
    catch { Rename-Item $exe "stint.old.$(Get-Date -Format 'yyyyMMddHHmmss').exe" }
}

dotnet publish (Join-Path $root 'src/Stint.Cli/Stint.Cli.csproj') -c $Configuration -o $out `
    -p:PublishSingleFile=true --self-contained false --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Published $exe"
