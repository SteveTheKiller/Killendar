#!/bin/bash
# Build Killendar natively and pack the same files four ways:
#   killendar_<version>_amd64.deb      for Debian and Ubuntu, installs in /opt/Killendar
#   killendar-<version>-1.x86_64.rpm   for Fedora and openSUSE Leap 16, installs in /opt/Killendar
#   killendar-<version>-linux-x86_64.tar.gz   a Killendar folder that runs where it is unpacked
#   killendar-<version>-x86_64.AppImage       the same folder as one file that runs where it is saved
#   Linux/Package/build-packages.sh <output folder>
# Run it on 64-bit Linux with the .NET 10 SDK, clang, binutils, python3, dpkg-deb, rpmbuild and mksquashfs. The packages ask
# for the newest glibc version the app uses. Building on a newer system can raise that; Linux/OlderGlibc.c keeps it
# at what Ubuntu 22.04 and Debian 12 have, and test-packages.sh refuses a package that needs more.
# Neither package runs scripts on install or removal; dpkg's and rpm's own triggers pick up the menu entry, the file type and the icon.
set -euo pipefail
output=$(realpath -m "${1:?Give the folder for the package.}")
source=$(realpath "$(dirname "$0")/../..")
dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
version=$(grep -oP '(?<=<Version>)\d+\.\d+\.\d+(?=</Version>)' "$source/Linux/Killendar.Linux.csproj")
# The encrypted calendars need libe_sqlcipher.so. third_party/sqlcipher/make-libe_sqlcipher.sh builds it from verified
# source into third_party/sqlcipher first, every time, so no Linux binary is kept in git. That needs curl, tclsh and gcc.
bash "$source/third_party/sqlcipher/make-libe_sqlcipher.sh" "$source/third_party/sqlcipher/libe_sqlcipher.so" > /dev/null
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
# The app's icon has a picture for each of these sizes but 22, which only Linux panels use. They are PNGs in there already.
icons=$root/usr/share/icons/hicolor
for size in 16 22 24 32 48 64 128 256; do mkdir -p "$icons/${size}x$size/apps"; done
python3 - "$source/Resources/kd-icon.ico" "$icons" 16 24 32 48 64 128 256 <<'EOF'
import struct, sys
ico = open(sys.argv[1], "rb").read()
entries = [struct.unpack_from("<BBBBHHII", ico, 6 + 16 * i) for i in range(struct.unpack_from("<H", ico, 4)[0])]
pictures = {entry[0] or 256: ico[entry[7]:entry[7] + entry[6]] for entry in entries}
for size in sys.argv[3:]:
    open(f"{sys.argv[2]}/{size}x{size}/apps/killendar.png", "wb").write(pictures[int(size)])
EOF
cp "$source/Linux/Package/killendar-22.png" "$icons/22x22/apps/killendar.png"
chmod 644 "$icons"/*/apps/killendar.png
install -D -m 644 "$source/Linux/Package/application-x-killendar.png" "$root/usr/share/icons/hicolor/256x256/mimetypes/application-x-killendar.png"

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

# The RPM carries the same files. Its libraries are named by soname, which Fedora and openSUSE Leap 16 both provide, and
# rpmbuild adds the glibc and libstdc++ versions it reads from the files themselves. Fedora's tzdata package is
# openSUSE's timezone, so the time zone database is asked for by a file both of them carry.
rpmtop=$work/rpm
mkdir -p "$rpmtop/SPECS" "$rpmtop/RPMS"
icu=$(for n in 78 77 76 75 74 73 72 71 70; do printf 'libicuuc.so.%s()(64bit) or ' "$n"; done)
cat > "$rpmtop/SPECS/killendar.spec" <<EOF
Name: killendar
Version: $version
Release: 1
Summary: Calendar with no account, kept on this computer
License: GPL-3.0-only
URL: https://killendar.net
ExclusiveArch: x86_64
AutoReqProv: yes
%global __provides_exclude_from ^/opt/Killendar/.*\$
%global __requires_exclude ^lib(SkiaSharp|HarfBuzzSharp|e_sqlcipher)\\\\.so.*\$
%global debug_package %{nil}
%global __strip /bin/true
%global __brp_strip /bin/true
%global __os_install_post %{nil}
Requires: ca-certificates, /usr/share/zoneinfo/UTC
Requires: (${icu% or })
Requires: libssl.so.3()(64bit), libfontconfig.so.1()(64bit), libX11.so.6()(64bit), libICE.so.6()(64bit), libSM.so.6()(64bit)
Requires: libXcursor.so.1()(64bit), libXext.so.6()(64bit), libXfixes.so.3()(64bit), libXi.so.6()(64bit), libXrandr.so.2()(64bit)
Requires: libxkbcommon.so.0()(64bit), libwayland-client.so.0()(64bit), libwayland-cursor.so.0()(64bit)
Recommends: liberation-fonts, google-noto-sans-fonts, google-noto-sans-cjk-fonts, xdg-utils

%description
Killendar has month, week, day, agenda and year views, repeating
appointments, color categories, reminders and search. It reads and writes
iCalendar and CSV files.

Each calendar is one file, which can have a password of its own and is then
encrypted. The killendar command lists and creates appointments from a
terminal or a script.

%install
cp -a "$root/opt" "$root/usr" %{buildroot}/

%files
%defattr(-,root,root,-)
/opt/Killendar
/usr/bin/killendar
/usr/share/applications/Killendar.desktop
/usr/share/mime/packages/killendar.xml
/usr/share/icons/hicolor/*/apps/killendar.png
/usr/share/icons/hicolor/256x256/mimetypes/application-x-killendar.png
%doc /usr/share/doc/killendar
EOF
rpmbuild --quiet -bb --define "_topdir $rpmtop" --define "_build_id_links none" --define "_buildhost localhost" "$rpmtop/SPECS/killendar.spec" > "$work/rpm.log" 2>&1 \
    || { cat "$work/rpm.log" >&2; exit 1; }
