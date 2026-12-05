# Тест самооновлення. «Випуск» — звичайна папка (прихований параметр debugUpdateUrl) з поточною збіркою,
# «стара програма» — та сама збірка з меншим номером версії. Перевіряє, що після кнопки «Оновити»
# програма замінює свій exe і перезапускається, і що пошкоджений файл не ставиться.
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
$rel = "$sp\release"; $old = "$sp\oldbuild"; $script:t = "$sp\upd"
Remove-Item $rel, $old, $t -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $rel, $t | Out-Null
dotnet build "$repo\src\Keybrd\Keybrd.csproj" -c Release -nologo -p:Version=2.4.9 -o $old 2>&1 | Out-Null
dotnet build "$repo\src\Keybrd\Keybrd.csproj" -c Release -nologo 2>&1 | Out-Null    # повернути звичайну збірку
Copy-Item $exe "$rel\Keybrd.exe"
$new = (Get-Item "$rel\Keybrd.exe").VersionInfo.FileVersion
Set-Content "$rel\version.txt" ($new -replace '\.0$', '') -NoNewline
$base = 'file:///' + $rel.Replace([char]92, [char]47)
function Launch {
  Set-Content "$t\config.json" ('{"debugLog":true,"debugNoWarn":true,"window":{"w":1100,"h":760},"debugUpdateUrl":"' + $base + '"}') -Encoding utf8NoBOM
  Remove-Item "$t\debug.log" -ErrorAction SilentlyContinue
  $script:p = Start-Process "$t\Keybrd.exe" -PassThru; Start-Sleep 4; $p.Refresh(); $script:h = $p.MainWindowHandle
  $script:logLines = 0; $script:log = @()
}
function Running { @(Get-Process Keybrd -ErrorAction SilentlyContinue | ? { $_.Path -eq "$t\Keybrd.exe" }) }
function Click($name) { (UiFind $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }

# 1. Пошкоджений файл: контрольна сума не збігається — оновлення не має статись.
Copy-Item "$old\Keybrd.exe" "$t\Keybrd.exe" -Force
Set-Content "$rel\Keybrd.sha256" ('0' * 64) -NoNewline
Launch; "1. стара версія: " + (Get-Item "$t\Keybrd.exe").VersionInfo.FileVersion + " | смужка: " + ((UiGrep 'нова версія') -join '')
Click 'Оновити'; Start-Sleep 5
"   погана сума → версія файлу: " + (Get-Item "$t\Keybrd.exe").VersionInfo.FileVersion + " | повідомлення: " + ((UiGrep 'пошкоджено') -join '') + " | зайві файли: [" + ((Get-ChildItem $t -Filter 'Keybrd.*.exe').Name -join ',') + "]"
Running | % { $_.Kill() }; Start-Sleep 1
Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Out-Null   # сторінку завантаження, яку відкрила програма, не чіпаємо

# 2. Правильна сума: програма має оновитись і перезапуститись.
Set-Content "$rel\Keybrd.sha256" ((Get-FileHash "$rel\Keybrd.exe" -Algorithm SHA256).Hash.ToLower()) -NoNewline
Launch; $oldPid = $p.Id
Click 'Оновити'; Start-Sleep 8
$now = Running
"2. після «Оновити»: процесів $($now.Count), новий процес: " + ($now.Count -eq 1 -and $now[0].Id -ne $oldPid) + " | версія файлу: " + (Get-Item "$t\Keybrd.exe").VersionInfo.FileVersion + " (очікується $new)"
"   Keybrd.old.exe прибрано: " + (-not (Test-Path "$t\Keybrd.old.exe")) + " | налаштування на місці: " + (Test-Path "$t\config.json")
if ($now.Count) { $script:p = $now[0]; $script:h = $p.MainWindowHandle; Start-Sleep 2; "   смужка в новій версії: [" + ((UiGrep 'нова версія') -join '') + "]"; $p.CloseMainWindow() | Out-Null; Start-Sleep 2 }
Running | % { $_.Kill() }
if (Test-Path "$t\crash.log") { "CRASH: " + (Get-Content "$t\crash.log" -Raw).Substring(0, 300) } else { "без збоїв" }
