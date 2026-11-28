# Hallow Updates' own uninstaller (run from Windows Settings > Apps, or directly). The apps it updated stay as they are.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Updates'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Updates?`n`nKeep its history of updates (in %LOCALAPPDATA%\HallowUpdates)?`n`nYes = keep it, No = remove it too.", 'Uninstall Hallow Updates', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowUpdates.exe'
if ((Get-Process HallowUpdates -ErrorAction SilentlyContinue) -and (Test-Path $exe)) {
    $r = & $exe --cmd quit
    if ($r -like 'error busy*') { [System.Windows.Forms.MessageBox]::Show('Hallow Updates is installing updates right now. Try again when it has finished.', 'Hallow Updates') | Out-Null; return }
    Start-Sleep -Seconds 2
}
Get-Process HallowUpdates -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 600
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Updates.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowUpdates' -Recurse -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowUpdates' -ErrorAction SilentlyContinue   # if Hallow Setup added tray start
Remove-Item (Join-Path $env:APPDATA 'HallowUpdates') -Recurse -Force -ErrorAction SilentlyContinue   # settings, ignore list, status.json, crash reports
if ($keep -eq 'No') { Remove-Item (Join-Path $env:LOCALAPPDATA 'HallowUpdates') -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Updates is uninstalled.', 'Hallow Updates') | Out-Null
