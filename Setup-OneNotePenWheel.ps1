[CmdletBinding()]
param(
    [switch]$Watch,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$appPath = Join-Path $PSScriptRoot 'app\OneNotePenWheel.exe'
$startup = [Environment]::GetFolderPath('Startup')
$programs = [Environment]::GetFolderPath('Programs')
$startupLink = Join-Path $startup 'OneNote Pen Wheel Watcher.lnk'
$searchLink = Join-Path $programs 'OneNote Pen Wheel.lnk'

if ($Watch) {
    $created = $false
    $mutex = [Threading.Mutex]::new($true, 'Local\OneNotePenWheel.StartupWatcher', [ref]$created)
    try {
        if (!$created) { return }
        $sessionId = (Get-Process -Id $PID).SessionId
        $oneNoteWasOpen = $false
        while (Test-Path -LiteralPath $startupLink) {
            $oneNoteOpen = [bool](Get-Process -Name ONENOTE -ErrorAction SilentlyContinue |
                Where-Object SessionId -eq $sessionId | Select-Object -First 1)
            if ($oneNoteOpen -and !$oneNoteWasOpen) {
                $wheelRunning = Get-Process -Name OneNotePenWheel -ErrorAction SilentlyContinue |
                    Where-Object SessionId -eq $sessionId | Select-Object -First 1
                if (!$wheelRunning -and (Test-Path -LiteralPath $appPath)) {
                    Start-Process -FilePath $appPath -WorkingDirectory (Split-Path -Parent $appPath)
                }
            }
            $oneNoteWasOpen = $oneNoteOpen
            Start-Sleep -Seconds 2
        }
    }
    finally {
        if ($created) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
    return
}

if ($Uninstall) {
    foreach ($link in $startupLink, $searchLink) {
        if (Test-Path -LiteralPath $link) { Remove-Item -LiteralPath $link }
    }
    Write-Output 'Removed the OneNote Pen Wheel Start and startup shortcuts.'
    return
}

if (!(Test-Path -LiteralPath $appPath -PathType Leaf)) { throw "Build missing: $appPath" }

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($searchLink)
$shortcut.TargetPath = $appPath
$shortcut.WorkingDirectory = Split-Path -Parent $appPath
$shortcut.IconLocation = "$appPath,0"
$shortcut.Save()

$powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
$watchArguments = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy RemoteSigned -File "{0}" -Watch' -f $PSCommandPath
$shortcut = $shell.CreateShortcut($startupLink)
$shortcut.TargetPath = $powershell
$shortcut.Arguments = $watchArguments
$shortcut.WorkingDirectory = $PSScriptRoot
$shortcut.Save()
Start-Process -FilePath $powershell -ArgumentList $watchArguments -WindowStyle Hidden
Write-Output 'Installed. Search Start for OneNote Pen Wheel, or open desktop OneNote.'
