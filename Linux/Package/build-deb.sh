#!/bin/bash
# Build Killendar natively and pack it as killendar_<version>_amd64.deb, which installs it in /opt/Killendar.
#   Linux/Package/build-deb.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils and python3. The package asks for the newest glibc
# version the app uses. Building on a newer system can raise that; Linux/OlderGlibc.c keeps it at what Ubuntu 22.04
# and Debian 12 have, and test-deb.sh refuses a package that needs more.
# It runs no scripts on install or removal; dpkg's own triggers pick up the menu entry, the file type and the icon.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the package.}")
source=$(realpath "$(dirname "$0")/../..")
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
version=$(grep -oP '(?<=<Version>)\d+\.\d+\.\d+(?=</Version>)' "$source/Linux/Killendar.Linux.csproj")
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022

python3 "$source/Linux/translate.py" > "$work/translate.log" || { cat "$work/translate.log" >&2; exit 1; }
"$dotnet" publish "$source/Linux/Killendar.Linux.csproj" -c Release -r linux-x64 -p:KdNative=true -o "$work/published" > "$work/publish.log" 2>&1 \
    || { grep -E 'error|rror\(s\)' "$work/publish.log" >&2 || tail -20 "$work/publish.log" >&2; exit 1; }

root=$work/package
app=$root/opt/Killendar
doc=$root/usr/share/doc/killendar
mkdir -p "$app" "$doc" "$root/usr/bin" "$root/DEBIAN"
install -m 755 "$work/published/Killendar" "$app/Killendar"
install -m 644 "$work"/published/*.so "$app/"
ln -s /opt/Killendar/Killendar "$root/usr/bin/killendar"
# The window tells the desktop it is "Killendar", and the menu entry is found by that name.
install -D -m 644 "$source/Linux/Package/Killendar.desktop" "$root/usr/share/applications/Killendar.desktop"
install -D -m 644 "$source/Linux/Package/killendar-mime.xml" "$root/usr/share/mime/packages/killendar.xml"
install -D -m 644 "$source/Resources/kd-icon.png" "$root/usr/share/icons/hicolor/128x128/apps/killendar.png"

install -m 644 "$source/LICENSE" "$doc/copyright"
install -m 644 "$source"/Fonts/*OFL.txt "$source"/Fonts/*LICENSE.txt "$source"/third_party/sqlcipher/LICENSE-*.txt "$doc/"
packages=${NUGET_PACKAGES:-$HOME/.nuget/packages}
for part in skiasharp.nativeassets.linux harfbuzzsharp.nativeassets.linux runtime.linux-x64.microsoft.dotnet.ilcompiler; do
    used=$(grep -oiP "\"$part/\K[^\"]+(?=\": *\{)" "$source/Linux/obj/project.assets.json" | head -1)
    # The compiler is fetched beside the project's own packages, so its version is not always listed there.
    [ -n "$used" ] || used=$(ls "$packages/$part" | sort -V | tail -1)
    for notice in "$packages/$part/$used"/LICENSE* "$packages/$part/$used"/THIRD-PARTY-NOTICES*; do
        [ ! -f "$notice" ] || install -m 644 "$notice" "$doc/$part-$(basename "$notice")"
    done
done

# Avalonia's packages name the MIT license without carrying its text, so it is written out with their copyright line.
avalonia=$(sed -n 's:.*<copyright>\(.*\)</copyright>.*:\1:p' "$packages"/avalonia/*/avalonia.nuspec | tail -1)
[ -n "$avalonia" ] || { echo "Avalonia's copyright line was not found." >&2; exit 1; }
{ printf 'Avalonia\nThe MIT License (MIT)\n%s\n\n' "$avalonia"; sed -n '/^Permission is hereby granted/,$p' "$doc/skiasharp.nativeassets.linux-LICENSE.txt"; } > "$doc/avalonia-LICENSE.txt"

glibc=$(objdump -T "$app"/Killendar "$app"/*.so | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -1)
# ICU, OpenSSL and the X11 and Wayland libraries are opened by name while it runs, so nothing in the files lists them.
# The Noto fonts draw Chinese, Japanese, Korean, Hindi and Bengali, which the fonts inside the app do not have.
cat > "$root/DEBIAN/control" <<EOF
Package: killendar
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: utils
Priority: optional
Homepage: https://killendar.net
Installed-Size: $(du -sk "$root/opt" "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= $glibc), libgcc-s1, libstdc++6, ca-certificates, tzdata, libfontconfig1, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70, libssl3t64 | libssl3, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxfixes3, libxi6, libxrandr2, libxkbcommon0, libwayland-client0, libwayland-cursor0
Recommends: fonts-liberation, fonts-noto-core, fonts-noto-cjk, xdg-utils
Description: Calendar with no account, kept on this computer
 Killendar has month, week, day, agenda and year views, repeating
 appointments, color categories, reminders and search. It reads and writes
 iCalendar and CSV files.
 .
 Each calendar is one file, which can have a password of its own and is then
 encrypted. The killendar command lists and creates appointments from a
 terminal or a script.
EOF
(cd "$root" && find opt usr -type f -print0 | sort -z | xargs -0 md5sum) > "$root/DEBIAN/md5sums"
mkdir -p "$output"
package=killendar_${version}_amd64.deb
dpkg-deb --root-owner-group -Zxz --build "$root" "$work/$package" > /dev/null
cp --no-preserve=all "$work/$package" "$output/$package"
echo "$output/$package"
