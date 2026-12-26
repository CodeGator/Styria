# Installs a downloaded update. A running program cannot be replaced, so Styria starts this script and
# closes: it waits for Styria to end, checks the installer is still the file that was checked, runs it
# with only its progress bar, and starts Styria again, telling it how it went.
param([Parameter(Mandatory)][string] $Job)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$folder = Split-Path -Parent $Job
$work = Get-Content -Raw -LiteralPath $Job | ConvertFrom-Json
$log = Join-Path $folder 'install.log'
$reportFile = Join-Path $folder 'report.json'

function Finish([string] $outcome, [string] $why) {
    $report = [ordered]@{ Version = $work.Version; Outcome = $outcome; Why = $why; Log = $log; Session = $work.Session }
    [IO.File]::WriteAllText($reportFile, ($report | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
    if (Test-Path -LiteralPath $work.App) {
        Start-Process -FilePath $work.App -ArgumentList '--after-update', ('"{0}"' -f $reportFile)
    }
}

try {
    # An app that does not close is left alone: nothing is installed.
    $running = Get-Process -Id $work.Pid -ErrorAction SilentlyContinue
    if ($running -and -not $running.WaitForExit(120000)) { return }

    $name = [IO.Path]::GetFileNameWithoutExtension($work.App)
    if (@(Get-Process -Name $name -ErrorAction SilentlyContinue).Count -gt 0) {
        Finish 'Failed' 'Another copy of Styria was running.'
        return
    }

    # Held until the installer has finished with it, so that no one can change it after it is checked.
    $held = [IO.File]::Open($work.Installer, 'Open', 'Read', 'Read')
    try {
        $sum = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($held)).Replace('-', '').ToLowerInvariant()
        if ($sum -ne $work.Sha256) {
            Finish 'Failed' 'The installer was changed after it was checked.'
            return
        }

        $msiexec = Join-Path $env:SystemRoot 'System32\msiexec.exe'
        $install = Start-Process -FilePath $msiexec -Wait -PassThru -ArgumentList @(
            '/i', ('"{0}"' -f $work.Installer), '/passive', '/norestart', '/l*v', ('"{0}"' -f $log))
        switch ($install.ExitCode) {
            0 { Finish 'Installed' '' }
            3010 { Finish 'RestartNeeded' '' }
            1602 { Finish 'Cancelled' '' }
            1618 { Finish 'Failed' 'Windows is installing something else. Try again when it has finished.' }
            default {
                Finish 'Failed' ('The installer stopped with error {0}. This also happens when the administrator''s permission is not given.' -f $install.ExitCode)
            }
        }
    }
    finally {
        $held.Dispose()
    }
}
catch {
    Finish 'Failed' ('The installer could not be run: {0}' -f $_.Exception.Message)
}
