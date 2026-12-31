<#
.SYNOPSIS
Lowers the allowlist of every ratchet to today's numbers.

.DESCRIPTION
A ratchet records today's offenders with a number each (lines, copies, parameters) and fails when one grows or a new one
appears. When an offender shrinks, its entry can be lowered so the problem cannot come back. This script does that for
every ratchet at once: it runs each C# ratchet in tests/CrestApps.OrchardCore.Tests/Architecture and each JavaScript one
in tests/js/lint that reports drops, and has them write the lower numbers into their allowlists.

It only lowers a number or deletes an entry. An offender that grew, or a new one, is left alone: its ratchet still fails and
lists it with its number and the one allowed, and the script then ends with an error that says why. A renamed file is a new
offender: its old entry is deleted, and the new path fails until the entry is moved by hand. The lists of reviewed
exceptions without a number are decisions, not counts, and are never touched. Review the result with git diff and commit it.

What a drop does until then (fail, warn, or fail on main only) is the switch in tests/ratchets.json.

.PARAMETER Configuration
The build configuration of the test assembly. Defaults to Release, the configuration CI uses.

.PARAMETER NoBuild
Runs the test assembly that is already built. The ratchets read the source files as they are on disk, but compare them
with the allowlists the assembly was built with.

.EXAMPLE
./tests/lower-ratchets.ps1
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [switch] $NoBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$projectDirectory = Join-Path $PSScriptRoot 'CrestApps.OrchardCore.Tests'

if (-not $NoBuild) {
    dotnet build (Join-Path $projectDirectory 'CrestApps.OrchardCore.Tests.csproj') -c $Configuration

    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}

$assembly = Get-ChildItem -Path (Join-Path $projectDirectory "bin/$Configuration") -Filter 'CrestApps.OrchardCore.Tests.dll' -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Parent.Name -eq $Configuration } |
    Sort-Object LastWriteTimeUtc -Descending |
    Select-Object -First 1

if (-not $assembly) {
    Write-Error "The $Configuration test assembly was not found under $projectDirectory/bin. Run without -NoBuild."
}

# Every test class that reports drops is a ratchet, so a new one is lowered without being listed here.
$arguments = @($assembly.FullName, '-noLogo', '-noColor')

Get-ChildItem -Path (Join-Path $projectDirectory 'Architecture') -Filter '*Tests.cs' |
    Where-Object { Select-String -Path $_.FullName -Pattern 'Ratchet\.AssertNothingStale\(|RatchetDrops\.Report\(' -Quiet } |
    ForEach-Object { $arguments += '-class', "CrestApps.OrchardCore.Tests.Architecture.$($_.BaseName)" }

$lintTests = Get-ChildItem -Path (Join-Path $PSScriptRoot 'js/lint') -Filter '*.test.js' |
    Where-Object { Select-String -Path $_.FullName -Pattern 'dropsThatFail\(|exceptionsNotNeeded\(' -Quiet } |
    ForEach-Object { "tests/js/lint/$($_.Name)" }

$previous = $env:LOWER_RATCHETS, $env:UPDATE_INLINE_SCRIPT_BASELINE
$failed = $false

Push-Location $repositoryRoot

try {
    $env:LOWER_RATCHETS = '1'
    $env:UPDATE_INLINE_SCRIPT_BASELINE = '1'

    dotnet @arguments
    $failed = $LASTEXITCODE -ne 0

    npx vitest run @lintTests
    $failed = $failed -or $LASTEXITCODE -ne 0
}
finally {
    $env:LOWER_RATCHETS, $env:UPDATE_INLINE_SCRIPT_BASELINE = $previous
    Pop-Location
}

git -C $repositoryRoot --no-pager diff --stat -- tests

if ($failed) {
    Write-Error 'Left alone: the offenders the failed ratchets list above. They grew or are new, and this script never raises a number or adds an entry. A renamed file counts as new: if its problem only moved, move its entry to the new path by hand.'
}
