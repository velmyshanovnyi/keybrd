# Тест навчання однією рукою: ліва/права, українська й латиниця. Перевіряє, що в текстах лише літери цієї руки,
# що прогрес «літер і знаків» рахується для руки, що пробіл замість Enter і Del замість Esc працюють, і знімає екран.
param([string]$Shots = '')
. $PSScriptRoot\h.ps1
$delay = 40
$cases = @(
  @{ layout = 'uk'; hand = 'left';  letters = 'йцукефівапячсмиʼ''' },
  @{ layout = 'uk'; hand = 'right'; letters = 'нгшщзхїґролджєтьбю.-' },
  @{ layout = 'en'; hand = 'left';  letters = 'qwertasdfgzxcvb' },
  @{ layout = 'en'; hand = 'right'; letters = 'yuiophjklnm,.-''' })
foreach ($c in $cases) {
  Start-App ('"layout":"' + $c.layout + '","hand":"' + $c.hand + '","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"currentLesson":{"' + $c.layout + '":"' + $c.layout + '-endless"}')
  Pull; TypeText -Seconds 25
  $text = (((All 'TEXT') + (All 'APPEND')) -join ' ')
  $bad = @($text.ToCharArray() | ? { $_ -ne ' ' -and $c.letters.IndexOf($_) -lt 0 } | Sort-Object -Unique)
  $name = (UiGrep 'літер і знаків') -join ''
  "$($c.layout)/$($c.hand): символів $($text.Length); сторонніх літер: [" + ($bad -join '') + "]" + $(if ($bad.Count) { '  — ПОМИЛКА' } else { '  — чисто' })
  "   заголовок: " + $name
  "   початок: " + $text.Substring(0, [Math]::Min(110, $text.Length))
  if ($Shots) { Shot "$Shots\hand-$($c.layout)-$($c.hand).png" }
  Stop-App
  $cfg = Get-Content "$t\mastery.json" -Raw | ConvertFrom-Json -AsHashtable
  "   прогрес збережено під ключами: " + (($cfg.unlocked.Keys | Sort-Object) -join ', ')
}
# Керування однією рукою: Esc/Del завершують, пробіл іде далі.
Start-App '"layout":"uk","hand":"right","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"currentLesson":{"uk":"uk-endless"}'
Pull; TypeText -MaxChars 12
Tap 0x53 0  # numpad Del без розширеного прапорця — НЕ має завершувати
$dummy = 0
$l = 1 -bor (0x53 -shl 16) -bor (1 -shl 24)
[H1]::PostMessage($h, 0x100, [IntPtr]0, [IntPtr]$l) | Out-Null; [H1]::PostMessage($h, 0x101, [IntPtr]0, [IntPtr]($l -bor (3 -shl 30))) | Out-Null
Start-Sleep -Milliseconds 900
"Del (права рука) завершив вправу: " + [bool](Last 'RESULT') + " | " + (Last 'RESULT')
$before = (All 'TEXT').Count
Tap 0x39; Start-Sleep -Milliseconds 900
"Пробіл після підсумку почав нову вправу: " + ((All 'TEXT').Count -gt $before)
Stop-App
if (Test-Path "$t\crash.log") { "CRASH" } else { "без збоїв" }
