param(
    [Parameter(Mandatory = $true)]
    [string] $Tag
)

$pattern = '^v(?<version>(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$'
if ($Tag -cnotmatch $pattern) {
    throw "Invalid release tag '$Tag'. Expected vMAJOR.MINOR.PATCH.BUILD with an optional prerelease suffix."
}

$version = $Matches.version
foreach ($component in $version.Split('.')) {
    if ([System.Numerics.BigInteger]::Parse($component) -gt 65534) {
        throw "Invalid release tag '$Tag'. Each version component must be at most 65534."
    }
}

return [PSCustomObject]@{
    Version = $version
    Prerelease = $version.StartsWith('0.') -or $Tag.Contains('-')
}
