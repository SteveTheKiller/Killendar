# e_sqlcipher.dll - vendored SQLCipher native (x64)

Replaces the deprecated `SQLitePCLRaw.lib.e_sqlcipher` NuGet package, whose entire line
was marked "legacy, no longer maintained" by its author in 2025. Building from upstream
source keeps us on current SQLCipher releases; the `SQLitePCLRaw.provider.e_sqlcipher`
package (a managed P/Invoke shim) still loads this DLL by name exactly as before.

The recipe reproduces SQLitePCL.raw's own build (github.com/ericsink/cb): the SQLCipher
amalgamation compiled with the LibTomCrypt crypto provider and AES-256-CBC, so the file
format, KDF (PBKDF2-HMAC-SHA512, 256000 iterations) and defaults are identical -
databases created under the old package open unchanged. The same DLL is vendored in
KillerNotes' and KillerShot's `third_party/sqlcipher/`; rebuild once, copy to all three, keep
the hashes equal.

## Current binary

| | |
|---|---|
| SQLCipher | 4.22.0 community (SQLite 3.55.0) |
| LibTomCrypt | 1.18.2 |
| Toolchain | llvm-mingw 20260616 (clang 22.1.8), ucrt |
| e_sqlcipher.dll sha256 | signed `e957232cbdc7c539c1046221ee958fd0e89ad6eb331d071fdea0714a1b781a2a` (unsigned build was `cea00690685a94f1f9cb4d6ebcf3a2e624c1d35b42edfd39b2010695352cf7e2`) |
| Signature | Signed and timestamped 2026-12-22 with the Open Source Developer Stephen Riley certificate. |

Source tarballs (verify before building):

| Tarball | URL | sha256 |
|---|---|---|
| sqlcipher v4.22.0 | github.com/sqlcipher/sqlcipher/archive/refs/tags/v4.22.0.tar.gz | `da37fa00352b7f95fbea49edbe564bceb6279ba780fe011caf6c3bf4d9807089` |
| libtomcrypt 1.18.2 | github.com/libtom/libtomcrypt/releases/download/v1.18.2/crypt-1.18.2.tar.xz | `96ad4c3b8336050993c5bc2cf6c057484f2b0f9f763448151567fbab5e767b84` |
| llvm-mingw 20260616 | github.com/mstorsjo/llvm-mingw/releases/download/20260616/llvm-mingw-20260616-ucrt-ubuntu-22.04-x86_64.tar.xz | `534b92e067b22a6b4441f48ae9240a3341b17825d04d577eab0cf85c44b4deda` |

## Dependency verification, December 22, 2026 (4.22.0)

