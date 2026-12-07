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

# Build archives separately from the runnable folders, which may contain kiosk settings.
$staging = Join-Path $output ('.publish-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($staging) | Out-Null
try {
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
            $package = Join-Path $staging "$flavor-$architecture"
            $payload = Join-Path $package 'Data'
            $publish = @(
                'publish', $project, '-c', 'Release',
                "-p:KioskFlavor=$flavor", "-p:Platform=$architecture",
                '-o', $payload
            )
            if ($flavor -eq 'Modern') {
                $publish += @('-r', "win-$architecture", '--self-contained', 'false')
            }

            & dotnet @publish
            if ($LASTEXITCODE -ne 0) {
                throw "dotnet publish failed for $flavor-$architecture (exit $LASTEXITCODE)."
            }

            & $compiler /nologo /target:winexe "/platform:$architecture" /codepage:65001 /optimize+ "/win32icon:$PSScriptRoot/files/icon.ico" /r:System.Windows.Forms.dll "/out:$package/InfoKiosk.exe" $launcher
            if ($LASTEXITCODE -ne 0) {
                throw "Launcher build failed for $flavor-$architecture (exit $LASTEXITCODE)."
            }
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $package
            foreach ($item in Get-ChildItem -LiteralPath $package) {
                Copy-Item -LiteralPath $item.FullName -Destination $release -Recurse -Force
            }
            $archive = "$package.zip"
            Compress-Archive -LiteralPath $package -DestinationPath $archive
            Move-Item -LiteralPath $archive -Destination "$release.zip" -Force
        }
    }
}
finally {
    if ((Split-Path -Parent $staging) -eq $output.TrimEnd('\', '/') -and
        (Split-Path -Leaf $staging) -match '^\.publish-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
