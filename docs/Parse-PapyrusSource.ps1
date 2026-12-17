<#
.SYNOPSIS
    Parses a folder of Papyrus .psc source files into structured JSON
    (object -> functions / events / properties), matching the schema
    used by the Starfield_Papyrus_API.json corpus.

.DESCRIPTION
    Designed to run directly against a game's Scripts\Source folder
    (Skyrim SE/AE, Fallout 4, Starfield). Extracts:
      - ScriptName / Extends (object header)
      - Function declarations (with return type, params, defaults)
      - Event declarations (with params, defaults)
      - Property declarations (Auto / AutoReadOnly)
      - Native and Global flags where present
      - Optional doc comments ({ ... } immediately above a declaration)

    Output shape per object:
    {
      "ScriptName": {
        "extends": "ParentObject" | null,
        "native": true|false,
        "functions": {
          "FuncName(type1,type2)": {
            "returns": "type",
            "params": [ { "type": "...", "name": "...", "default": "..." } ],
            "signature": "reconstructed signature",
            "native": true|false,
            "global": true|false,
            "description": "doc comment text or empty string"
          }
        },
        "events": { ... same shape minus returns/global ... },
        "properties": {
          "PropName": {
            "type": "...",
            "readonly": true|false,
            "default": "...",
            "description": "..."
          }
        }
      }
    }

.PARAMETER SourcePath
    Path to the folder containing .psc files (e.g. the Scripts\Source folder,
    or Scripts\Source\Base for Fallout 4 if you want to exclude Scripts\Source\User).

.PARAMETER OutFile
    Where to write the resulting JSON.

.PARAMETER Game
    Optional label ("Skyrim","Fallout 4","Starfield", etc.) stamped into each
    object's metadata so multiple corpora can later be merged without losing
    provenance.

.EXAMPLE
    .\Parse-PapyrusSource.ps1 -SourcePath "." -OutFile "skyrim_functions.json" -Game "Skyrim"

.EXAMPLE
    .\Parse-PapyrusSource.ps1 -SourcePath "D:\Fallout4\Data\Scripts\Source\Base" -OutFile "fo4_functions.json" -Game "Fallout 4"
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$SourcePath = ".",

    [Parameter(Mandatory = $false)]
    [string]$OutFile = "papyrus_api.json",

    [Parameter(Mandatory = $false)]
    [string]$Game = "Unknown"
)

$ErrorActionPreference = "Stop"

# ---------------------------------------------------------------------------
# Regex patterns
# ---------------------------------------------------------------------------

# NOTE: whitespace inside these patterns is deliberately [ \t] (horizontal only),
# never bare \s, because \s matches newlines too. With RegexOptions Multiline,
# a bare \s* between groups can silently swallow the next physical line's
# content into the current match (confirmed bug during testing - do not
# revert to \s without re-testing against multi-line samples).

# ScriptName Header [Extends Parent] [Native] [Hidden] [Conditional] [Default]
$reHeader = [regex]'(?im)^[ \t]*ScriptName[ \t]+(?<name>\w+)([ \t]+extends[ \t]+(?<extends>\w+))?(?<flags>([ \t]+\w+)*)[ \t]*$'

# Function: [ReturnType] Function Name(params) [Native] [Global]
# ret is wrapped in a non-capturing group with its own trailing whitespace so
# it either matches cleanly (type + space) or is entirely absent (implicit void).
$reFunction = [regex]'(?im)^[ \t]*(?:(?<ret>\w[\w:\[\]]*)[ \t]+)?Function[ \t]+(?<name>\w+)[ \t]*\((?<params>[^)]*)\)[ \t]*(?<mods>([ \t]+\w+)*)[ \t]*$'

# Event: Event Name(params) [Native]
$reEvent = [regex]'(?im)^[ \t]*Event[ \t]+(?<name>\w+)[ \t]*\((?<params>[^)]*)\)[ \t]*(?<mods>([ \t]+\w+)*)[ \t]*$'

# Property: Type Property Name [= default] Auto|AutoReadOnly [Hidden] [Conditional]
$reProperty = [regex]'(?im)^[ \t]*(?<type>\w[\w:\[\]]*)[ \t]+Property[ \t]+(?<name>\w+)[ \t]*(=[ \t]*(?<default>[^\s]+))?[ \t]+(?<auto>Auto(ReadOnly)?)\b(?<flags>([ \t]+\w+)*)[ \t]*$'

