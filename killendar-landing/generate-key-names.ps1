# Writes key-names.js: what stands on the keys of the website's keyboard map, in every language. The words are the app's own, from
# the tables KsAll and KsShort in Shell\ShortcutsOverlay.cs and from Strings\*.xaml. -Check only says whether the file is current.
param(
    [string]$Output = (Join-Path $PSScriptRoot 'key-names.js'),
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$app = Split-Path $PSScriptRoot -Parent
$source = [IO.File]::ReadAllText((Join-Path $app 'Shell\ShortcutsOverlay.cs'))
function Get-Table([string]$name, [string]$open, [string]$close) {
    $body = [regex]::Match($source, "$name\s*=[^\[{]*\$open(?<body>[\s\S]*?)\n\s*\$close;").Groups['body'].Value
    if (!$body) { throw "Table not found: $name" }
    return $body
}

$short = @{}
foreach ($match in [regex]::Matches((Get-Table 'KsShort' '{' '}'), '\["(?<label>[^"]+)"\]\s*=\s*"(?<name>[^"]+)"')) {
    if (!$short.ContainsKey($match.Groups['label'].Value)) { $short[$match.Groups['label'].Value] = $match.Groups['name'].Value }
}

# Each layer's keys, with the strings that name what they do. A key can do two things.
$keys = [ordered]@{ base = [ordered]@{}; ctrl = [ordered]@{}; shift = [ordered]@{}; alt = [ordered]@{}; ctrlshift = [ordered]@{}; altshift = [ordered]@{} }
$used = [ordered]@{}
$binding = 'new\((?:"(?<keys>[^"]+)"|RailSizes\.Keys),\s*"(?<label>\w+)",\s*KsCat\.\w+,\s*(?<ctrl>true|false)(?<caps>(?:,\s*"[^"]+")*)\)'
foreach ($match in [regex]::Matches((Get-Table 'KsAll' '[' ']'), $binding)) {
    $text = if ($match.Groups['keys'].Success) { $match.Groups['keys'].Value } else { 'Alt+Shift+' }
    $layer = if ($text.StartsWith('Ctrl+Shift+')) { 'ctrlshift' } elseif ($text.StartsWith('Alt+Shift+')) { 'altshift' } elseif ($text.StartsWith('Shift+')) { 'shift' } elseif ($text.StartsWith('Alt+')) { 'alt' }
        elseif ($match.Groups['ctrl'].Value -eq 'true') { 'ctrl' } else { 'base' }
    $label = $match.Groups['label'].Value
    foreach ($cap in [regex]::Matches($match.Groups['caps'].Value, '"([^"]+)"')) {
        $id = $cap.Groups[1].Value
        $name = if ($short.ContainsKey("$label $id")) { $short["$label $id"] } elseif ($short.ContainsKey($label)) { $short[$label] } else { $label }
        if (@($keys[$layer][$id]) -notcontains $name) { $keys[$layer][$id] = @(@($keys[$layer][$id]) + $name | Where-Object { $_ }) }
        $used[$name] = [ordered]@{}
    }
}

$files = @(Get-ChildItem -LiteralPath (Join-Path $app 'Strings') -Filter *.xaml | Sort-Object Name)
foreach ($file in $files) {
    $locale = $file.BaseName
    $language = if ($locale -eq 'zh-TW') { 'zh-Hant' } elseif ($locale -eq 'zh-CN') { 'zh-Hans' } else { $locale.Split('-')[0] }
    $culture = [Globalization.CultureInfo]::GetCultureInfo($locale)
    [xml]$resources = [IO.File]::ReadAllText($file.FullName)
    $strings = @{}
    foreach ($node in $resources.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne 'Element') { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $strings[$key] = $node.InnerText }
    }
    foreach ($name in $used.Keys) {
        if (!$strings.ContainsKey($name)) { throw "Missing in ${locale}: $name" }
        # As in the app (KsKeyWords): some names are headings in capitals or words from the middle of a line.
        $words = $strings[$name].TrimEnd('.', [char]0x2026, ' ')
        $letters = -join ($words.ToCharArray() | Where-Object { [char]::IsLetter($_) })
        if ($letters.Length -gt 1 -and -not ($letters.ToCharArray() | Where-Object { -not [char]::IsUpper($_) })) { $words = $words.ToLower($culture) }
        if ($words) { $words = $words.Substring(0, 1).ToUpper($culture) + $words.Substring(1) }
        $used[$name][$language] = $words
    }
}

$count = ($keys.Values | ForEach-Object { $_.Count } | Measure-Object -Sum).Sum
if ($count -lt 40 -or $files.Count -lt 30) { throw "Only $count keys in $($files.Count) languages" }
$content = "/* Made by generate-key-names.ps1 from the app's shortcut table and Strings. */`nwindow.KEY_NAMES=" + ([ordered]@{ keys = $keys; names = $used } | ConvertTo-Json -Depth 6 -Compress) + ";`n"
if ($Check) {
    if (!(Test-Path -LiteralPath $Output) -or [IO.File]::ReadAllText($Output).Replace("`r", '') -cne $content) { throw 'The key names are stale. Run generate-key-names.ps1' }
    Write-Host "The key names are current ($count keys, $($files.Count) languages)"
} else {
    [IO.File]::WriteAllText($Output, $content, [Text.UTF8Encoding]::new($false))
    Write-Host "Wrote $count keys in $($files.Count) languages"
}
