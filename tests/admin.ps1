# Runs the real exe and checks the "Start as administrator" set-up. For the build machine only: it adds and removes
# the sign-in task and a copy in Program Files.
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'Run this on the build machine.' }
$task = 'WheelDesk (administrator)'; $safe = "$env:ProgramFiles\WheelDesk\WheelDesk.exe"
$home1 = "$env:LOCALAPPDATA\Programs\WheelDesk"; $exe = "$home1\WheelDesk.exe"
$me = "$env:USERDOMAIN\$env:USERNAME"; $failed = 0
function Check($what, $ok) { if ($ok) { "ok    $what" } else { "FAIL  $what"; $script:failed++ } }
function Setup($what) { $p = Start-Process $exe -ArgumentList '--admin-setup', $what, "`"$me`"" -PassThru; if (-not $p.WaitForExit(60000)) { $p.Kill(); throw "--admin-setup $what did not finish" }; $p.ExitCode }
function Target { (Get-ScheduledTask $task -ErrorAction SilentlyContinue).Actions.Execute }
function Same { (Test-Path $safe) -and (Get-FileHash $safe).Hash -eq (Get-FileHash $exe).Hash }
function Stop-App($p) { $e = [Threading.EventWaitHandle]::OpenExisting('Local\WheelDesk.Exit'); [void]$e.Set(); $e.Dispose(); [void]$p.WaitForExit(12000); if (-not $p.HasExited) { $p.Kill(); throw 'WheelDesk did not close' } }

New-Item -ItemType Directory -Force $home1 | Out-Null; Copy-Item out/WheelDesk.exe $exe

'-- Switching it on and off'
Check 'on works' ((Setup 'on') -eq 0)
Check "the task starts the copy in Program Files ($(Target))" ((Target) -eq $safe)
Check 'the copy is the same file' (Same)
$open = (Get-Acl $safe).Access | Where-Object { $_.AccessControlType -eq 'Allow' -and "$($_.IdentityReference)" -match 'Users|Everyone|Authenticated' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }
Check 'ordinary users cannot change it' (-not $open)
$rest = @(Get-ChildItem (Split-Path $safe) -Recurse -File | Where-Object FullName -ne $safe)
Check "nothing but its own libraries is next to it ($(@($rest.Name) -join ', '))" (-not ($rest | Where-Object { $_.Name -notlike '*_cor3.dll' }))
$open = $rest | ForEach-Object { (Get-Acl $_.FullName).Access } | Where-Object { $_.AccessControlType -eq 'Allow' -and "$($_.IdentityReference)" -match 'Users|Everyone|Authenticated' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }
Check 'ordinary users cannot change those either' (-not $open)
Check 'off works' ((Setup 'off') -eq 0)
Check 'the task is gone' (-not (Target))
Check 'so is the copy' (-not (Test-Path (Split-Path $safe)))

'-- Coming from 1.6.1: the task still starts the copy in the user folder'
Register-ScheduledTask $task -Action (New-ScheduledTaskAction -Execute $exe -Argument '--tray') -RunLevel Highest -User $me | Out-Null
$p = Start-Process $exe '--tray' -PassThru
for ($i = 0; $i -lt 60 -and (Target) -ne $safe; $i++) { Start-Sleep -Milliseconds 500 }
Check "the task was moved over ($(Target))" ((Target) -eq $safe -and (Same))
Check 'the app is still running' (-not $p.HasExited)
Check 'Windows remembers where updates go' ((Get-ItemProperty HKCU:\Software\WheelDesk).UserCopy -eq $exe)
Stop-App $p

'-- The protected copy runs, and uninstalling closes and removes it'
$p = Start-Process $safe '--tray' -PassThru; Start-Sleep 6
Check 'it runs' (-not $p.HasExited)
$t = Start-Process $safe -ArgumentList '--selftest', "$PWD\selftest-admin.txt" -PassThru; [void]$t.WaitForExit(60000)
Check 'its library is in Program Files too' ($t.ExitCode -eq 0 -and (Get-ChildItem "$(Split-Path $safe)\lib" -Recurse -Filter *.dll))
Check 'remove works' ((Setup 'remove') -eq 0)
Check 'nothing is left' (-not (Target) -and -not (Test-Path (Split-Path $safe)))
Get-Process WheelDesk -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Content "$env:LOCALAPPDATA\WheelDesk\logs\*.log" | Select-Object -Last 25
if ($failed) { throw "$failed checks failed" }
