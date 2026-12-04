#!/bin/sh
# Installs or updates stint on macOS and Linux:
#   curl -fsSL https://raw.githubusercontent.com/fsbflavio/stint/main/install.sh | sh
# Downloads the latest release's binary for this OS and CPU, checks it against the release's
# SHA256SUMS and puts it in ~/.local/bin (or $STINT_INSTALL_DIR).
set -eu

repo="fsbflavio/stint"
dir="${STINT_INSTALL_DIR:-$HOME/.local/bin}"

fail() {
    echo "stint: $*" >&2
    exit 1
}

case "$(uname -s)" in
    Linux) os=linux ;;
    Darwin) os=osx ;;
    *) fail "$(uname -s) is not supported here; on Windows run install.ps1 from PowerShell." ;;
esac

case "$(uname -m)" in
    x86_64 | amd64) arch=x64 ;;
    arm64 | aarch64) arch=arm64 ;;
    *) fail "no stint build for $(uname -m) CPUs." ;;
esac
# A shell running under Rosetta reports x86_64 on Apple Silicon.
if [ "$os" = osx ] && [ "$arch" = x64 ] && [ "$(sysctl -n hw.optional.arm64 2>/dev/null)" = 1 ]; then
    arch=arm64
fi

asset="stint-$os-$arch"
base="https://github.com/$repo/releases/latest/download"

download() {
    if command -v curl > /dev/null 2>&1; then
        curl -fsSL "$1" -o "$2"
    elif command -v wget > /dev/null 2>&1; then
        wget -qO "$2" "$1"
    else
        fail "needs curl or wget."
    fi
}

sha256() {
    if command -v sha256sum > /dev/null 2>&1; then
        sha256sum "$1" | cut -d' ' -f1
    else
        shasum -a 256 "$1" | cut -d' ' -f1
    fi
}

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

echo "Downloading $asset..."
download "$base/$asset" "$tmp/stint" || fail "could not download $base/$asset"
download "$base/SHA256SUMS" "$tmp/SHA256SUMS" || fail "could not download $base/SHA256SUMS"

# sha256sum writes "<hash>  <file>", or "<hash> *<file>" in binary mode.
expected=$(grep -E " \*?$asset\$" "$tmp/SHA256SUMS" | cut -d' ' -f1)
[ -n "$expected" ] || fail "$asset is missing from SHA256SUMS."
[ "$(sha256 "$tmp/stint")" = "$expected" ] || fail "checksum mismatch for $asset; nothing was installed."

mkdir -p "$dir"
chmod +x "$tmp/stint"
mv -f "$tmp/stint" "$dir/stint"

echo "Installed stint $("$dir/stint" --version | head -n 1) to $dir/stint"
case ":$PATH:" in
    *":$dir:"*) ;;
    *)
        echo
        echo "$dir is not on your PATH. Add this line to your shell's startup file (~/.bashrc, ~/.zshrc, ...):"
        echo "  export PATH=\"$dir:\$PATH\""
        ;;
esac
