<#
.SYNOPSIS
    Installs Imp Lab for the current user (no administrator rights needed).

.DESCRIPTION
    - Copies the published AmirLap folder to %LOCALAPPDATA%\Programs\AmirLap
      (a running copy is asked to quit first; an update keeps your settings).
    - Adds a Start Menu shortcut and an entry in Settings > Apps > Installed apps.
    - Replaces File Toolbox (this app before it became a tool inside Imp Lab) if it is installed:
      its program folder, Start Menu shortcut and Installed apps entry are removed. Its settings,
      history and recipes stay where they are; Imp Lab copies them over the first time it starts.
    - If the Explorer menu, "Send to" or start-with-Windows were switched on for another copy
      (File Toolbox included), they are pointed at the installed Imp Lab.
    Nothing is switched on that was not on before: integrations are opt-in in Imp Lab's settings.

    Run from Explorer ("Run with PowerShell"), it shows each step as it goes, starts Imp Lab when
    it is done (which then says it is installed, where it lives and what to try), and closes after a
    short countdown. If something goes wrong, the window stays open with the reason. Before this,
    the window flashed and closed with nothing else on screen, and people ran it again and again.

.EXAMPLE
    Right-click install.ps1 > Run with PowerShell
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File install.ps1 -Quiet -Launch
    (for scripts: plain output, no countdown, no welcome window)
