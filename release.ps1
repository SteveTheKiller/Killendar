# release.ps1 - Killendar release workflow
# Builds, signs (Certum via SimplySign, family convention), refreshes the landing page,
# tags, and publishes a GitHub release.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.
#
# Usage:
#   .\test.ps1                 # run first; release does not repeat the tests
#   .\release.ps1              # full release for the version in the csproj
#   .\release.ps1 -DryRun      # everything except the site push, tag push and gh release
#   .\release.ps1 -SkipSign -DryRun # local test build only - never release unsigned
#   .\release.ps1 -Choco       # also pack/push the Chocolatey package after the release
#
# winget is NOT submitted from here. Like KillerScan, this repo has
# .github/workflows/winget-release.yml, which fires on "release: published" and runs komac
# itself - so adding a komac call here would double-submit. Do not add one.
#
# The site is NOT deployed from here. killendar.net is a manual Cloudflare Pages drop, so
# this script rewrites killendar-landing/ with the real release facts and commits it; you drag the
# folder over when you are ready. Committing before the tag is what makes the tag match what
# the site claims.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing cert (40 hex chars). Preferred over CertName.
    [string]$CertThumbprint = "",
    # Fallback: CN match in the Windows cert store, as in the other Killer release scripts.
    [string]$CertName = "Open Source Developer Stephen Riley",
    [switch]$SkipSign,
    [switch]$Choco,
    [string]$ChocoApiKey = $env:CHOCO_API_KEY
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

if ($SkipSign -and -not $DryRun) { Fail '-SkipSign is only allowed with -DryRun. Unsigned builds cannot be published.' }

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# Landing-page find/replace that refuses to silently do nothing. If a page's markup changes,
# a plain -replace leaves stale release facts behind while the release appears successful.
function Edit-SiteFact {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [Parameter(Mandatory)][string]$Pattern,
        [Parameter(Mandatory)][AllowEmptyString()][string]$Replacement,
        [Parameter(Mandatory)][string]$What
    )
    if ($Text -notmatch $Pattern) {
        Fail "Landing page: could not find $What. The markup changed - update its pattern in release.ps1."
    }
    return ($Text -replace $Pattern, $Replacement)
}

# Resolve the repo's default branch instead of hardcoding it, so the same script works across
# the Killer family. origin/HEAD is the best hint but it can go stale - it keeps naming a
# branch that was renamed away - so a candidate is only accepted if it still exists on the
# remote. Order: whatever origin/HEAD claims, then main, then master.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }

    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($c in @('main', 'master')) { if ($candidates -notcontains $c) { $candidates += $c } }

    foreach ($c in $candidates) {
        if ($c -and $remoteHeads -contains $c) { return $c }
    }
    return $null
}

# --- 1. Read version from the csproj (single source of truth) ---
Step "Reading version from Killendar.csproj"
$csproj = Get-Content -Path 'Killendar.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') {
    Fail 'No <Version>x.y.z</Version> found in Killendar.csproj'
}
$Version = $Matches[1]
$Tag = "v$Version"
Write-Host "Version: $Version (tag $Tag)"

# --- 2. Preflight: clean tree, on the default branch, up to date, tag free ---
Step "Preflight checks"
$defaultBranch = Get-DefaultBranch
if (-not $defaultBranch) { Fail 'Could not determine the default branch from origin' }
Write-Host "Default branch: $defaultBranch"

$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne $defaultBranch) { Fail "On branch '$branch', expected $defaultBranch" }

