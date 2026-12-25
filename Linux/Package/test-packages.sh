#!/bin/bash
# Check the killendar packages and run the command line from each, without installing anything.
#   Linux/Package/test-packages.sh <folder build-packages.sh wrote to> <version>
set -euo pipefail
folder=$(realpath "$1") version=$2
package=$folder/killendar_${version}_amd64.deb
rpmfile=$folder/killendar-${version}-1.x86_64.rpm
tarball=$folder/killendar-${version}-linux-x86_64.tar.gz
appimage=$folder/killendar-${version}-x86_64.AppImage
for f in "$package" "$rpmfile" "$tarball" "$appimage"; do [ -f "$f" ] || { echo "FAIL: $f was not built" >&2; exit 1; }; done
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }

dpkg-deb --contents "$package" > "$work/contents"
if awk '$2 != "root/root"' "$work/contents" | grep -q .; then fail "a packaged file does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/contents" | grep -q .; then fail "another account can change a packaged file"; fi
if grep -qE '\.(dbg|pdb)$' "$work/contents"; then fail "the package carries debug files"; fi
[ "$(dpkg-deb --field "$package" Version)" = "$version" ] || fail "the package version is not $version"
scripts=$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -E '/(pre|post)(inst|rm)$' || true)
[ -z "$scripts" ] || fail "the package runs scripts as root: $scripts"
depends=$(dpkg-deb --field "$package" Depends)
# Ubuntu 22.04 has glibc 2.35 and ICU 70, and Debian 12 has glibc 2.36 and ICU 72.
needs=$(sed -n 's/.*libc6 (>= \([0-9.]*\)).*/\1/p' <<< "$depends")
[ -n "$needs" ] && dpkg --compare-versions "$needs" le 2.35 || fail "the app needs glibc ${needs:-of an unknown version}, and Ubuntu 22.04 has 2.35"
for icu in libicu70 libicu72; do grep -q "$icu\b" <<< "$depends" || fail "the package does not accept $icu"; done

root=$work/root
dpkg-deb --extract "$package" "$root"
app=$root/opt/Killendar
doc=$root/usr/share/doc/killendar
[ "$(readlink "$root/usr/bin/killendar")" = /opt/Killendar/Killendar ] || fail "killendar is not on the PATH"
entry=$root/usr/share/applications/Killendar.desktop
programs=$(sed -n 's/^Exec=\([^ ]*\).*/\1/p' "$entry")
[ -n "$programs" ] || fail "the menu entry starts nothing"
for program in $programs; do   # Open, and the list on the dock icon
    [ -x "$root$program" ] || fail "the menu entry starts $program, which is not in the package"
done
actions="--new-appointment --today --search --exit"
for action in $actions; do grep -qx -e "Exec=/opt/Killendar/Killendar $action" "$entry" || fail "the menu entry has no $action"; done
[ "$(grep -c '^\[Desktop Action ' "$entry")" = "$(wc -w <<< "$actions")" ] || fail "the menu entry has another action"
# The list's own icons are the desktop's, so only the entry's comes with the package.
# Panels and menus take the picture of their own size, and one that is missing is shrunk from the next larger one.
for size in 16 22 24 32 48 64 128 256; do
    icon=$root/usr/share/icons/hicolor/${size}x$size/apps/$(sed -n '/^\[Desktop Action /q; s/^Icon=//p' "$entry").png
    # A PNG says its width and height behind sixteen bytes.
    [ -f "$icon" ] && [ "$(od -An -tx1 -N24 "$icon" | tr -d ' \n')" = "89504e470d0a1a0a0000000d49484452$(printf '%08x%08x' "$size" "$size")" ] || fail "the menu entry's icon is missing or is not $size pixels wide"
