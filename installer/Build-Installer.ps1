[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$Compiler = 'iscc.exe'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts\installer'
$stage = Join-Path $output ([Guid]::NewGuid().ToString('N'))
$project = Join-Path $root 'source\OneNotePenWheel.csproj'
$definition = Join-Path $PSScriptRoot 'OneNotePenWheel.iss'

New-Item -ItemType Directory -Force -Path $output | Out-Null
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    dotnet publish $project -c Release -r win-x64 --self-contained true "-p:Version=$Version" -p:DebugType=None -o $stage
    if ($LASTEXITCODE -ne 0) { throw 'The Windows x64 publish failed.' }

    $runtimeConfig = Get-Content -Raw (Join-Path $stage 'OneNotePenWheel.runtimeconfig.json') | ConvertFrom-Json
    $assets = Get-Content -Raw (Join-Path $root 'source\obj\project.assets.json') | ConvertFrom-Json
    $noticeDir = New-Item -ItemType Directory -Path (Join-Path $stage 'licenses')
    foreach ($framework in $runtimeConfig.runtimeOptions.includedFrameworks) {
        $pack = "$($framework.name.ToLowerInvariant()).runtime.win-x64\$($framework.version)"
        $packDir = $assets.packageFolders.PSObject.Properties.Name |
            ForEach-Object { Join-Path $_ $pack } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Container } |
            Select-Object -First 1
        if (!$packDir) { throw "Runtime pack not found: $pack" }

        $notices = @(Get-ChildItem -LiteralPath $packDir -File |
            Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.TXT)?$' })
        if ($notices.Count -eq 0) { throw "Runtime notices not found: $pack" }
        foreach ($notice in $notices) {
            Copy-Item -LiteralPath $notice.FullName -Destination (
                Join-Path $noticeDir.FullName "$($framework.name)-$($notice.Name)")
        }
    }

    & $Compiler "/DAppVersion=$Version" "/DPayloadDir=$stage" /Qp $definition
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup could not compile the installer.' }
    Get-Item -LiteralPath (Join-Path $output "OneNotePenWheel-$Version-win-x64-setup.exe")
}
finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).ProviderPath
    $resolvedOutput = (Resolve-Path -LiteralPath $output).ProviderPath
    if ((Split-Path -Parent $resolvedStage) -eq $resolvedOutput) {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