$dirty = git status --porcelain
if ($dirty) { Fail "Working tree is not clean. Commit or stash first:`n$($dirty -join "`n")" }

git fetch origin $defaultBranch --quiet
if ($LASTEXITCODE -ne 0) { Fail 'Could not fetch the default branch from origin.' }
$local = (git rev-parse HEAD).Trim()
$remote = (git rev-parse "origin/$defaultBranch").Trim()
if ($local -ne $remote) { Fail "Local $defaultBranch and origin/$defaultBranch differ. Push or pull first." }

$existing = git tag --list $Tag
if ($existing) { Fail "Tag $Tag already exists" }

$remoteTag = git ls-remote --tags origin $Tag
if ($remoteTag) { Fail "Tag $Tag already exists on origin" }

# CHANGELOG must have a dated section for this version
$changelog = Get-Content -Path 'CHANGELOG.md' -Raw
if ($changelog -match [regex]::Escape("## [$Version] - Unreleased")) {
    Fail "CHANGELOG.md section [$Version] is still marked Unreleased"
}
if ($changelog -notmatch [regex]::Escape("## [$Version]")) {
    Fail "CHANGELOG.md has no [$Version] section"
}

# The About card shows <ReleaseDate> next to the version so users can tell how old their
# build is. It is a hand-edited csproj field, so it silently goes stale unless something
# checks it - that something is here. It must equal the date on this version's CHANGELOG
# section, which is the date the release actually goes out.
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
    Fail 'No <ReleaseDate>yyyy-MM-dd</ReleaseDate> found in Killendar.csproj'
}
$csprojReleaseDate = $Matches[1]
if ($changelog -notmatch ('## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})')) {
    Fail "CHANGELOG.md section [$Version] has no yyyy-MM-dd date"
}
$changelogDate = $Matches[1]
if ($csprojReleaseDate -ne $changelogDate) {
    Fail "csproj <ReleaseDate> is $csprojReleaseDate but CHANGELOG [$Version] is dated $changelogDate. Bump the csproj."
}
Write-Host "Release date: $csprojReleaseDate"

# Every release also ships the Linux package and the Android app, so their inputs are checked here,
# before anything is built. The Linux package reads its version from its own csproj, so a mismatch
# would quietly ship the wrong number.
$linuxCsproj = Get-Content -Path 'Linux\Killendar.Linux.csproj' -Raw
if ($linuxCsproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'No <Version> in Linux\Killendar.Linux.csproj' }
if ($Matches[1] -ne $Version) { Fail "Linux\Killendar.Linux.csproj says $($Matches[1]) but Killendar.csproj says $Version" }
$androidKey = if ($env:KILLER_ANDROID_KEY) { $env:KILLER_ANDROID_KEY } else { [Environment]::GetEnvironmentVariable('KILLER_ANDROID_KEY', 'User') }
if (-not $androidKey -or -not (Test-Path $androidKey)) { Fail 'KILLER_ANDROID_KEY has to name the Android signing key file.' }
if (-not (Get-Command wsl -ErrorAction SilentlyContinue)) { Fail 'WSL is needed to build the Linux package.' }
# The package repository is published after the release is public, so its login and signing key are
# checked here, where -DryRun sees them, instead of failing after the tag.
try { & (Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Test-PublishReady.ps1') }
catch { Fail "packages.killertools.net could not be published: $($_.Exception.Message)" }

Write-Host 'Preflight OK'

# The Microsoft Store listing installs the versioned installer the Cloudflare Worker serves from
# the GitHub release. Check the Store credentials and that no submission is in progress now, so a
# problem stops the release before anything is built or published.
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP9B15HXZ5L7G5'; PackageUrl = "https://killendar.net/store/$Version/Killendar.exe" }
& $storeScript @storeArgs -PreflightOnly

# --- 3. Vulnerable package scan (required at every release) ---
Step "Scanning for vulnerable packages"
dotnet restore | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'Package restore failed' }
$scan = dotnet list package --vulnerable --include-transitive 2>&1 | Out-String
$scanExit = $LASTEXITCODE
Write-Host $scan
if ($scanExit -ne 0) { Fail 'Vulnerable-package scan failed' }
if ($scan -match 'has the following vulnerable packages') {
    Fail 'Vulnerable packages found. Resolve before releasing.'
}

# --- 4. Release content checks (run test.ps1 before starting this script) ---

# Every localization must contain the complete English key set. Matching placeholders are
# required because a translated string can load successfully and still fail at runtime when
# string.Format receives a value the translation discarded or renumbered.
Step "Checking translations"
function Read-StringMap([string]$Path) {
    [xml]$document = Get-Content -Path $Path -Raw
    $map = @{}
    foreach ($node in $document.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $map[$key] = [string]$node.InnerText }
    }
    return $map
}

$englishStrings = Read-StringMap (Join-Path $PSScriptRoot 'Strings\en-US.xaml')
if ($englishStrings.Count -eq 0) { Fail 'English translation file contains no resource keys' }
foreach ($localeFile in Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml') {
    if ($localeFile.Name -eq 'en-US.xaml') { continue }
    $localized = Read-StringMap $localeFile.FullName
    $missing = @($englishStrings.Keys | Where-Object { -not $localized.ContainsKey($_) })
    $extra = @($localized.Keys | Where-Object { -not $englishStrings.ContainsKey($_) })
    $empty = @($localized.Keys | Where-Object { [string]::IsNullOrWhiteSpace($localized[$_]) })
    $placeholderMismatch = @()
    foreach ($key in $englishStrings.Keys) {
        if (-not $localized.ContainsKey($key)) { continue }
        $englishPlaceholders = @([regex]::Matches($englishStrings[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        $localizedPlaceholders = @([regex]::Matches($localized[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        if ([string]::Join('|', $englishPlaceholders) -ne
            [string]::Join('|', $localizedPlaceholders)) {
            $placeholderMismatch += $key
        }
    }
    if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholderMismatch.Count) {
        Fail "$($localeFile.Name) is incomplete: missing=$($missing.Count), extra=$($extra.Count), empty=$($empty.Count), placeholder mismatches=$($placeholderMismatch.Count)"
    }
}
Write-Host "Translations OK: $($englishStrings.Count) keys across $((Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml').Count) languages"

# No en dashes or em dashes anywhere, translations and the landing script included - the
# KillerNotes rule. One rule applied everywhere beats a per-language exemption list. At release
# time the clean-tree check guarantees every candidate file is tracked, so git grep covers the
# complete candidate.
Step "Checking punctuation"
$dashMatches = @(git grep -n -I -P '[\x{2013}\x{2014}]' -- . 2>$null)
$dashGrepExit = $LASTEXITCODE
if ($dashGrepExit -notin 0, 1) { Fail "Punctuation scan failed with exit code $dashGrepExit" }
if ($dashMatches.Count -gt 0) {
    Fail "En/em dashes found in $($dashMatches.Count) place(s). Use a single hyphen.`n$($dashMatches -join "`n")"
}
Write-Host 'Punctuation OK'