#>
[CmdletBinding()]
param(
    # Folder holding AmirLap.exe (the published app). Default: the AmirLap folder next to this script.
    [string]$Source,
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\AmirLap'),
    # With -Quiet: start Imp Lab when done. (Without -Quiet it is always started, with its welcome.)
    [switch]$Launch,
    # For scripts and tests: plain output, errors thrown, no countdown, no welcome window.
    [switch]$Quiet,
    # Set by "Install Imp Lab.cmd": that window waits for a key when something goes wrong, so this one need not.
    [switch]$Launcher,
    # The following exist so the installer can be tested without touching the real Start Menu and registry.
    [string]$StartMenuDir = [Environment]::GetFolderPath('Programs'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AmirLap',
    [string]$ClassesRoot = 'HKCU:\Software\Classes',
    [string]$RunKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$SendToDir = [Environment]::GetFolderPath('SendTo'),
    # Where File Toolbox was installed before the rename (replaced when found).
    [string]$LegacyInstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\FileToolbox'),
    [string]$LegacyUninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\FileToolbox'
)

$ErrorActionPreference = 'Stop'
$friendly = -not $Quiet

# Everything the window shows is also saved here, so a person who could not install can send it.
$installLog = Join-Path $env:TEMP 'AmirLap-install-log.txt'
if ($friendly) { try { Start-Transcript -Path $installLog -Force | Out-Null } catch { } }
function Stop-Log { if ($friendly) { try { Stop-Transcript | Out-Null } catch { } } }

# ---- what the person running it sees -------------------------------------------------------------
# (ASCII only: Windows PowerShell 5.1 reads a script without a byte-order mark as the local code page.)

function Say([string]$text, [string]$color = '') {
    if ($friendly -and $color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
}

# A numbered step: "  [2/4] Copying the app ...    done" on one line when friendly.
$script:stepCount = 4
$script:stepNumber = 0
function Step([string]$text) {
    $script:stepNumber++
    if ($friendly) { Write-Host ("  [{0}/{1}] {2} " -f $script:stepNumber, $script:stepCount, $text).PadRight(52) -NoNewline }
    else { Write-Host "$text ..." }
}
function Done([string]$note = 'done') {
    if ($friendly) { Write-Host $note -ForegroundColor Green }
}

function Wait-ThenClose([int]$seconds) {
    try {
        for ($left = $seconds; $left -gt 0; $left--) {
            Write-Host ("`r  This window closes in {0} s (press any key to close it now). " -f $left) -NoNewline -ForegroundColor DarkGray
            for ($i = 0; $i -lt 10; $i++) {
                if ([Console]::KeyAvailable) { [void][Console]::ReadKey($true); Write-Host ''; return }
                Start-Sleep -Milliseconds 100
            }
        }
        Write-Host ''
    }
    catch {
        Start-Sleep -Seconds 3 # no console to read keys from (an editor's terminal): just a moment to read
    }
}

function Stop-Running([string]$processName, [string]$label) {
    $running = @(Get-Process $processName -ErrorAction SilentlyContinue)
    if ($running.Count -eq 0) { return $false }
    if (-not $friendly) { Write-Host "Asking the running $label to quit..." }
    $path = $running[0].Path
    if ($path) { Start-Process -FilePath $path -ArgumentList '--quit' -Wait }
    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Process $processName -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
    if (Get-Process $processName -ErrorAction SilentlyContinue) {
        throw "$label is still running. Quit it from its notification-area icon (right-click it, then Quit), then run the installer again."
    }
    return $true
}

function Stop-CommandLine([string]$folder) {
    # Only copies of ftb.exe from this installation (never another program called ftb).
    $ftb = [IO.Path]::GetFullPath((Join-Path $folder 'ftb.exe'))
    $running = @(Get-Process ftb -ErrorAction SilentlyContinue | Where-Object { $_.Path -and [IO.Path]::GetFullPath($_.Path) -eq $ftb })
    if ($running.Count -eq 0) { return 0 }
    if (-not $friendly) { Write-Host "Closing $($running.Count) copies of Imp Lab's command line (used by Claude Code or Codex)..." }
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Process ftb -ErrorAction SilentlyContinue | Where-Object { $_.Path -and [IO.Path]::GetFullPath($_.Path) -eq $ftb }) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
    return $running.Count
}

function Install-AmirLap {
    # (Windows PowerShell 5.1 does not set $PSScriptRoot inside param() defaults.)
    if (-not $Source) { $script:Source = Join-Path $PSScriptRoot 'AmirLap' }
    $sourceExe = Join-Path $Source 'AmirLap.exe'
    if (-not (Test-Path $sourceExe)) {
        throw "AmirLap.exe was not found in '$Source'. Extract the whole zip first (right-click it, then Extract All), and run the installer from the extracted folder."
    }
    # A folder that mixes two versions cannot work (a new zip extracted over an old folder keeps the old
    # files that have the same name). Say so instead of installing a half-updated program.
    $versions = @(Get-ChildItem $Source -File | Where-Object { $_.Name -match '^(AmirLap\.(exe|dll)|ftb\.(exe|dll)|Toolbox\..+\.dll)$' } |
        ForEach-Object { $_.VersionInfo.ProductVersion } | Sort-Object -Unique)
    if ($versions.Count -gt 1) {
        throw "The folder '$Source' mixes files from two versions of Imp Lab ($($versions -join ' and ')). That happens when a new zip is extracted over an old folder. Delete the old folder, then extract the new zip again (right-click it, then Extract All) into a new place."
    }
    $dest = [IO.Path]::GetFullPath($Destination)
    $exe = Join-Path $dest 'AmirLap.exe'
    $ours = '(AmirLap|FileToolbox)\.exe'   # entries made by this app under either name
    $newVersion = (Get-Item $sourceExe).VersionInfo.ProductVersion.Split('+')[0]

    # Mirroring deletes files the source does not have, so only ever mirror into an empty folder or an earlier install.
    if ((Test-Path $dest) -and (Get-ChildItem $dest -Force | Select-Object -First 1) -and -not (Test-Path $exe)) {
        throw "'$dest' already contains other files and no Imp Lab installation. Choose an empty folder."
    }
    $wasInstalled = Test-Path $exe

    if ($friendly) {
        $Host.UI.RawUI.WindowTitle = 'Installing Imp Lab'
        Write-Host ''
        Write-Host '  Imp Lab' -ForegroundColor Cyan -NoNewline
        Write-Host ("  {0} {1}, for you only (no administrator rights needed)" -f $(if ($wasInstalled) { 'updating to' } else { 'installing' }), $newVersion)
        Write-Host ''
    }

    Step 'Closing Imp Lab if it is running'
    $closed = Stop-Running 'AmirLap' 'Imp Lab'
    $closedLegacy = Stop-Running 'FileToolbox' 'File Toolbox'
    # Claude Code and Codex keep Imp Lab's command line running as their chat tools (ftb mcp). Its
    # program files are in use while it runs, so the copy below would fail: close those copies too.
    $closedChat = Stop-CommandLine $dest
    Done $(if ($closed -or $closedLegacy -or $closedChat -gt 0) { 'done' } else { 'not running' })

    $sizeMb = [int]((Get-ChildItem $Source -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
    Step "Copying the app ($sizeMb MB)"
    New-Item -ItemType Directory -Force $dest | Out-Null
    & robocopy $Source $dest /MIR /NFL /NDL /NJH /NJS /NP /R:2 /W:1 | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying failed (robocopy exit code $LASTEXITCODE). Is the disk full, or is a file in '$dest' open?" }
    Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') $dest -Force -ErrorAction SilentlyContinue
    $uninstallScript = Join-Path $dest 'uninstall.ps1'
    if (-not (Test-Path $uninstallScript)) { throw "uninstall.ps1 is missing next to the installer. Extract the whole zip and try again." }
    # The copies are now installed program files: the "downloaded from the internet" mark that
    # the extracted zip carried is not kept on them (as with any installer's files).
    Get-ChildItem $dest -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
    Done

    Step 'Adding it to the Start Menu'
    New-Item -ItemType Directory -Force $StartMenuDir | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    $notes = @()
    if ($closedChat -gt 0) { $notes += "Claude Code or Codex was using Imp Lab's chat tools (the pulse MCP server); they were closed for the update. In a session that is still open, reconnect them (Claude Code: /mcp), or start a new session." }
    try {
        # Replace File Toolbox: its program files, shortcut and Installed apps entry (never its user data).
        $replaced = @()
        $legacyDir = [IO.Path]::GetFullPath($LegacyInstallDir)
        if ($legacyDir -ne $dest -and (Test-Path (Join-Path $legacyDir 'FileToolbox.exe'))) {
            Remove-Item $legacyDir -Recurse -Force
            $replaced += 'program folder'
        }
        $legacyLink = Join-Path $StartMenuDir 'File Toolbox.lnk'
        if ((Test-Path $legacyLink) -and $shell.CreateShortcut($legacyLink).TargetPath -match 'FileToolbox\.exe') {
            Remove-Item $legacyLink -Force
            $replaced += 'Start Menu shortcut'
        }
        if (Test-Path $LegacyUninstallKey) {
            Remove-Item $LegacyUninstallKey -Recurse -Force
            $replaced += 'Installed apps entry'
        }
        if ($replaced.Count -gt 0) { $notes += "Replaced File Toolbox ($($replaced -join ', ')). Its settings and recipes are kept and copied into Imp Lab when it starts." }

        # Start Menu shortcut (an install from before the rename has one named 'Amir Lap').
        $oldLink = Join-Path $StartMenuDir 'Amir Lap.lnk'
        if (Test-Path $oldLink) { Remove-Item $oldLink -Force }
        $link = $shell.CreateShortcut((Join-Path $StartMenuDir 'Imp Lab.lnk'))
        $link.TargetPath = $exe
        $link.WorkingDirectory = $dest
        $link.IconLocation = "$exe,0"
        $link.Description = 'Your desktop tools in one place: File Toolbox and more'
        $link.Save()

        # Point integrations that another copy registered at this installation (only entries of this app).
        $updated = 0
        if (Test-Path "$ClassesRoot\SystemFileAssociations") {
            foreach ($verb in Get-ChildItem "$ClassesRoot\SystemFileAssociations\*\shell\FileToolbox" -ErrorAction SilentlyContinue) {
                $commandKey = Join-Path $verb.PSPath 'command'
                $command = (Get-ItemProperty $commandKey -ErrorAction SilentlyContinue).'(default)'
                if ($command -and $command -match $ours -and $command -notlike "*$exe*") {
                    Set-Item $commandKey -Value "`"$exe`" --open `"%1`""
                    Set-ItemProperty $verb.PSPath -Name Icon -Value "`"$exe`",0"
                    $updated++
                }
            }
        }
        # Start with Windows: File Toolbox used the value name "FileToolbox"; Imp Lab uses "AmirLap".
        $legacyRun = (Get-ItemProperty $RunKey -Name FileToolbox -ErrorAction SilentlyContinue).FileToolbox
        $currentRun = (Get-ItemProperty $RunKey -Name AmirLap -ErrorAction SilentlyContinue).AmirLap
        if (($legacyRun -match $ours) -or ($currentRun -and $currentRun -notlike "*$exe*")) {
            Set-ItemProperty $RunKey -Name AmirLap -Value "`"$exe`" --background"
            $updated++
        }
        if ($legacyRun -match $ours) { Remove-ItemProperty $RunKey -Name FileToolbox }
        $sendTo = Join-Path $SendToDir 'File Toolbox.lnk'
        if (Test-Path $sendTo) {
            $existing = $shell.CreateShortcut($sendTo)
            if ($existing.TargetPath -ne $exe -and $existing.TargetPath -match $ours) { $existing.TargetPath = $exe; $existing.IconLocation = "$exe,0"; $existing.Save(); $updated++ }
        }
        if ($updated -gt 0) { $notes += "Pointed $updated existing integration(s) at the installed copy." }
    }
    finally {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
    Done

    # Settings > Apps > Installed apps.
    Step 'Adding it to Installed apps'
    $version = (Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]
    $sizeKb = [int]((Get-ChildItem $dest -Recurse -File | Measure-Object Length -Sum).Sum / 1KB)
    New-Item -Path $UninstallKey -Force | Out-Null
    $values = @{
        DisplayName     = 'Imp Lab'
        DisplayVersion  = $version
        Publisher       = 'Imp Lab'
        InstallLocation = $dest
        DisplayIcon     = "$exe,0"
        UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`""
        InstallDate     = (Get-Date -Format 'yyyyMMdd')
    }
    foreach ($name in $values.Keys) { Set-ItemProperty $UninstallKey -Name $name -Value $values[$name] }
    Set-ItemProperty $UninstallKey -Name NoModify -Value 1 -Type DWord
    Set-ItemProperty $UninstallKey -Name NoRepair -Value 1 -Type DWord
    Set-ItemProperty $UninstallKey -Name EstimatedSize -Value $sizeKb -Type DWord
    Done

    foreach ($note in $notes) { Say "  $note" 'DarkGray' }

    if (-not $friendly) {
        Write-Host "Imp Lab $version is installed in $dest."
        Write-Host 'Start it from the Start Menu. It lives in the notification area; right-click its icon for every tool.'
        if ($Launch) { Start-Process -FilePath $exe }
        return
    }

    # Started with a word for it, so it opens its welcome: installed (or updated), where it lives, what to try.
    Start-Process -FilePath $exe -ArgumentList $(if ($wasInstalled) { '--updated' } else { '--installed' })
    Write-Host ''
    Write-Host ("  Imp Lab {0} is {1}." -f $version, $(if ($wasInstalled) { 'updated' } else { 'installed' })) -ForegroundColor Green
    Write-Host '  It is starting now and opens a welcome window. Afterwards it lives in the'
    Write-Host '  notification area, by the clock (bottom right), and in the Start Menu.'
    Write-Host ''
    Wait-ThenClose 12
}

try {
    Install-AmirLap
    Stop-Log
}
catch {
    if (-not $friendly) { throw }
    Write-Host ''
    Write-Host ''
    Write-Host '  Imp Lab could not be installed.' -ForegroundColor Red
    Write-Host ("  " + $_.Exception.Message) -ForegroundColor Red
    Write-Host ''
    Write-Host '  Fix the above and run the installer again.'
    Write-Host "  If it keeps failing, send this file to Amir: $installLog"
    Stop-Log
    if ($Launcher) { exit 1 }   # the launcher's window waits for a key
    Write-Host '  Press Enter to close this window.'
    [void](Read-Host)
    exit 1
}
