# Перевірка «другого пристрою» на справжньому Google Диску: чиста папка + збережений вхід із dist.
# Програма має при запуску завантажити дані з Диска. Копію входу після тесту видаляємо.
. $PSScriptRoot\h.ps1
$dist = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'dist'
if (!(Test-Path "$dist\account.dat")) { "У dist немає account.dat — спершу увійдіть через Google"; exit }
$script:t = "$sp\drive"; Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $t | Out-Null
Copy-Item $exe $t -Force; Copy-Item "$dist\account.dat" $t
Set-Content "$t\config.json" '{"debugLog":true,"checkUpdates":false,"window":{"w":1100,"h":760}}' -Encoding utf8NoBOM
$script:p = Start-Process "$t\Keybrd.exe" -PassThru; Start-Sleep 9; $p.Refresh(); $script:h = $p.MainWindowHandle
$script:logLines = 0; $script:log = @(); $script:buffer = New-Object System.Text.StringBuilder; $script:pos = 0
"sync: " + (Last 'SYNC') + " | " + (Last 'SYNCED') + " | err: [" + (Last 'SYNCERR') + "]"
Stop-App
function N($f) { if (Test-Path $f) { (Get-Content $f -Raw | ConvertFrom-Json -AsHashtable).sessions.Count } else { 'немає' } }
"вправ у dist: " + (N "$dist\stats.json") + " | вправ на «другому пристрої» після запуску: " + (N "$t\stats.json")
Remove-Item "$t\account.dat" -Force