# --- 5. Clean Release publish (FolderProfile: net48, win-x64) ---
Step "Building Release (publish)"
if (Test-Path 'bin\Release') { Remove-Item 'bin\Release' -Recurse -Force }

$msbuild = $null
$vsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vsWhere) {
    $vsPath = & $vsWhere -latest -requires Microsoft.Component.MSBuild -property installationPath 2>$null
    if ($vsPath) {
        $candidate = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
        if (Test-Path $candidate) { $msbuild = $candidate }
    }
}
if ($msbuild) {
    & $msbuild 'Killendar.csproj' /t:Publish /p:PublishProfile=FolderProfile /p:Configuration=Release /m /nologo /v:m
} else {
    & dotnet publish 'Killendar.csproj' /p:PublishProfile=FolderProfile -c Release
}
if ($LASTEXITCODE -ne 0) { Fail 'Build failed' }

$publishDir = 'bin\Release\net48\publish'
$exe = Join-Path $publishDir 'Killendar.exe'
if (-not (Test-Path $exe)) { Fail "Expected output not found: $exe" }

# Sanity check: built file version matches the csproj version
$fileVersion = (Get-Item $exe).VersionInfo.FileVersion
Write-Host "Built Killendar.exe FileVersion $fileVersion"
if ($fileVersion -notlike "$Version*") {
    Fail "Built FileVersion $fileVersion does not match csproj version $Version"
}

# --- 6. Single-exe check ---
# Costura embeds every managed dependency and SqlCipherBootstrap carries the native library,
# so Killendar.exe alone is the release asset. A small file means the embedding step failed.
Step "Verifying single-exe packaging"
$exeSize = (Get-Item $exe).Length
$unsignedMB = '{0:N2} MB' -f ($exeSize / 1MB)
if ($exeSize -lt 3MB) {
    Fail "Killendar.exe is only $unsignedMB - Costura does not appear to have embedded the dependencies."
}
Write-Host "Killendar.exe is $unsignedMB (unsigned)"

