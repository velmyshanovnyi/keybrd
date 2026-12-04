# Тест синхронізації: два «комп'ютери» (дві папки) і спільна «хмара» — звичайна папка замість Google Диска
# (прихований параметр debugCloudDir). Перевіряє перше відправлення, отримання на другому пристрої,
# перенесення налаштувань, об'єднання після роботи без зв'язку і поведінку, коли хмара недоступна.
. $PSScriptRoot\h.ps1
$delay = 85   # вправа має тривати понад 10 секунд, інакше вона не записується
$root = "$sp\sync"; Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force "$root\pcA", "$root\pcB" | Out-Null
function J($path) { Get-Content $path -Raw | ConvertFrom-Json -AsHashtable }
function Esc($s) { $s.Replace([string][char]92, [string][char]92 + [string][char]92) }
$cloud = Esc "$root\cloud"; $off = Esc "$root\cloudOff"
function Count($dir) { $p = "$root\$dir\stats.json"; if (!(Test-Path $p)) { return 'немає' }; return "вправ $((J $p).sessions.Count)" }
function On($pc) { $script:t = "$root\$pc" }
function Go($c, [switch]$Keep) { $cfg = '"debugNoWarn":true,"checkUpdates":false,"layout":"uk","debugCloudDir":"' + $c + '","currentLesson":{"uk":"uk-free"}'; if ($Keep) { Start-App $cfg -Keep } else { Start-App $cfg } }

On 'pcA'; Go $cloud; Start-Sleep 1; "1. A старт: " + (Last 'SYNCED')
TypeText; Start-Sleep 8; "   A після вправи: " + (Last 'SYNCED'); Stop-App
"   A: " + (Count 'pcA') + " | хмара: " + (Count 'cloud') + " | файли в хмарі: " + ((Get-ChildItem "$root\cloud").Name -join ', ')

On 'pcB'; Go $cloud; Start-Sleep 2; "2. B старт: " + (Last 'SYNCED') + " | B: " + (Count 'pcB')
GoTab 'Статистика'; "   B бачить у статистиці: " + ((UiGrep '^\d+ вправ$') -join ',')
GoTab 'Тренування'; TypeText
(UiFind ([string][char]0xE718)).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
GoTab 'Налаштування'; (UiFind 'Ноутбук').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300
Start-Sleep 8; "   B після вправи й зміни налаштувань: " + (Last 'SYNCED'); Stop-App
$cc = Get-Content "$root\cloud\config.json" -Raw
"   B: " + (Count 'pcB') + " | хмара: " + (Count 'cloud') + " | у хмарі keyboardStyle=" + (J "$root\cloud\config.json").keyboardStyle + ", вікно в хмарі: " + ($cc -match '"window"')

On 'pcA'; Go $cloud -Keep; Start-Sleep 3; "3. A старт удруге: " + (Last 'SYNCED')
"   A: " + (Count 'pcA') + " | A keyboardStyle=" + (J "$root\pcA\config.json").keyboardStyle + " | A pinned=" + (J "$root\pcA\config.json").window.pinned + " (B pinned=" + (J "$root\pcB\config.json").window.pinned + ") | кнопка «Ноутбук»: " + ((UiFind 'Ноутбук').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)
Stop-App

# 4. Обидва працювали без зв'язку одне з одним: A — «офлайн» (інша папка), B — зі справжньою хмарою.
On 'pcA'; Go $off -Keep; TypeText; Start-Sleep 1; Stop-App
On 'pcB'; Go $cloud -Keep; TypeText; Start-Sleep 8; Stop-App
"4. перед об'єднанням: A " + (Count 'pcA') + " | B " + (Count 'pcB') + " | хмара " + (Count 'cloud')
On 'pcA'; Go $cloud -Keep; Start-Sleep 3; "   A знову онлайн: " + (Last 'SYNCED'); Stop-App
On 'pcB'; Go $cloud -Keep; Start-Sleep 3; "   B знову онлайн: " + (Last 'SYNCED'); Stop-App
"   після: A " + (Count 'pcA') + " | B " + (Count 'pcB') + " | хмара " + (Count 'cloud')
"   слів у моделі: A " + (J "$root\pcA\mastery.json").words.uk.Count + ", B " + (J "$root\pcB\mastery.json").words.uk.Count + ", хмара " + (J "$root\cloud\mastery.json").words.uk.Count

# 5. Хмара недоступна: програма має працювати далі з місцевими файлами.
On 'pcA'; Go 'Q:\\nope\\x' -Keep; Start-Sleep 2; "5. хмара недоступна: " + (Last 'SYNC'); TypeText -MaxChars 20; Stop-App
"   A після роботи без хмари: " + (Count 'pcA')
foreach ($pc in 'pcA', 'pcB') { if (Test-Path "$root\$pc\crash.log") { "CRASH у $pc" } }
"готово"