done
grep -q 'pattern="\*\.kcal"' "$root/usr/share/mime/packages/killendar.xml" || fail "calendar files have no type"
[ -s "$root/usr/share/icons/hicolor/256x256/mimetypes/$(sed -n 's/.*<icon name="\([^"]*\)".*/\1/p' "$root/usr/share/mime/packages/killendar.xml").png" ] || fail "calendar files have no icon"
[ -f "$app/libe_sqlcipher.so" ] || fail "the encrypted database library is missing"
[ -s "$doc/copyright" ] || fail "the license is missing"
for part in skiasharp harfbuzzsharp ilcompiler; do
    ls "$doc" | grep -qi "$part.*notices" || fail "the third-party notices for $part are missing"
done
[ -s "$doc/LICENSE-SQLCipher.txt" ] && [ -s "$doc/LICENSE-LibTomCrypt.txt" ] || fail "the database library's licenses are missing"
grep -q "Copyright.*Avalonia" "$doc/avalonia-LICENSE.txt" && grep -q "WITHOUT WARRANTY" "$doc/avalonia-LICENSE.txt" || fail "Avalonia's license is incomplete"

# The command is started through a link, as it is from /usr/bin, with no display and a new account.
ln -s "$app/Killendar" "$work/killendar"
mkdir -p "$work/home"
cd "$work"
run() { env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$work/killendar" "$@"; }
run --help | grep -q "killendar agenda" || fail "the command line gives no help"

# Set KILLENDAR_FILE to a calendar with an appointment in the week of 2026-12-14 to have a real one read too.
if run agenda 2026-12-14 7 > "$work/closed" 2>&1; then fail "an agenda was read with Killendar closed"; fi
grep -q "Open and unlock Killendar" "$work/closed" || fail "a closed Killendar is not explained: $(cat "$work/closed")"
echo 'not a calendar, only text that is long enough to be taken for a file header' > "$work/broken.kcal"
if run agenda 2026-12-14 7 --database "$work/broken.kcal" > "$work/broken" 2>&1; then fail "a broken calendar was read"; fi
grep -q "encrypted or unreadable" "$work/broken" || fail "a broken calendar is not explained, so the database library did not load: $(cat "$work/broken")"
[ -z "${KILLENDAR_FILE:-}" ] || run agenda 2026-12-14 7 --database "$KILLENDAR_FILE" | grep -q '"title"' || fail "$KILLENDAR_FILE has no appointments in that week"
echo "PASS: the .deb is complete, belongs to root, runs no scripts, and its command line works."

# The RPM holds the same files as the .deb, runs no scripts, and asks for glibc 2.35 at most and libraries by soname.
# A Debian or Ubuntu builder has no RPM database, so queries use an empty one of their own.
mkdir "$work/rpmdb"
rpm() { command rpm --dbpath "$work/rpmdb" "$@"; }
[ "$(rpm -qp --qf '%{VERSION}' "$rpmfile")" = "$version" ] || fail "the RPM version is not $version"
[ -z "$(rpm -qp --scripts "$rpmfile")" ] || fail "the RPM runs scripts: $(rpm -qp --scripts "$rpmfile")"
rpm -qp --qf '[%{FILEUSERNAME}:%{FILEGROUPNAME} %{FILEMODES:perms} %{FILENAMES}\n]' "$rpmfile" > "$work/rpm-files"
if grep -v '^root:root ' "$work/rpm-files" | grep -q .; then fail "a file in the RPM does not belong to root"; fi
if awk '$2 !~ /^l/ && (substr($2, 6, 1) == "w" || substr($2, 9, 1) == "w")' "$work/rpm-files" | grep -q .; then fail "another account can change a file in the RPM"; fi
(cd "$root" && find opt usr ! -type d | sed 's:^:/:' | sort) > "$work/deb-list"
awk '{ print $3 }' "$work/rpm-files" | grep -vxE '/opt/Killendar|/usr/share/doc/killendar' | sort > "$work/rpm-list"
diff "$work/deb-list" "$work/rpm-list" > "$work/list-diff" || fail "the RPM and the .deb hold different files: $(cat "$work/list-diff")"
rpm -qp --requires "$rpmfile" > "$work/rpm-requires"
rneeds=$(grep -oP 'GLIBC_\K[0-9.]+' "$work/rpm-requires" | sort -V | tail -1)
dpkg --compare-versions "${rneeds:-9}" le 2.35 || fail "the RPM needs glibc ${rneeds:-of an unknown version}"
grep -q 'libicuuc.so.70' "$work/rpm-requires" && grep -q 'libicuuc.so.78' "$work/rpm-requires" || fail "the RPM does not accept ICU 70 to 78"
if grep -qi 'skiasharp\|harfbuzzsharp\|sqlcipher' "$work/rpm-requires"; then fail "the RPM asks for a library it carries itself"; fi
mkdir "$work/rpmroot"
(cd "$work/rpmroot" && rpm2cpio "$rpmfile" | cpio -idm --quiet)
for f in $(cat "$work/deb-list"); do
    [ -L "$root$f" ] || cmp -s "$root$f" "$work/rpmroot$f" || fail "$f differs between the RPM and the .deb"
done
echo "PASS: the RPM holds the .deb's files, belongs to root, runs no scripts, and its requirements are portable."

# The tarball is one Killendar folder owned by root, and the app runs from wherever it is unpacked.
tar -tvzf "$tarball" > "$work/tar-list"
if awk '$2 != "root/root" && $2 != "0/0"' "$work/tar-list" | grep -q .; then fail "a file in the tarball does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/tar-list" | grep -q .; then fail "another account can change a file in the tarball"; fi
if awk '{ print $6 }' "$work/tar-list" | grep -v '^Killendar/' | grep -q .; then fail "the tarball has files outside its Killendar folder"; fi
mkdir "$work/untar"
tar -xzf "$tarball" -C "$work/untar"
for f in Killendar libe_sqlcipher.so killendar.xml killendar.png application-x-killendar.png doc/copyright; do [ -e "$work/untar/Killendar/$f" ] || fail "the tarball has no $f"; done
# The packages' menu entry starts /opt/Killendar/Killendar, which the tarball does not unpack to.
[ ! -e "$work/untar/Killendar/Killendar.desktop" ] || fail "the tarball carries a menu entry that points at /opt/Killendar"
env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$work/untar/Killendar/Killendar" --help | grep -q "killendar agenda" || fail "the unpacked app gives no command line help"
echo "PASS: the tarball is one root-owned Killendar folder and its command line works."

# The AppImage holds the .deb's app, starts it through AppRun, and its menu entry runs the program wherever the file is.
[ -x "$appimage" ] || fail "the AppImage is not executable"
[ "$(head -c 4 "$appimage" | od -An -c | tr -d ' ')" = '177ELF' ] || fail "the AppImage does not start with its starter"
"$appimage" --appimage-extract > /dev/null || fail "the AppImage did not unpack"
squash=$work/squashfs-root
for f in $(ls "$app"); do cmp -s "$app/$f" "$squash/usr/lib/killendar/$f" || fail "$f differs between the AppImage and the .deb"; done
aentry=$squash/Killendar.desktop
grep -qx 'Exec=Killendar %f' "$aentry" || fail "the AppImage menu entry starts a fixed path"
for action in $actions; do grep -qx -e "Exec=Killendar $action" "$aentry" || fail "the AppImage menu entry has no $action"; done
grep -qx "X-AppImage-Version=$version" "$aentry" || fail "the AppImage version is not in its menu entry"
[ -f "$squash/killendar.png" ] && [ -L "$squash/.DirIcon" ] || fail "the AppImage has no icon"
[ -s "$squash/usr/share/doc/killendar/copyright" ] && [ -s "$squash/usr/share/doc/killendar/appimage-runtime-LICENSE.txt" ] || fail "the AppImage has no licenses"
env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 TZ=America/New_York timeout 60 "$squash/AppRun" --help | grep -q "killendar agenda" || fail "the AppImage gives no command line help"
echo "PASS: the AppImage holds the .deb's app, its menu entry and icon, its licenses, and its command line works."