rpm=killendar-${version}-1.x86_64.rpm
cp --no-preserve=all "$rpmtop/RPMS/x86_64/$rpm" "$output/$rpm"
echo "$output/$rpm"

# The tarball is one Killendar folder: the app, its libraries, the file type, both icons and the notices.
# It needs no installing; ./Killendar starts it where it was unpacked. It has no menu entry, because the
# packages' entry starts /opt/Killendar/Killendar and the tarball can be unpacked anywhere.
tree=$work/tar/Killendar
mkdir -p "$tree"
cp -a "$app/." "$tree/"
cp -a "$root/usr/share/mime/packages/killendar.xml" "$root/usr/share/icons/hicolor/128x128/apps/killendar.png" \
    "$root/usr/share/icons/hicolor/256x256/mimetypes/application-x-killendar.png" "$tree/"
cp -a "$doc" "$tree/doc"
tarball=killendar-${version}-linux-x86_64.tar.gz
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -czf "$work/$tarball" Killendar
cp --no-preserve=all "$work/$tarball" "$output/$tarball"
echo "$output/$tarball"

# The AppImage is one file that runs where it is saved: the AppImage starter, then a compressed AppDir holding the same
# app, libraries, menu entry, file type, icon and notices as the packages. The starter is downloaded like the other Linux
# binaries and refused unless it is the one third_party/AppImage/VENDORING.md names.
command -v mksquashfs > /dev/null || { echo "mksquashfs is missing. Install the squashfs-tools package." >&2; exit 1; }
starter=$work/runtime-x86_64
curl -fsSL -o "$starter" https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-x86_64
echo "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d  $starter" | sha256sum -c --quiet - \
    || { echo "The AppImage starter is not the one third_party/AppImage/VENDORING.md names." >&2; exit 1; }
appdir=$work/AppDir
mkdir -p "$appdir/usr/lib/killendar" "$appdir/usr/share"
cp -a "$app/." "$appdir/usr/lib/killendar/"
cp -a "$root/usr/share/applications" "$root/usr/share/mime" "$root/usr/share/icons" "$root/usr/share/doc" "$appdir/usr/share/"
install -m 644 "$source/third_party/AppImage/LICENSE.txt" "$appdir/usr/share/doc/killendar/appimage-runtime-LICENSE.txt"
# An AppImage has no fixed path, so its menu entry names the program, and the desktop's AppImage tools put the path in.
sed -e 's|^Exec=/opt/Killendar/Killendar|Exec=Killendar|' -e '/^\[Desktop Entry\]$/a X-AppImage-Version='"$version" \
    "$root/usr/share/applications/Killendar.desktop" > "$appdir/Killendar.desktop"
cp -a "$appdir/Killendar.desktop" "$appdir/usr/share/applications/Killendar.desktop"
cp -a "$root/usr/share/icons/hicolor/128x128/apps/killendar.png" "$appdir/killendar.png"
ln -s killendar.png "$appdir/.DirIcon"
tr -d '\r' < "$source/Linux/Package/AppRun" > "$appdir/AppRun"
chmod 755 "$appdir/AppRun"
# A build that lost any of these would start, or show, nothing.
for part in AppRun Killendar.desktop killendar.png usr/lib/killendar/Killendar usr/lib/killendar/libe_sqlcipher.so \
    usr/lib/killendar/libSkiaSharp.so usr/lib/killendar/libHarfBuzzSharp.so \
    usr/share/doc/killendar/copyright usr/share/doc/killendar/appimage-runtime-LICENSE.txt; do
    [ -e "$appdir/$part" ] || { echo "The AppImage would be missing $part." >&2; exit 1; }
done
grep -q '^Exec=/opt' "$appdir/Killendar.desktop" && { echo "The AppImage menu entry still starts /opt/Killendar." >&2; exit 1; }
mksquashfs "$appdir" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet
appimage=killendar-${version}-x86_64.AppImage
cat "$starter" "$work/files" > "$work/$appimage"
cp --no-preserve=all "$work/$appimage" "$output/$appimage"
chmod 755 "$output/$appimage"
echo "$output/$appimage"