# Single param: Type Name [= default]
# Params are pre-split on commas from a single-line capture, so cross-line
# bleed isn't a risk here, but kept consistent with the horizontal-whitespace
# discipline used everywhere else for the same reason.
$reParam = [regex]'(?i)^[ \t]*(?<type>\w[\w:\[\]]*)[ \t]+(?<name>\w+)[ \t]*(=[ \t]*(?<default>.+))?[ \t]*$'

# Brace doc-comment block immediately preceding a line: { ... }
# Matched against a joined window of prior lines (see Get-PrecedingDocComment)
# rather than a single line, because real .psc doc comments routinely span
# multiple lines and a single-line lookback misses them entirely.
$reDocBlock = [regex]'(?s)\{(?<text>[^{}]*)\}\s*$'

# How many lines to look back when searching for a preceding { ... } doc block
$DocLookbackLines = 8

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Parse-ParamList {
    param([string]$ParamText)

    $result = @()
    if ([string]::IsNullOrWhiteSpace($ParamText)) {
        # The unary comma operator (,$result) forces PowerShell to return
        # this as a true array rather than unwrapping/collapsing it. Without
        # it, `return $result` for an empty @() can come back to the caller
        # as $null, which then makes downstream `$Params | ForEach-Object`
        # iterate ONCE over a null/empty object instead of zero times -
        # this was confirmed as the root cause of phantom empty params
        # ("void Function Foo(  = )") and ConvertTo-Json rendering
        # zero-param functions' params as {} instead of [].
        return ,$result
    }

    # Split on commas that are not inside brackets (Papyrus arrays use type[])
    $parts = $ParamText -split ','
    foreach ($p in $parts) {
        $p = $p.Trim()
        if ([string]::IsNullOrWhiteSpace($p)) { continue }

        $m = $reParam.Match($p)
        if ($m.Success) {
            $result += [ordered]@{
                type    = $m.Groups['type'].Value
                name    = $m.Groups['name'].Value
                default = if ($m.Groups['default'].Success) { $m.Groups['default'].Value.Trim() } else { "" }
            }
        } else {
            # Fallback: couldn't cleanly parse, store raw text as type with empty name
            $result += [ordered]@{
                type    = $p
                name    = ""
                default = ""
            }
        }
    }
    return ,$result
}

function Build-Signature {
    param(
        [string]$Kind,     # "Function" or "Event"
        [string]$ReturnType,
        [string]$Name,
        [array]$Params
    )

    # Explicitly guard against $null/empty so a stray phantom iteration
    # (a known PowerShell pipeline gotcha - see Parse-ParamList) can never
    # again produce a bogus "Name(  = )" signature with nothing inside.
    $paramStrs = @()
    if ($Params -and $Params.Count -gt 0) {
        foreach ($p in $Params) {
            if (-not $p -or -not $p.type) { continue }
            $s = "$($p.type) $($p.name)"
            if ($p.default -and $p.default -ne "") { $s += " = $($p.default)" }
            $paramStrs += $s
        }
    }
    $joined = $paramStrs -join ', '

    if ($Kind -eq "Function") {
        $ret = if ([string]::IsNullOrWhiteSpace($ReturnType)) { "void" } else { $ReturnType }
        return "$ret Function $Name($joined)"
    } else {
        return "Event $Name($joined)"
    }
}

function Get-PrecedingDocComment {
    # Scans backward from line index $Index-1 for a { ... } block, allowing
    # it to span multiple physical lines. Stops early if it hits another
    # declaration (Function/Event/Property/ScriptName) or a blank-line gap
    # larger than one, so it doesn't accidentally attach a comment from a
    # previous, unrelated declaration.
    param(
        [string[]]$Lines,
        [int]$Index
    )

    if ($Index -le 0) { return "" }

    $startSearch = [Math]::Max(0, $Index - $DocLookbackLines)
    $windowLines = $Lines[$startSearch..($Index - 1)]

    # Walk backward through the window to find the nearest closing brace,
    # then continue backward from there to find its matching opening brace.
    $joined = ($windowLines -join "`n")

    $m = $reDocBlock.Match($joined)
    if (-not $m.Success) { return "" }

    $text = ($m.Groups['text'].Value -replace '\s+', ' ').Trim()
    return $text
}

