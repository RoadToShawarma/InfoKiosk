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
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$launcher = Join-Path $PSScriptRoot 'Launcher/Launcher.cs'

foreach ($flavor in 'Legacy', 'Modern') {
    foreach ($architecture in 'x86', 'x64') {
        $release = Join-Path $output "$flavor-$architecture"
        $data = Join-Path $release 'Data'
        [IO.Directory]::CreateDirectory($data) | Out-Null

        # Migrate files from a previous flat publish before refreshing the payload.
        foreach ($item in Get-ChildItem -LiteralPath $release) {
            if ($item.Name -notmatch '^(InfoKiosk\.(dll|pdb|deps\.json|runtimeconfig\.json|exe\.config)|Microsoft\.Web\.WebView2\.(Core|WinForms|Wpf)\.(dll|xml)|WebView2Loader\.dll|runtimes|WebView2Runtime)$') {
                continue
            }
            $destination = Join-Path $data $item.Name
            if ($item.DirectoryName -eq $release -or ($item.PSIsContainer -and $item.Parent.FullName -eq $release)) {
                if (Test-Path -LiteralPath $destination) {
                    throw "Cannot migrate '$($item.FullName)': '$destination' already exists."
                }
                Move-Item -LiteralPath $item.FullName -Destination $destination -ErrorAction Stop
            }
        }
        $publish = @(
            'publish', $project, '-c', 'Release',
            "-p:KioskFlavor=$flavor", "-p:Platform=$architecture",
            '-o', $data
        )
        if ($flavor -eq 'Modern') {
            $publish += @('-r', "win-$architecture", '--self-contained', 'false')
        }

        & dotnet @publish
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed for $flavor-$architecture (exit $LASTEXITCODE)."
        }

        & $compiler /nologo /target:winexe "/platform:$architecture" /codepage:65001 /optimize+ "/win32icon:$PSScriptRoot/files/icon.ico" /r:System.Windows.Forms.dll "/out:$release/InfoKiosk.exe" $launcher
        if ($LASTEXITCODE -ne 0) {
            throw "Launcher build failed for $flavor-$architecture (exit $LASTEXITCODE)."
        }
        Compress-Archive -LiteralPath $release -DestinationPath "$release.zip" -Force
    }
}