# --- 7. Sign (Certum via SimplySign, same flow as the other Killer release scripts) ---
if ($SkipSign) {
    Write-Host ""
    Write-Host 'SkipSign: Killendar.exe will be UNSIGNED - do not release this build' -ForegroundColor Red
} else {
    Step "Signing Killendar.exe"
    $ssProc = Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue
    if (-not $ssProc) {
        Write-Warning 'SimplySign Desktop does not appear to be running.'
        Write-Host 'Start it and wait for Connected, then press Enter to continue (Ctrl+C aborts).'
        $null = Read-Host
    }

    # PATH first (covers shells where ProgramFiles(x86) is not in the environment), then the SDK kit dir.
    $signtool = (Get-Command signtool -ErrorAction SilentlyContinue).Source
    if (-not $signtool) {
        $kitBase = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
        if (-not (Test-Path $kitBase)) { $kitBase = 'C:\Program Files (x86)\Windows Kits\10\bin' }
        if (Test-Path $kitBase) {
            $signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
                        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
    }
    if (-not $signtool) { Fail 'signtool.exe not found. Install the Windows SDK.' }
    Write-Host "signtool: $signtool"

    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }

    # TSA endpoints - tried in order; first success wins.
    $tsaList = @(
        'http://timestamp.digicert.com',
        'http://timestamp.sectigo.com',
        'http://ts.ssl.com'
    )
    $signedOk = $false
    foreach ($tsa in $tsaList) {
        Write-Host "Trying TSA: $tsa"
        & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs /d 'Killendar' /du 'https://killendar.net' /v $exe
        if ($LASTEXITCODE -eq 0) { $signedOk = $true; break }
        Write-Warning "TSA $tsa failed (exit $LASTEXITCODE). Trying next..."
        Start-Sleep -Seconds 3
    }
    if (-not $signedOk) { Fail 'Signing failed on all TSA endpoints. Is SimplySign Desktop connected?' }

    # Post-sign gate: abort if the chain does not validate to a trusted root.
    & $signtool verify /pa /v $exe
    if ($LASTEXITCODE -ne 0) { Fail 'signtool verify FAILED - the signed exe does not pass trust validation. DO NOT RELEASE.' }
    Write-Host 'Signed, timestamped, and chain-verified' -ForegroundColor Green
}

# --- 8. Source bundle (GPL3 family convention) ---
# The Publish target already runs bundle-source.ps1, but call it again as a safety net:
# it never overwrites an existing bundle, so this is a no-op when the zip is already there.
Step "Bundling source"
& (Join-Path $PSScriptRoot 'build\bundle-source.ps1') -ProjectDir $PSScriptRoot -Version $Version -AppName 'Killendar' -PublishDir $publishDir
$srcZip = Join-Path $publishDir "Killendar-$Version-src.zip"
if (-not (Test-Path $srcZip)) { Fail "Source bundle not produced: $srcZip (is git installed and is this a repo?)" }
$srcZipMB = '{0:N2} MB' -f ((Get-Item $srcZip).Length / 1MB)
Write-Host "Source bundle: $srcZip ($srcZipMB)"

# --- 8b. Linux package and Android app ---
# Both are built and checked before any release fact is written, because the landing page and
# SHA256SUMS.txt list them. The names carry no version so the site's download links never go stale.
Step "Building the Linux package"
try { & (Join-Path $PSScriptRoot 'build\package-linux.ps1') -Version $Version -OutputDir $publishDir }
catch { Fail $_.Exception.Message }
$deb = Join-Path $publishDir 'Killendar-linux-amd64.deb'
$rpm = Join-Path $publishDir 'Killendar-linux-x86_64.rpm'
$tgz = Join-Path $publishDir 'Killendar-linux-x86_64.tar.gz'
$appImage = Join-Path $publishDir 'Killendar-x86_64.AppImage'
foreach ($f in $deb, $rpm, $tgz, $appImage) { if (-not (Test-Path $f)) { Fail "Linux package not produced: $f" } }

Step "Building the Android app"
try { & (Join-Path $PSScriptRoot 'build\package-android.ps1') -Version $Version -OutputDir $publishDir }
catch { Fail $_.Exception.Message }
$apk = Join-Path $publishDir 'Killendar.apk'
if (-not (Test-Path $apk)) { Fail "Android app not produced: $apk" }