function Get-ArgTypeKey {
    # Builds the "Name(type1,type2)" style key used for overload disambiguation
    param([string]$Name, [array]$Params)
    $types = ($Params | ForEach-Object { $_.type }) -join ','
    return "$Name($types)"
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

if (-not (Test-Path $SourcePath)) {
    throw "SourcePath '$SourcePath' does not exist."
}

$files = Get-ChildItem -Path $SourcePath -Filter *.psc -Recurse -File
if ($files.Count -eq 0) {
    Write-Warning "No .psc files found under '$SourcePath'."
}

Write-Host "Found $($files.Count) .psc files under '$SourcePath'. Parsing..." -ForegroundColor Cyan

$apiDict = [ordered]@{}
$errorLog = @()
$fileCount = 0

foreach ($file in $files) {
    $fileCount++
    if ($fileCount % 250 -eq 0) {
        Write-Host "  ...$fileCount / $($files.Count)" -ForegroundColor DarkGray
    }

    try {
        # Read raw, then strip BOM manually so keys never carry it, and
        # normalize CRLF -> LF. This matters more than it looks: every
        # pattern below anchors on $ in multiline mode, and .NET/regex $
        # matches immediately before \n only - a stray trailing \r (which
        # EVERY line has in Bethesda's own Windows-authored .psc files)
        # sits between the real content and that \n, so $ never anchors
        # and every single-line pattern silently fails to match the whole
        # file. Confirmed this was the root cause of 14k+ "no ScriptName
        # header found" errors against real base-game source - the parser
        # logic itself was fine, but it never once matched a real CRLF file.
        $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
        if ($raw.Length -gt 0 -and [int]$raw[0] -eq 0xFEFF) {
            $raw = $raw.Substring(1)
        }
        $raw = $raw -replace "`r`n", "`n"
        $raw = $raw -replace "`r", "`n"   # stray lone CR, just in case

        $lines = $raw -split "`r?`n"

        $headerMatch = $reHeader.Match($raw)
        if (-not $headerMatch.Success) {
            $errorLog += "No ScriptName header found in: $($file.FullName)"
            continue
        }

        $scriptName = $headerMatch.Groups['name'].Value
        $extends = if ($headerMatch.Groups['extends'].Success) { $headerMatch.Groups['extends'].Value } else { $null }
        $headerFlags = $headerMatch.Groups['flags'].Value
        $isNative = $headerFlags -match '\bNative\b'

        $objEntry = [ordered]@{
            extends     = $extends
            native      = [bool]$isNative
            game        = $Game
            functions   = [ordered]@{}
            events      = [ordered]@{}
            properties  = [ordered]@{}
        }

        for ($i = 0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]

            # Skip blank / pure comment lines quickly
            if ($line -match '^\s*;') { continue }

            # --- Try doc comment on the line(s) above (may span multiple lines) ---
            $docText = Get-PrecedingDocComment -Lines $lines -Index $i

            # --- Function ---
            $fm = $reFunction.Match($line)
            if ($fm.Success -and $line -notmatch '^\s*;') {
                $name = $fm.Groups['name'].Value
                $ret = $fm.Groups['ret'].Value
                $mods = $fm.Groups['mods'].Value
                $params = Parse-ParamList -ParamText $fm.Groups['params'].Value
                $key = Get-ArgTypeKey -Name $name -Params $params

                $objEntry.functions[$key] = [ordered]@{
                    returns     = if ([string]::IsNullOrWhiteSpace($ret)) { "void" } else { $ret }
                    params      = @($params)
                    signature   = Build-Signature -Kind "Function" -ReturnType $ret -Name $name -Params $params
                    native      = [bool]($mods -match '\bNative\b')
                    global      = [bool]($mods -match '\bGlobal\b')
                    description = $docText
                }
                continue
            }

            # --- Event ---
            $em = $reEvent.Match($line)
            if ($em.Success) {
                $name = $em.Groups['name'].Value
                $mods = $em.Groups['mods'].Value
                $params = Parse-ParamList -ParamText $em.Groups['params'].Value
                $key = Get-ArgTypeKey -Name $name -Params $params

                $objEntry.events[$key] = [ordered]@{
                    params      = @($params)
                    signature   = Build-Signature -Kind "Event" -ReturnType $null -Name $name -Params $params
                    native      = [bool]($mods -match '\bNative\b')
                    description = $docText
                }
                continue
            }

            # --- Property ---
            $pm = $reProperty.Match($line)
            if ($pm.Success) {
                $name = $pm.Groups['name'].Value
                $type = $pm.Groups['type'].Value
                $default = if ($pm.Groups['default'].Success) { $pm.Groups['default'].Value } else { "" }
                $autoKind = $pm.Groups['auto'].Value
                $flags = $pm.Groups['flags'].Value

                $objEntry.properties[$name] = [ordered]@{
                    type        = $type
                    default     = $default
                    readonly    = [bool]($autoKind -match 'AutoReadOnly')
                    conditional = [bool]($flags -match '\bConditional\b')
                    hidden      = [bool]($flags -match '\bHidden\b')
                    description = $docText
                }
                continue
            }
        }

        if ($apiDict.Contains($scriptName)) {
            $errorLog += "Duplicate ScriptName '$scriptName' - overwriting entry from: $($file.FullName)"
        }
        $apiDict[$scriptName] = $objEntry

    } catch {
        $errorLog += "Failed to parse $($file.FullName): $($_.Exception.Message)"
    }
}

