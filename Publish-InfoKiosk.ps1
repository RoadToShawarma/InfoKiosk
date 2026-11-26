[CmdletBinding()]
param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'InfoKiosk/InfoKiosk.csproj'
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $PSScriptRoot 'artifacts'
}
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)

foreach ($flavor in 'Legacy', 'Modern') {
    foreach ($architecture in 'x86', 'x64') {
        $publish = @(
            'publish', $project, '-c', 'Release',
            "-p:KioskFlavor=$flavor", "-p:Platform=$architecture",
            '-o', (Join-Path $output "$flavor-$architecture")
        )
        if ($flavor -eq 'Modern') {
            $publish += @('-r', "win-$architecture", '--self-contained', 'false')
        }

        & dotnet @publish
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed for $flavor-$architecture (exit $LASTEXITCODE)."
        }
    }
}
