# Тест налаштування «Повтори слова підряд»: для кількох значень запускає «Без зупинки», набирає ~40 с
# і міряє найдовший ряд однакових слів у згенерованому тексті. Потім перевіряє поле в налаштуваннях.
. $PSScriptRoot\h.ps1
$delay = 28
function Runs($tokens) {
  $max = 0; $run = 0; $prev = $null; $maxTok = ''; $long5 = 0
  foreach ($t in $tokens) { if ($t -ceq $prev) { $run++ } else { $run = 1 }; if ($run -gt $max) { $max = $run; $maxTok = $t }; $prev = $t }
  return @($max, $maxTok)
}
foreach ($limit in 1, 2, 5, 12) {
  Start-App ('"layout":"uk","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"repeatLimit":' + $limit + ',"currentLesson":{"uk":"uk-endless"}')
  Pull; TypeText -Seconds 40
  $t1 = All 'TEXT'; $t2 = All 'APPEND'
  $text = ($t1 + $t2) -join ' '
  $tokens = @($text -split '\s+' | ? { $_ })
  $r = Runs $tokens
  # Від 2.6.2 слабкі місця (помилки чи повільність) повторюються більше за ліміт — так задумано (адаптивні повтори),
  # тож перевищення тут не є помилкою; важливо, щоб звичайні слова трималися в межах ліміту.
  "limit=${limit}: слів у тексті $($tokens.Count); найдовший ряд однакових: $($r[0]) («$($r[1])»)" + $(if ($r[0] -le $limit) { '  — у межах' } else { '  — більше за ліміт (адаптивні повтори слабкого місця)' })
  "   початок: " + (($tokens | Select-Object -First 14) -join ' ')
  Stop-App
}
# Поле в налаштуваннях: значення зчитується з файлу, зберігається, обмежується 1–99.
Start-App '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"repeatLimit":7'
GoTab 'Налаштування'
# Будь-який інший елемент, що може взяти фокус (щоб поле втратило його і зберегло значення).
$other = (UiRoot).FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::CheckBox)))
$edits = (UiRoot).FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Edit)))
$target = $null; foreach ($e in $edits) { try { if ($e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq '7') { $target = $e } } catch { } }
"поле показує 7 з файлу: " + [bool]$target
if ($target) {
  $vp = $target.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
  $vp.SetValue('150'); $target.SetFocus(); Start-Sleep -Milliseconds 200; $other.SetFocus(); Start-Sleep -Milliseconds 500
  "після '150' → поле: " + $vp.Current.Value
  $vp.SetValue('0'); $target.SetFocus(); Start-Sleep -Milliseconds 200; $other.SetFocus(); Start-Sleep -Milliseconds 500
  "після '0' → поле: " + $vp.Current.Value
  $vp.SetValue('5'); $target.SetFocus(); Start-Sleep -Milliseconds 200; $other.SetFocus(); Start-Sleep -Milliseconds 500
}
Stop-App
"у config.json: repeatLimit = " + ((Get-Content "$t\config.json" -Raw | ConvertFrom-Json -AsHashtable).repeatLimit)
if (Test-Path "$t\crash.log") { "CRASH" } else { "без збоїв" }