# --- 9. Checksums (SHA256SUMS.txt) ---
# About.cs DoSelfUpdateAsync downloads this asset from the release, next to the exe, and
# verifies the download against it. WITHOUT it the Update button falls back to just opening
# the releases page. The updater matches the line starting with Killendar.exe and takes the
# LAST whitespace token as the hash, so the padded columns below are fine.
Step "Writing SHA256SUMS.txt"
# Size and hash both come from the exe in its FINAL, signed state - this is the file people
# actually download, so it is what the landing page must describe.
$exeMB    = '{0:N2} MB' -f ((Get-Item $exe).Length / 1MB)
Write-Host "Signed Killendar.exe is $exeMB"
$exeHash  = (Get-FileHash $exe -Algorithm SHA256).Hash
$srcHash  = (Get-FileHash $srcZip -Algorithm SHA256).Hash
$debHash  = (Get-FileHash $deb -Algorithm SHA256).Hash
$apkHash  = (Get-FileHash $apk -Algorithm SHA256).Hash
$rpmHash  = (Get-FileHash $rpm -Algorithm SHA256).Hash
$tgzHash  = (Get-FileHash $tgz -Algorithm SHA256).Hash
$appImageHash = (Get-FileHash $appImage -Algorithm SHA256).Hash
$debMB    = '{0:N2} MB' -f ((Get-Item $deb).Length / 1MB)
$rpmMB    = '{0:N2} MB' -f ((Get-Item $rpm).Length / 1MB)
$tgzMB    = '{0:N2} MB' -f ((Get-Item $tgz).Length / 1MB)
$appImageMB = '{0:N2} MB' -f ((Get-Item $appImage).Length / 1MB)
$apkMB    = '{0:N2} MB' -f ((Get-Item $apk).Length / 1MB)
$sumsFile = Join-Path $publishDir 'SHA256SUMS.txt'
# A Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take an app back a version (KillerUI Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
$sumsLines = @(
    "Version  $Version",
    ('{0,-30} {1}' -f 'Killendar.exe', $exeHash),
    ('{0,-30} {1}' -f 'Killendar-linux-amd64.deb', $debHash),
    ('{0,-30} {1}' -f 'Killendar-linux-x86_64.rpm', $rpmHash),
    ('{0,-30} {1}' -f 'Killendar-linux-x86_64.tar.gz', $tgzHash),
    ('{0,-30} {1}' -f 'Killendar-x86_64.AppImage', $appImageHash),
    ('{0,-30} {1}' -f 'Killendar.apk', $apkHash),
    ('{0,-30} {1}' -f (Split-Path $srcZip -Leaf), $srcHash)
)
Set-Content -Path $sumsFile -Value $sumsLines -Encoding ascii
Write-Host ($sumsLines -join "`n")

# Sign SHA256SUMS.txt with the package key, the one that signs packages.killertools.net. A Linux AppImage update takes
# only a binary detached signature with SHA-512 (KillerUI Linux/Kit/ReleaseSignature.cs), so there is no --armor and the
# digest is named. The passphrase is the generic Credential Manager entry KillerTools.PackageSigningPassphrase and reaches
# WSL's gpg on stdin, never on a command line or in the environment. The helpers are copied from KillerPDF's release.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $ErrorActionPreference = 'Continue'    # Windows PowerShell 5.1 would stop on gpg's normal stderr text
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}
$sigFile = "$sumsFile.sig"
if ($SkipSign) {
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    Write-Host "-SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigFile) (ConvertTo-WslPath $sumsFile)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigFile)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigFile $sumsFile $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "SHA256SUMS.txt signed with the package key: $sigFile" -ForegroundColor Green
}
# A -SkipSign build has no signature, so it must not be named in the upload.
$sumsFiles = @(@($sumsFile, $sigFile) | Where-Object { Test-Path -LiteralPath $_ })

# --- 10. Landing page + README release info ---
# killendar.net is a MANUAL Cloudflare Pages drop, so nothing here deploys. The hero block
# (version, released, size, sha256), the verEgg footer on every page, and the README's GPL3
# source-zip link all carry release facts the script already knows, so they are rewritten and
# committed BEFORE the tag. The hero carries a size row like KillerScan's, but the hash is
# stored UPPERCASE here, so the patterns below match this site, not that one.
# ReadAllText/WriteAllText keep the files BOM-less UTF-8 (PS 5.1 Set-Content -Encoding UTF8 adds a BOM).
Step "Updating killendar-landing and README release info"
# ONE source of truth for the release date: the csproj <ReleaseDate> that preflight already
# checked against the CHANGELOG, and that the About card reads out of the assembly. Using
# Get-Date here would stamp the site with whatever day the script happened to run, so bumping
# the version one day and releasing the next would silently disagree with the app.
$releaseDate = $csprojReleaseDate
$hashUpper   = $exeHash.ToUpper()
$siteDir     = Join-Path (Get-Location).Path 'killendar-landing'