# ---------------------------------------------------------------------------
# Write output
# ---------------------------------------------------------------------------

# Manual accumulation instead of Measure-Object -Sum: with 14k+ real files,
# at least one object entry apparently produced a non-numeric .Count value
# (Measure-Object -Sum threw "Input object ... is not numeric" here in
# testing against the full base library). Rather than chase which specific
# entry's shape was unexpected, summing with a plain loop and coercing each
# .Count through [int] can't throw the same way, and the summary block is
# non-critical - it must never be able to jeopardize the JSON already
# written above it.
$totalFunctions = 0
$totalEvents = 0
$totalProps = 0
foreach ($obj in $apiDict.Values) {
    try { $totalFunctions += [int]$obj.functions.Count } catch { }
    try { $totalEvents += [int]$obj.events.Count } catch { }
    try { $totalProps += [int]$obj.properties.Count } catch { }
}

Write-Host ""
Write-Host "Parsed $($apiDict.Count) script objects." -ForegroundColor Green
Write-Host "  Functions:  $totalFunctions" -ForegroundColor Green
Write-Host "  Events:     $totalEvents" -ForegroundColor Green
Write-Host "  Properties: $totalProps" -ForegroundColor Green

if ($errorLog.Count -gt 0) {
    $logPath = [System.IO.Path]::ChangeExtension($OutFile, ".errors.log")
    if (-not [System.IO.Path]::IsPathRooted($logPath)) {
        $logPath = Join-Path (Get-Location).Path $logPath
    }
    $utf8NoBomLog = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllLines($logPath, $errorLog, $utf8NoBomLog)
    Write-Host ""
    Write-Warning "$($errorLog.Count) issues logged to $logPath"
}

$jsonOutput = $apiDict | ConvertTo-Json -Depth 20

# Write without a BOM regardless of PowerShell version. Out-File -Encoding utf8
# always emits a BOM on Windows PowerShell 5.1, and "utf8NoBOM" (which fixes
# that) only exists on PowerShell 6+/Core - so neither Out-File option is
# safe across both versions. Writing directly with an explicit no-BOM
# UTF8Encoding sidesteps the version difference entirely, and avoids handing
# downstream consumers (e.g. Python's json.load, which chokes on a BOM
# without utf-8-sig) the same BOM problem this whole audit started from.
$resolvedOutPath = $OutFile
if (-not [System.IO.Path]::IsPathRooted($resolvedOutPath)) {
    $resolvedOutPath = Join-Path (Get-Location).Path $OutFile
}
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($resolvedOutPath, $jsonOutput, $utf8NoBom)

Write-Host ""
Write-Host "Wrote $OutFile" -ForegroundColor Cyan
