# Removes stint installed by install.ps1:
#   irm https://raw.githubusercontent.com/fsbflavio/stint/main/uninstall.ps1 | iex
# Your groups and profiles in ~\.stint are kept. It runs inside the caller's shell through iex,
# so it stops with throw, never exit.

& {
    $ErrorActionPreference = 'Stop'

    $dir = if ($env:STINT_INSTALL_DIR) { $env:STINT_INSTALL_DIR } else { Join-Path $env:LOCALAPPDATA 'Programs\stint' }
    $config = if ($env:STINT_HOME) { $env:STINT_HOME } else { Join-Path $HOME '.stint' }

    if (Test-Path $dir) {
        try { Remove-Item $dir -Recurse -Force }
        catch { throw "stint: could not remove $dir. Close running 'stint resume' sessions and try again." }
        Write-Host "Removed $dir"
    }
    else {
        Write-Host "stint is not installed in $dir."
    }

    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $entries = @($userPath -split ';' | Where-Object { $_ })
    if ($entries -contains $dir) {
        [Environment]::SetEnvironmentVariable('Path', (($entries | Where-Object { $_ -ne $dir }) -join ';'), 'User')
        Write-Host "Removed $dir from your user PATH."
    }
    $env:Path = (($env:Path -split ';') | Where-Object { $_ -and $_ -ne $dir }) -join ';'

    if (Test-Path $config) {
        Write-Host "Your groups and profiles are still in $config; delete that folder to remove them too."
    }
}