The v4.22.0 tag is signed by Zetetic and the tarball holds the commit it points to, 9c847bd.
[SQLCipher 4.22.0](https://www.zetetic.net/blog/2026/12/15/sqlcipher-4.22.0-and-5.0.0-rc.1-release/)
moves to SQLite 3.55.0 and handles errors during a rekey better. `PBKDF2_ITER` is still 256000 and
`PRAGMA cipher_settings` is the same as in 4.20.0, so files open in both directions. SQLCipher 5
changes the defaults and is not a drop-in replacement.

The build now also defines `SQLITE_EXTRA_INIT_MUTEXED`, which SQLCipher strongly recommends since
4.21.0. It finishes setting up before a second connection can start.

The same toolchain rebuilt 4.20.0 first. That DLL matched the shipped one apart from its
timestamps and signature.

`Killendar.Tests/Fixtures/sqlcipher-4.20.0-calendar.kdb` and `sqlcipher-4.20.0-calendar-plain.kdb`
are calendars written by the 4.20.0 build, with and without a password.
`SqlCipherUpgradeCompatTests` opens them with the bundled library, checks the event and search,
refuses a wrong password, adds, changes and removes the password and asserts
`PRAGMA cipher_version` reports `4.22.0 community`. On the next bump, regenerate the fixtures on
the old build first (set `KILLENDAR_WRITE_SQLCIPHER_FIXTURE` to a folder and run
`WriteFixtureWhenRequested`), then swap the DLL and update the expected version.

Copying a DLL in keeps its old timestamp, and MSBuild then keeps embedding the previous
one. Touch the file (or rebuild clean) after replacing it.

## Dependency verification, October 20, 2026

The DLL matches KillerShot's 4.19.0 development rebuild by SHA-256. Separate Windows
processes created an encrypted FTS5 database using 4.18.0, then opened and searched it
using this DLL. The content was preserved, the header remained encrypted, a wrong
password returned SQLITE_NOTADB, and cipher_version reported 4.19.0 community.

[SQLCipher 4.19.0](https://www.zetetic.net/blog/2026/09/08/sqlcipher-4.19.0-release/)
fixes export alias quoting and invalid hexkey URI handling. Signing, timestamping,
installer validation and final release review remain open.

## Build (Linux host, cross-compiles to Windows x64)

Extract the three tarballs into one folder. Generate the amalgamation first
(needs tclsh):

```sh
cd sqlcipher-4.22.0 && ./configure --with-tempstore=yes && make sqlite3.c && cd ..
```

Then run `build-e_sqlcipher.sh` (in this folder). It compiles the amalgamation plus the
34 LibTomCrypt files SQLCipher's libtomcrypt provider needs, with the same define set
SQLitePCL.raw used, and strips the result.

## libe_sqlcipher.so (Linux x64)

The same SQLCipher and LibTomCrypt sources, crypto provider and key settings, built for the
engine on Linux. A `.kcal` written on either system opens on the other.

| | |
|---|---|
| SQLCipher | 4.22.0 community (SQLite 3.55.0) |
| LibTomCrypt | 1.18.2 |
| Toolchain | gcc 15.2.0 (Ubuntu 15.2.0-16ubuntu1) |
| Needs | glibc 2.34 or later |
| libe_sqlcipher.so sha256 | `0f1c0d10bc369194569a25937aa1b84cc6081f2b43016c4cafdcda4808474e88` |

The library is not kept in git. `make-libe_sqlcipher.sh` builds it on every Linux package build:
it downloads the SQLCipher and LibTomCrypt tarballs above, refuses either one whose SHA-256
differs, checks `PBKDF2_ITER` is still 256000, generates the amalgamation and runs
`build-libe_sqlcipher.sh`. The sha256 above is what that build gives today. `glibc-compat.h` is included into every file so the
library still loads on distributions older than the build host.

A plain `dotnet build` or `dotnet test` on Linux doesn't build it. In a fresh clone, run this once
first, from the repository's root:

```sh
bash third_party/sqlcipher/make-libe_sqlcipher.sh third_party/sqlcipher/libe_sqlcipher.so
```

Nothing extracts this library at run time: the engine project copies it beside the program,
where .NET finds it by name. Rebuild it whenever the DLL moves to a new SQLCipher version, so
both systems keep the same one.

## Verification checklist (repeat on every rebuild)

- PE32+ x64 DLL; imports limited to KERNEL32, ADVAPI32 and ucrt api-sets
- Exports include sqlite3_key, sqlite3_key_v2, sqlite3_rekey, sqlite3_open_v2
- `PBKDF2_ITER` in src/sqlcipher.c still 256000, or existing databases stop opening
- A native build of the identical sources passes a round-trip smoke test: FTS5 MATCH
  works, the file header is not plaintext, a wrong key fails with SQLITE_NOTADB,
  `PRAGMA cipher_version` reports the expected version
- On Windows: open an existing encrypted database, run a search, change the password

## Licenses

SQLCipher: BSD-style (Zetetic LLC). LibTomCrypt 1.18.2: dual WTFPL/public domain.
Both are GPLv3-compatible. This is SQLCipher Community Edition built unofficially;
it is not a Zetetic-supported binary.
