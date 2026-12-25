# Regenerates MANIFEST.sha256 for the PSA golden fixtures. Run only after a maintainer reviewed the fixture change.
# The hash is SHA-256 of each .json file with CRLF normalized to LF, the same as PsaGoldenFixtureManifestTests.
$root = $PSScriptRoot
$lines = Get-ChildItem $root -Recurse -File -Filter *.json | Sort-Object { [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/') } -Culture ([Globalization.CultureInfo]::InvariantCulture) | ForEach-Object {
    $bytes = [IO.File]::ReadAllBytes($_.FullName)
    $normalized = New-Object System.Collections.Generic.List[byte]
    for ($i = 0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -eq 13 -and ($i + 1) -lt $bytes.Length -and $bytes[$i + 1] -eq 10) { continue }
        $normalized.Add($bytes[$i])
    }
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($normalized.ToArray())).ToLowerInvariant()
    "{0}  {1}" -f $hash, [IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/')
}
$header = '# SHA-256 (CRLF normalized to LF) of every PSA golden fixture. Regenerate with Update-Manifest.ps1 after review.'
[IO.File]::WriteAllText((Join-Path $root 'MANIFEST.sha256'), (@($header) + $lines -join "`n") + "`n")