$indexPath = Join-Path $siteDir 'index.html'
$indexRaw  = [System.IO.File]::ReadAllText($indexPath)
$indexNew  = $indexRaw
$indexNew  = Edit-SiteFact $indexNew '(<span class="k">version</span>&nbsp;<span class="v">)Killendar v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "Killendar v$Version") 'the hero version'
$indexNew  = Edit-SiteFact $indexNew '(<span class="k">released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' ('${1}' + $releaseDate) 'the hero released date'
# The checksums dialog lists every download. The block between its two markers is rewritten whole,
# so a file added or dropped here never leaves a stale row behind. A hash is two lines of 32.
function Format-SumRow([string]$File, [string]$Meta, [string]$Hash) {
    $h = $Hash.ToUpper()
    return '<div class="sum"><span class="sum-file">' + $File + '</span><span class="sum-meta">' + $Meta +
        '</span><span class="v hash">' + $h.Substring(0, 32) + '<br>' + $h.Substring(32, 32) + '</span></div>'
}
$sumRows = @(
    (Format-SumRow 'Killendar.exe' "Windows 10/11 x64, $exeMB" $exeHash),
    (Format-SumRow 'Killendar-linux-amd64.deb' "Debian, Ubuntu x64, $debMB" $debHash),
    (Format-SumRow 'Killendar-linux-x86_64.rpm' "Fedora, openSUSE Leap 16, Tumbleweed x64, $rpmMB" $rpmHash),
    (Format-SumRow 'Killendar-linux-x86_64.tar.gz' "Any Linux x64, $tgzMB" $tgzHash),
    (Format-SumRow 'Killendar-x86_64.AppImage' "Any Linux x64, no install, $appImageMB" $appImageHash),
    (Format-SumRow 'Killendar.apk' "Android 10 or newer, $apkMB" $apkHash),
    (Format-SumRow (Split-Path $srcZip -Leaf) "Source code, $srcZipMB" $srcHash)
) -join "`n"
$indexNew  = Edit-SiteFact $indexNew '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list'
$indexNew  = Edit-SiteFact $indexNew '(<p class="sums-ver">)Killendar v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "Killendar v$Version") 'the checksums version'

# README: the GPL3 corresponding-source link must point at THIS release's zip.
$readmePath = Join-Path (Get-Location).Path 'README.md'
$readmeRaw  = [System.IO.File]::ReadAllText($readmePath)
$readmeNew  = Edit-SiteFact $readmeRaw '/releases/download/v[0-9]+\.[0-9]+\.[0-9]+/Killendar-[0-9]+\.[0-9]+\.[0-9]+-src\.zip' "/releases/download/$Tag/Killendar-$Version-src.zip" 'the README corresponding-source link'

# Validate every footer during DryRun too. A stale or renamed footer is a release failure,
# not a warning after publication.
$footerUpdates = @{}
foreach ($page in 'index.html', 'about.html', 'technical.html') {
    $p = Join-Path $siteDir $page
    if (-not (Test-Path $p)) { Fail "Landing page is missing required file: $page" }
    $raw = if ($page -eq 'index.html') { $indexNew } else { [System.IO.File]::ReadAllText($p) }
    $footerUpdates[$p] = Edit-SiteFact $raw '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "v$Version") "the verEgg footer version in $page"
}

# DryRun must not touch the working tree. Writing here would leave the tree dirty, and the
# preflight on the NEXT (real) run would then fail on the very files this run modified.
if ($DryRun) {
    Write-Host "DryRun: would write these release facts and commit them:" -ForegroundColor Yellow
    Write-Host "  version  : Killendar v$Version"
    Write-Host "  released : $releaseDate"
    Write-Host "  checksums: Killendar.exe $exeMB, .deb $debMB, .rpm $rpmMB, .tar.gz $tgzMB, AppImage $appImageMB, Killendar.apk $apkMB, source $srcZipMB"
    Write-Host "  verEgg   : v$Version on index, about, technical, howto"
    Write-Host "  README   : source zip link -> $Tag$(if ($readmeNew -eq $readmeRaw) { ' (already current)' })"
    Write-Host "DryRun: working tree left untouched." -ForegroundColor Yellow
} else {
    foreach ($p in $footerUpdates.Keys) {
        $raw = [System.IO.File]::ReadAllText($p)
        $new = $footerUpdates[$p]
        if ($new -ne $raw) { [System.IO.File]::WriteAllText($p, $new) }
    }

    if ($readmeNew -ne $readmeRaw) { [System.IO.File]::WriteAllText($readmePath, $readmeNew) }
}

# Check counts written by hand in the README and site. These are release claims, so a mismatch
# stops publication instead of leaving incorrect documentation attached to the tag.
$numberWords = @{
    1 = 'one'; 2 = 'two'; 3 = 'three'; 4 = 'four'; 5 = 'five'; 6 = 'six'; 7 = 'seven'
    8 = 'eight'; 9 = 'nine'; 10 = 'ten'; 11 = 'eleven'; 12 = 'twelve'; 13 = 'thirteen'
    14 = 'fourteen'; 15 = 'fifteen'; 16 = 'sixteen'
}

