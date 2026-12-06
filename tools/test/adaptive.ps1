# Тест адаптивних повторів: помилки на сполученні й слові збільшують кількість повторів,
# а рефлекторний набір (чисті спроби + інтервал помітно менший за власний темп) їх прибирає.
. $PSScriptRoot\h.ps1
New-Item -ItemType Directory -Force $t | Out-Null
# 20 літер вивчено, 21-ша («з») майже: оцінка 0,7 після 20 спроб — вона не «нова», тож вступної розминки немає.
$letters = "аовлідфжпрєенкгушцщйз"
$keys = @{}; foreach ($c in $letters.ToCharArray()) { $keys[[string]$c] = @(0.95, 30, 20, 150, 2700, 0, 1, 2701) }
$keys['з'] = @(0.7, 20, 5, 150, 2700, 0, 1, 2701)
$m = @{ version = 1; pace = @{ uk = 150 }; unlocked = @{ uk = 21 }; keys = @{ uk = $keys }
        words = @{ uk = @{ 'вода' = @(0.3, 6, 0, 400, 2700, 3, 0, 0) } }
        grams = @{ uk = @{ 'ов' = @(0.3, 6, 0, 400, 2700, 4, 0, 0); 'ав' = @(0.8, 6, 5, 60, 2700, 0, 1, 2701) } } } | ConvertTo-Json -Depth 6
function Runs($tokens, $tok) { $max = 0; $run = 0; foreach ($x in $tokens) { if ($x -ceq $tok) { $run++; if ($run -gt $max) { $max = $run } } else { $run = 0 } }; $max }
# Сценарій Б: усі пари літер уже «в рефлексі»: при ліміті 5 повторів підряд бути не має.
$allGrams = @{}
foreach ($a in $letters.ToCharArray()) { foreach ($b in $letters.ToCharArray()) { $allGrams["$a$b"] = @(0.8, 8, 5, 60, 2700, 0, 1, 2701) } }
$mReflex = @{ version = 1; pace = @{ uk = 150 }; unlocked = @{ uk = 21 }; keys = @{ uk = $keys }; words = @{ uk = @{} }; grams = @{ uk = $allGrams } } | ConvertTo-Json -Depth 6
Remove-Item "$t\*.json" -ErrorAction SilentlyContinue
Set-Content "$t\mastery.json" $mReflex -Encoding utf8NoBOM
Start-App '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"repeatLimit":5,"currentLesson":{"uk":"uk-endless"}' -Keep
$text = ((All 'TEXT') -join ' '); $tokens = @($text -split '\s+' | ? { $_ }); $maxRun = 0; $run = 0; $prev = $null
foreach ($x in $tokens) { if ($x -ceq $prev) { $run++ } else { $run = 1 }; if ($run -gt $maxRun) { $maxRun = $run }; $prev = $x }
"Б. рефлекс, limit=5: слів $($tokens.Count), найдовший ряд однакових: $maxRun, REFLEX у журналі: " + (All 'REFLEX').Count
"   початок: " + $text.Substring(0, [Math]::Min(150, $text.Length))
Stop-App
foreach ($limit in 2, 5) {
  Remove-Item "$t\*.json" -ErrorAction SilentlyContinue
  Set-Content "$t\mastery.json" $m -Encoding utf8NoBOM
  Start-App ('"layout":"uk","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"repeatLimit":' + $limit + ',"currentLesson":{"uk":"uk-endless"}') -Keep
  $text = ((All 'TEXT') -join ' '); $tokens = @($text -split '\s+' | ? { $_ })
  "limit=${limit}: слів у тексті $($tokens.Count)"
  "   «ов» (були помилки, 4): найдовший ряд " + (Runs $tokens 'ов') + " | «вода» (помилки, 3): " + (Runs $tokens 'вода') + " | «ав» (рефлекс): " + (Runs $tokens 'ав')
  "   REPS у журналі: " + (((All 'REPS') | Select-Object -First 6) -join ' ; ')
  "   початок: " + $text.Substring(0, [Math]::Min(170, $text.Length))
  Stop-App
}
