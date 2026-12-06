# Тест навчання під наявні пальці: перші вправи мають складатися з домашніх клавіш наявних пальців,
# прогрес іде під ключем профілю, а вибір пальців не їде в хмару без окремої галочки.
param([string]$Shots = '')
. $PSScriptRoot\h.ps1
$cases = @(
  @{ name = 'три пальці'; fingers = 'LM,LI,RI'; home = 'ваоАВО' },
  @{ name = 'правий вказівний'; fingers = 'RI'; home = 'оОрР' },
  @{ name = 'чотири пальці правої руки'; fingers = 'RI,RM,RR,RP'; home = 'олджОЛДЖ' })
foreach ($c in $cases) {
  Start-App ('"layout":"uk","useFingers":true,"fingers":"' + $c.fingers + '","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"currentLesson":{"uk":"uk-endless"}')
  Pull; TypeText -Seconds 12
  $text = (((All 'TEXT') + (All 'APPEND')) -join ' ')
  $first = $text.Substring(0, [Math]::Min(40, $text.Length))
  $bad = @($first.ToCharArray() | ? { $_ -ne ' ' -and $c.home.IndexOf($_) -lt 0 } | Sort-Object -Unique)
  "$($c.name): початок [$first]; сторонніх у перших 40: [" + ($bad -join '') + "]" + $(if ($bad.Count) { '  — ПОМИЛКА' } else { '  — чисто' })
  if ($Shots) { Shot "$Shots\fingers-$($c.fingers -replace ',','').png" }
  Stop-App
  $m = Get-Content "$t\mastery.json" -Raw | ConvertFrom-Json -AsHashtable
  "   ключі прогресу: " + (($m.unlocked.Keys | Sort-Object) -join ', ')
}
# Хмара: без syncFingers вибір пальців не потрапляє у файл, що їде на Диск.
$cloud = Join-Path $sp 'cloudf'
foreach ($sync in 'false','true') {
  Remove-Item $cloud -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $cloud | Out-Null
  $esc = $cloud.Replace([string][char]92, [string][char]92 + [string][char]92)
  Start-App ('"layout":"uk","useFingers":true,"fingers":"LI,RI","syncFingers":' + $sync + ',"debugNoWarn":true,"checkUpdates":false,"debugCloudDir":"' + $esc + '","currentLesson":{"uk":"uk-endless"}')
  Pull; TypeText -Seconds 14; Start-Sleep 8; Stop-App
  $f = "$cloud\config.json"
  $txt = if (Test-Path $f) { Get-Content $f -Raw } else { '' }
  "syncFingers=${sync}: конфіг у хмарі " + $(if ($txt) { 'є' } else { 'немає' }) + "; містить fingers: " + ($txt -match '"fingers"')
}
if (Test-Path "$t\crash.log") { "CRASH" } else { "без збоїв" }
