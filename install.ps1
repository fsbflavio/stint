# Installs or updates stint on Windows:
#   irm https://raw.githubusercontent.com/fsbflavio/stint/main/install.ps1 | iex
# Downloads the latest release's binary for this CPU, checks it against the release's SHA256SUMS,
# puts it in %LOCALAPPDATA%\Programs\stint (or $env:STINT_INSTALL_DIR) and adds that folder to
# the user PATH. It runs inside the caller's shell through iex, so it stops with throw, never exit.

& {
    $ErrorActionPreference = 'Stop'
    # Windows PowerShell 5.1 crawls while drawing download progress and may default to TLS 1.0.
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $repo = 'fsbflavio/stint'
    $dir = if ($env:STINT_INSTALL_DIR) { $env:STINT_INSTALL_DIR } else { Join-Path $env:LOCALAPPDATA 'Programs\stint' }

    # OSArchitecture, not PROCESSOR_ARCHITECTURE: an x64 PowerShell on an ARM64 PC reports AMD64.
    $arch = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
        'X64' { 'x64' }
        'Arm64' { 'arm64' }
        default { throw "stint: no build for $_ CPUs." }
    }
    $asset = "stint-win-$arch.exe"
    $base = "https://github.com/$repo/releases/latest/download"

    $tmp = Join-Path ([IO.Path]::GetTempPath()) "stint-install-$([Guid]::NewGuid())"
    New-Item -ItemType Directory -Force $tmp | Out-Null
    try {
        Write-Host "Downloading $asset..."
        Invoke-WebRequest "$base/$asset" -OutFile "$tmp\stint.exe" -UseBasicParsing
        Invoke-WebRequest "$base/SHA256SUMS" -OutFile "$tmp\SHA256SUMS" -UseBasicParsing

        $line = Get-Content "$tmp\SHA256SUMS" | Where-Object { $_ -match "\s\*?$([regex]::Escape($asset))$" } | Select-Object -First 1
        if (-not $line) { throw "stint: $asset is missing from SHA256SUMS." }
        $expected = ($line -split '\s+')[0]
        if ((Get-FileHash "$tmp\stint.exe" -Algorithm SHA256).Hash -ne $expected) {
            throw "stint: checksum mismatch for $asset; nothing was installed."
        }

        New-Item -ItemType Directory -Force $dir | Out-Null
        # A running 'stint resume' keeps stint.exe open for as long as its agent runs. Windows will
        # not overwrite a running exe but lets it be renamed; a later install deletes the old copy.
        Get-ChildItem $dir -Filter 'stint.old.*.exe' | ForEach-Object {
            try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch {}
        }
        $exe = Join-Path $dir 'stint.exe'
        if (Test-Path $exe) {
            try { Remove-Item $exe -Force -ErrorAction Stop }
            catch { Rename-Item $exe "stint.old.$(Get-Date -Format 'yyyyMMddHHmmss').exe" }
        }
        Move-Item "$tmp\stint.exe" $exe
    }
    finally {
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }

    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $entries = @($userPath -split ';' | Where-Object { $_ })
    if ($entries -notcontains $dir) {
        [Environment]::SetEnvironmentVariable('Path', (($entries + $dir) -join ';'), 'User')
        Write-Host "Added $dir to your user PATH."
    }
    if (($env:Path -split ';') -notcontains $dir) {
        $env:Path = "$env:Path;$dir"
    }

    Write-Host "Installed stint $(& $exe --version) to $exe"
}
