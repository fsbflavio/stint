#!/bin/sh
# Removes stint installed by install.sh:
#   curl -fsSL https://raw.githubusercontent.com/fsbflavio/stint/main/uninstall.sh | sh
# Your groups and profiles in ~/.stint are kept.
set -eu

dir="${STINT_INSTALL_DIR:-$HOME/.local/bin}"
config="${STINT_HOME:-$HOME/.stint}"

if [ -e "$dir/stint" ]; then
    rm -f "$dir/stint"
    echo "Removed $dir/stint"
else
    echo "stint is not installed in $dir."
fi

if [ -d "$config" ]; then
    echo "Your groups and profiles are still in $config; delete that folder to remove them too."
fi
