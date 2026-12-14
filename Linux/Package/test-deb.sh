#!/bin/bash
# Check a killendar package and run the command line from it, without installing anything.
#   Linux/Package/test-deb.sh <package> <version>
set -euo pipefail
package=$(realpath "$1") version=$2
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
for program in $programs; do   # Open, and Exit for a desktop without a tray
    [ -x "$root$program" ] || fail "the menu entry starts $program, which is not in the package"
done
grep -qx 'Exec=/opt/Killendar/Killendar --exit' "$entry" || fail "the menu entry has no Exit"
[ -f "$root/usr/share/icons/hicolor/128x128/apps/$(sed -n 's/^Icon=//p' "$entry").png" ] || fail "the menu entry's icon is missing"
grep -q 'pattern="\*\.kcal"' "$root/usr/share/mime/packages/killendar.xml" || fail "calendar files have no type"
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
echo "PASS: the package is complete, belongs to root, runs no scripts, and its command line works."
