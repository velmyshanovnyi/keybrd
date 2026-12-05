# Перевірка справжнього випуску на GitHub: 1) збірка з релізу вміє вхід через Google і тягне дані з Диска;
# 2) стара версія сама оновлюється з GitHub. Потрібні: вхід у dist (account.dat) і папка oldbuild від update.ps1.
. $PSScriptRoot\h.ps1
$dist = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'dist'
function Launch($dir, $cfg) {
  $script:t = $dir; Set-Content "$t\config.json" $cfg -Encoding utf8NoBOM; Remove-Item "$t\debug.log" -ErrorAction SilentlyContinue
  $script:p = Start-Process "$t\Keybrd.exe" -PassThru; Start-Sleep 9; $p.Refresh(); $script:h = $p.MainWindowHandle; $script:logLines = 0; $script:log = @()
}
# 1. Exe з релізу + ваш збережений вхід у чистій папці.
$a = "$sp\relrun"; Remove-Item $a -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $a | Out-Null
Copy-Item "$sp\rel\Keybrd.exe" $a; Copy-Item "$dist\account.dat" $a
Launch $a '{"debugLog":true,"checkUpdates":false,"debugNoWarn":true}'
"1. реліз $((Get-Item "$a\Keybrd.exe").VersionInfo.FileVersion): " + (Last 'SYNC') + " | " + (Last 'SYNCED') + " | вправ: " + (Get-Content "$a\stats.json" -Raw | ConvertFrom-Json -AsHashtable).sessions.Count
GoTab 'Налаштування'; "   розділ входу: " + ((UiGrep 'Ви увійшли') -join '')
Stop-App; Remove-Item "$a\account.dat" -Force
# 2. Стара версія 2.4.9 оновлюється зі справжнього GitHub.
$b = "$sp\relupd"; Remove-Item $b -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $b | Out-Null
Copy-Item "$sp\oldbuild\Keybrd.exe" $b
Launch $b '{"debugLog":true,"debugNoWarn":true}'
"2. стара $((Get-Item "$b\Keybrd.exe").VersionInfo.FileVersion): " + ((UiGrep 'нова версія') -join '')
(UiFind 'Оновити').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 14
$now = @(Get-Process Keybrd -ErrorAction SilentlyContinue | ? { $_.Path -eq "$b\Keybrd.exe" })
"   після «Оновити»: версія файлу " + (Get-Item "$b\Keybrd.exe").VersionInfo.FileVersion + ", процесів $($now.Count), збігається з релізом: " + ((Get-FileHash "$b\Keybrd.exe").Hash -eq (Get-FileHash "$sp\rel\Keybrd.exe").Hash)
$now | % { $_.CloseMainWindow() | Out-Null }; Start-Sleep 2; $now | ? { !$_.HasExited } | % { $_.Kill() }
