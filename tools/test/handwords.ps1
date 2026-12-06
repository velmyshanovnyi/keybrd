# Тест великого словника для однієї руки: чи з'являються справжні слова, чи сторонніх літер немає,
# який знаменник у «Вивчено X з Y слів» (було 64 слова для лівої руки і 27 для правої).
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
$delay = 25
foreach ($c in @(@{ l = 'uk'; h = 'left'; set = "йцукефівапячсми'" }, @{ l = 'uk'; h = 'right'; set = 'нгшщзхїґролджєтьбю.-' }, @{ l = 'en'; h = 'left'; set = 'qwertasdfgzxcvb' }, @{ l = 'en'; h = 'right'; set = "yuiophjklnm,.-'" })) {
  $dict = @{}; foreach ($w in ((Get-Content "$repo\src\Keybrd\Data\words_$($c.l)_hand.txt" -Raw) -split '\s+')) { if ($w) { $dict[$w] = 1 } }
  foreach ($w in ((Get-Content "$repo\src\Keybrd\Data\words_$($c.l).txt" -Raw) -split '\s+')) { if ($w) { $dict[$w] = 1 } }
  Start-App ('"layout":"' + $c.l + '","hand":"' + $c.h + '","debugNoWarn":true,"checkUpdates":false,"breakMinutes":0,"currentLesson":{"' + $c.l + '":"' + $c.l + '-endless"}')
  Pull; TypeText -Seconds 75
  $text = (((All 'TEXT') + (All 'APPEND')) -join ' ')
  $tokens = @($text -split '\s+' | ? { $_ })
  $real = @($tokens | ? { $dict.ContainsKey($_) } | Sort-Object -Unique)
  $bad = @($text.ToCharArray() | ? { $_ -ne ' ' -and $c.set.IndexOf($_) -lt 0 } | Sort-Object -Unique)
  GoTab 'Уроки'; Start-Sleep 1
  $words = (UiGrep 'слів') -join ' | '
  "$($c.l)/$($c.h): токенів $($tokens.Count), різних справжніх слів $($real.Count); сторонні літери: [$($bad -join '')]"
  "   приклади слів: " + (($real | Select-Object -First 14) -join ' ')
  "   статус: " + ((UiGrep 'літер і знаків') -join '')
  "   у розділі уроків: " + $words.Substring(0, [Math]::Min(150, $words.Length))
  Stop-App
}
