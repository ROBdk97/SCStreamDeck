$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot '..\..\.github\scripts\release-version.ps1'

$valid = @(
    @{ Tag = 'v2.0.0.0'; Version = '2.0.0.0'; Prerelease = $false }
    @{ Tag = 'v2.0.0.0-rc.1'; Version = '2.0.0.0'; Prerelease = $true }
    @{ Tag = 'v1.2.3.4-beta-test.2'; Version = '1.2.3.4'; Prerelease = $true }
    @{ Tag = 'v0.9.0.0'; Version = '0.9.0.0'; Prerelease = $true }
    @{ Tag = 'v65534.0.0.0'; Version = '65534.0.0.0'; Prerelease = $false }
)
foreach ($case in $valid) {
    $actual = & $script -Tag $case.Tag
    if ($actual.Version -cne $case.Version -or $actual.Prerelease -ne $case.Prerelease) {
        throw "Unexpected version or prerelease flag for '$($case.Tag)'."
    }
}

foreach ($tag in @('2.0.0.0', 'V2.0.0.0', 'v2.0.0', 'v2.0.0.0-', 'v2.0.0.0-rc..1', 'v02.0.0.0', 'v65535.0.0.0')) {
    $rejected = $false
    try {
        & $script -Tag $tag | Out-Null
    }
    catch {
        $rejected = $true
    }
    if (-not $rejected) {
        throw "Expected '$tag' to be rejected."
    }
}

Write-Host 'Release tag version checks passed.'