function Test-CountClaim {
    param([string]$Label, [int]$Actual, [string]$Noun, [string[]]$Paths)

    $word = $numberWords[$Actual]
    foreach ($p in $Paths) {
        if (-not (Test-Path $p)) { continue }
        $text = [System.IO.File]::ReadAllText($p)
        $name = Split-Path $p -Leaf
        $num = '([0-9]+|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen)'
        $patterns = @(
            "(?i)\b$num\s+(?:killer\s+)?$Noun\b",
            "(?i)\b$Noun\b\s*(?:</b>)?\s*[-:：]\s*$num\b"
        )
        foreach ($pattern in $patterns) {
            foreach ($match in [regex]::Matches($text, $pattern)) {
                $said = $match.Groups[1].Value
                $ok = if ($said -match '^[0-9]+$') {
                    [int]$said -eq $Actual
                } else {
                    $said.ToLower() -eq $word
                }
                if (-not $ok) {
                    Fail "$name claims '$($match.Value.Trim())' but the repo ships $Actual $Label."
                }
            }
        }
    }
}

$docFiles = @($readmePath) + @('index.html', 'about.html', 'technical.html', 'kd.js') |
    ForEach-Object { if ([System.IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $siteDir $_ } }

$localeCount = (Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml' -ErrorAction SilentlyContinue).Count
if ($localeCount -gt 0) { Test-CountClaim 'languages' $localeCount 'languages' $docFiles }

$themeCount = (Get-ChildItem (Join-Path $PSScriptRoot 'Themes') -Filter '*.xaml' -ErrorAction SilentlyContinue).Count
if ($themeCount -gt 0) { Test-CountClaim 'themes' $themeCount 'themes' $docFiles }

if ($DryRun) {
    Write-Host "DryRun: would commit and push killendar-landing + README for v$Version"
} else {
    $siteDirty = git status --porcelain killendar-landing README.md
    if ($siteDirty) {
        git add -- @docFiles
        if ($LASTEXITCODE -ne 0) { Fail 'Could not stage landing page / README updates' }
        git commit --only @docFiles -m "v${Version} - docs: update site and README release info" --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Could not commit landing page / README updates' }
        git push origin $defaultBranch --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Landing page / README commit failed to push' }
        Write-Host "killendar-landing and README updated to v$Version and pushed"
        Write-Host 'Remember: killendar.net does NOT auto-deploy. Drag killendar-landing/ into Cloudflare Pages.' -ForegroundColor Yellow
    } else {
        Write-Host 'killendar-landing and README already current'
    }
}

# --- 11. Release notes from the CHANGELOG section ---
Step "Extracting release notes from CHANGELOG.md"
$lines = Get-Content -Path 'CHANGELOG.md'
$notes = New-Object System.Collections.Generic.List[string]
$inSection = $false
foreach ($line in $lines) {
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
    if ($inSection -and $line -match '^## \[') { break }
    if ($inSection) { $notes.Add($line) }
}
if ($notes.Count -eq 0) { Fail "Could not extract [$Version] notes from CHANGELOG.md" }
$notesFile = Join-Path $env:TEMP "Killendar-$Version-notes.md"
$notes -join "`r`n" | Set-Content -Path $notesFile -Encoding UTF8
Write-Host "Notes written to $notesFile ($($notes.Count) lines)"

if ($DryRun) {
    Step "DryRun: stopping before tag and release"
    Write-Host "Would create tag $Tag, push it, and publish a release with:"
    Write-Host "  Killendar.exe ($exeMB)"
    Write-Host "  Killendar-linux-amd64.deb ($debMB)"
    Write-Host "  Killendar-linux-x86_64.rpm ($rpmMB)"
    Write-Host "  Killendar-linux-x86_64.tar.gz ($tgzMB)"
    Write-Host "  Killendar-x86_64.AppImage ($appImageMB)"
    Write-Host "  Killendar.apk ($apkMB)"
    Write-Host "  $(Split-Path $srcZip -Leaf) ($srcZipMB)"
    Write-Host "  SHA256SUMS.txt"
    if (-not $SkipSign) { Write-Host "  SHA256SUMS.txt.sig" }
    exit 0
}

# --- 12. Tag and push ---
Step "Tagging $Tag"
git tag -a $Tag -m "Killendar $Tag"
if ($LASTEXITCODE -ne 0) { Fail 'Tag creation failed' }
git push origin $Tag
if ($LASTEXITCODE -ne 0) { Fail 'Tag push failed' }

# --- 13. GitHub release ---
# Publishing this release is also what fires .github/workflows/winget-release.yml, which
# submits to winget-pkgs via komac. Do NOT add a komac call here - it would double-submit.
# That workflow uses `komac update`, which only works once the package already exists in
# winget-pkgs; Killendar's first submission was microsoft/winget-pkgs#412769 (v1.0.0, by hand
# with `komac new`), so the workflow only works for releases after that merged.
Step "Creating GitHub release"
gh release create $Tag $exe $deb $rpm $tgz $appImage $apk $srcZip $sumsFiles --title "Killendar $Tag" --notes-file $notesFile --verify-tag
if ($LASTEXITCODE -ne 0) { Fail 'gh release create failed' }

Step "Publishing the Linux packages to packages.killertools.net"
# The shared Killer Tools package repository. The release is already public, so a failure here is
# reported with the retry command instead of failing the release.
$packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Publish-Release.ps1'
try { & $packageRepo -Repo Killendar -Tag $Tag -Deb $deb -Rpm $rpm }
catch {
    Write-Host "WARNING: packages.killertools.net was not updated: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Retry only this step with: & '$packageRepo' -Repo Killendar -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -ForegroundColor Yellow
}

Step "Refreshing thekiller.net software page"
gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site
if ($LASTEXITCODE -ne 0) {
    Write-Warning 'The release is published, but thekiller.net refresh could not be started. Run: gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site'
}

# --- 14. Chocolatey pack/push (opt-in) ---
# Runs AFTER the release is published so the package never points at a release that failed.
# Non-fatal: the GitHub release is already out, so a choco hiccup must not fail the run.
if ($Choco) {
    try {
        $chocoDir   = Join-Path $PSScriptRoot 'choco'
        $nuspec     = Join-Path $chocoDir 'Killendar.nuspec'
        if (-not (Test-Path $nuspec)) {
            Write-Warning 'Skipping Chocolatey - no choco\Killendar.nuspec yet (copy KillerScan''s choco folder as a template).'
        } else {
            Step "Packing Chocolatey package"
            $installPs1 = Join-Path $chocoDir 'tools\chocolateyInstall.ps1'
            $nuspecOrig  = Get-Content $nuspec -Raw
            $installOrig = Get-Content $installPs1 -Raw
            $nupkg = $null
            try {
                $nuspecOrig  -replace 'REPLACE_VERSION', $Version | Set-Content $nuspec -NoNewline
                $installOrig -replace 'REPLACE_HASH',    $exeHash | Set-Content $installPs1 -NoNewline

                Push-Location $chocoDir
                try {
                    choco pack Killendar.nuspec
                    if ($LASTEXITCODE -ne 0) { Write-Warning 'choco pack failed' } else {
                        $nupkg = Join-Path $chocoDir "Killendar.$Version.nupkg"
                        Write-Host "Packed: $nupkg" -ForegroundColor Green
                    }
                } finally { Pop-Location }
            } finally {
                # Always restore the templates so the placeholders survive in git.
                $nuspecOrig  | Set-Content $nuspec -NoNewline
                $installOrig | Set-Content $installPs1 -NoNewline
            }

            if ($nupkg -and $ChocoApiKey) {
                Step "Pushing to the Chocolatey community repo"
                choco push $nupkg --source https://push.chocolatey.org --api-key $ChocoApiKey
                if ($LASTEXITCODE -ne 0) { Write-Warning 'choco push failed - push it by hand.' }
                else { Write-Host 'Pushed OK' -ForegroundColor Green }
            } elseif ($nupkg) {
                Write-Host 'Skipping push - set CHOCO_API_KEY or pass -ChocoApiKey to push automatically.' -ForegroundColor Yellow
            }
        }
    } catch {
        # The release is already out, so this warns instead of skipping the Store step.
        Write-Warning "Chocolatey step failed: $($_.Exception.Message) Pack and push it by hand."
    }
}

Step "Submitting $Tag to the Microsoft Store"
# The GitHub release is already published, so a Store failure is reported with the exact retry
# command rather than failing the release.
try { & $storeScript @storeArgs }
catch {
    Write-Host "WARNING: The Microsoft Store submission did not finish: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Retry only the Store step with:" -ForegroundColor Yellow
    Write-Host "  & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -ForegroundColor Yellow
}

Step "Done"
Write-Host "Release $Tag published:"
gh release view $Tag --json url --jq '.url'
Write-Host ""
Write-Host "  winget: submitted by .github/workflows/winget-release.yml (needs the WINGET_TOKEN secret)" -ForegroundColor Yellow
Write-Host "  site  : killendar-landing/ is committed and current - drag it into Cloudflare Pages to deploy." -ForegroundColor Yellow
