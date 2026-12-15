param(
    [Parameter(Mandatory=$true)] [string] $SourceZip
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$zip = (Resolve-Path -LiteralPath $SourceZip).Path
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
$expected = Get-Content -LiteralPath (Join-Path $root 'LocalAssets.sha256') | ForEach-Object {
    $parts = $_ -split '  ', 2
    [PSCustomObject]@{ Hash = $parts[0]; Target = $parts[1] }
}
try {
    foreach ($asset in $expected) {
        $target = $asset.Target
        $original = $target
        if ($target.StartsWith('StyleReferences/ChannelOne/')) {
            $original = $target.Replace('StyleReferences/ChannelOne/', 'StyleReferences/ChannelTwo/')
        } elseif ($target.StartsWith('StyleReferences/ChannelTwo/')) {
            $original = $target.Replace('StyleReferences/ChannelTwo/', 'StyleReferences/')
        }
        $entry = $archive.GetEntry('Wallflower/' + $original)
        if ($null -eq $entry) { throw "Missing asset: $original" }
        $dest = Join-Path $root ($target.Replace('/', '\'))
        $parent = Split-Path -Parent $dest
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
        if (Test-Path -LiteralPath $dest) {
            if ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $asset.Hash) {
                throw "Existing file differs: $dest. Use a fresh copy of the review folder."
            }
            continue
        }
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $false)
        if ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $asset.Hash) {
            Remove-Item -LiteralPath $dest
            throw "Asset checksum mismatch: $target"
        }
    }
    Write-Host 'Local assets restored and verified. You can now build Wallflower.'
} finally {
    $archive.Dispose()
}
