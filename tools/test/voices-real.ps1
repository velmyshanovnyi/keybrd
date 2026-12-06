# Справжнє встановлення голосів з GitHub (без підміни адрес): рушій з релізу, моделі з релізів sherpa-onnx.
# Ставить Piper і Coqui в портативну папку тесту, перевіряє озвучення, знімає розділ «Голоси» для README.
param([switch]$ShotOnly)
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
function Url($p) { 'file:///' + ((Resolve-Path $p).Path.Replace([char]92, [char]47)) }
# Список голосів беремо з робочої копії репозиторію: нові голоси й диктори видно ще до публікації на GitHub.
$cfg = '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"voiceStorage":"portable","debugVoiceManifest":"' + (Url (Join-Path $repo 'src\Keybrd\Data\voices.json')) + '"'
$script:t = "$sp\real"; if (-not $ShotOnly) { Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue }
function Click($name) { (UiFind $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Cnt($k) { (All $k).Count }
function WinTop { $r = New-Object H1+R; [H1]::GetWindowRect($h, [ref]$r) | Out-Null; $r.T }
function Top($name) { $e = UiFind $name; if (!$e) { return -1 }; [int]($e.Current.BoundingRectangle.Top - (WinTop)) }
function Crop($src, $x, $y, $w, $h2, $dst) {
  $b = [System.Drawing.Image]::FromFile($src); $y = [Math]::Max(0, [int]$y); $h2 = [Math]::Min([int]$h2, $b.Height - $y)
  $c = New-Object System.Drawing.Bitmap ([int]$w), $h2; $g = [System.Drawing.Graphics]::FromImage($c)
  $g.DrawImage($b, (New-Object System.Drawing.Rectangle 0, 0, ([int]$w), $h2), (New-Object System.Drawing.Rectangle ([int]$x), $y, ([int]$w), $h2), 'Pixel'); $g.Dispose(); $b.Dispose(); $c.Save($dst); $c.Dispose()
}
function Scroller { $cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::IsScrollPatternAvailableProperty), $true
  $best = $null; foreach ($e in (UiRoot).FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) { if (!$best -or $e.Current.BoundingRectangle.Height -gt $best.Current.BoundingRectangle.Height) { $best = $e } }; $best }
function ScrollTo($name) {
  $s = Scroller; $p = $s.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern); $p.SetScrollPercent(-1, 0); Start-Sleep -Milliseconds 400
  $view = $s.Current.BoundingRectangle.Height; $extent = $view / ($p.Current.VerticalViewSize / 100.0); $paneTop = [int]($s.Current.BoundingRectangle.Top - (WinTop))
  $y = (Top $name) - $paneTop - 8; $max = $extent - $view
  if ($max -gt 0) { $p.SetScrollPercent(-1, [Math]::Max(0, [Math]::Min(100, 100.0 * $y / $max))); Start-Sleep -Milliseconds 700 }
}

if ($ShotOnly) { Start-App ($cfg + ',"neuralVoice":"piper-uk-medium","neuralSpeaker":1,"window":{"w":1100,"h":980}') -Keep } else { Start-App ($cfg + ',"window":{"w":1100,"h":980}') }
GoTab 'Налаштування'; Start-Sleep 2
if (-not $ShotOnly) {
$sw = [Diagnostics.Stopwatch]::StartNew()
Click 'Встановити'
for ($i = 0; $i -lt 150 -and -not (Test-Path "$t\voices\models\piper-uk-medium\.ok"); $i++) { Start-Sleep 2; if ($i % 10 -eq 5) { "   … " + ((UiGrep '%$|Завантажую|Розпаковую|Не вдалося|пошкоджено') -join ' | ') } }
"1. Piper зі справжнього GitHub: рушій " + (Test-Path "$t\voices\runtime\Keybrd.Voice.exe") + ", модель " + (Test-Path "$t\voices\models\piper-uk-medium\.ok") + " за " + [int]$sw.Elapsed.TotalSeconds + " с | " + ((UiGrep 'Не вдалося|пошкоджено|^Голос .* (встановлено|готовий)') -join ' | ')
Start-Sleep 12
"   журнал: " + ((All 'VOICE') -join ' | ') + " | синтез " + (Cnt 'SYNTH') + ", відтворено " + (Cnt 'PLAY') + ", помилки [" + (Last 'SYNTHERR') + "]"
# Вибір дикторів: чоловічий і жіночий голоси однієї моделі.
function Pick($name) { (UiFind $name).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function SpeakerNow { (Get-Content "$t\config.json" -Raw | ConvertFrom-Json -AsHashtable).neuralSpeaker }
"   диктори: " + ((UiGrep 'жіночий|чоловічий') -join ' | ')
Pick 'Микита · чоловічий'; Start-Sleep 8
"   обрано «Микита»: neuralSpeaker = " + (SpeakerNow) + " | журнал: " + ((All 'VOICE') | Select-Object -Last 2) -join ' / '
Pick 'Тетяна · жіночий'; Start-Sleep 8
"   обрано «Тетяна»: neuralSpeaker = " + (SpeakerNow) + " | синтезовано файлів у кеші: " + @(Get-ChildItem "$t\voices\cache" -Recurse -Filter *.wav).Count
$sw.Restart(); Click 'Встановити'
for ($i = 0; $i -lt 200 -and -not (Test-Path "$t\voices\models\coqui-uk-mai\.ok"); $i++) { Start-Sleep 2 }
"2. Coqui: модель " + (Test-Path "$t\voices\models\coqui-uk-mai\.ok") + " за " + [int]$sw.Elapsed.TotalSeconds + " с | " + ((UiGrep 'Не вдалося|пошкоджено') -join ' | ')
Start-Sleep 14
"   журнал: " + ((All 'VOICE') | Select-Object -Last 3) -join ' | '
"   обрано в конфігу: " + ((Get-Content "$t\config.json" -Raw | ConvertFrom-Json -AsHashtable).neuralVoice) + ", диск: " + [int]((Get-ChildItem "$t\voices" -Recurse -File | Measure-Object Length -Sum).Sum / 1MB) + " МБ"
}
ScrollTo 'Голоси'; Shot "$sp\v-full.png"
$a = Top 'Голоси'; $b2 = Top 'Техніка і темп'; "   розділ: $a … $b2"
New-Item -ItemType Directory -Force "$repo\docs\img" | Out-Null
if ($a -gt 0 -and $b2 -gt $a) { Crop "$sp\v-full.png" 0 ($a - 8) 1100 ($b2 - $a) "$repo\docs\img\settings-voices.png" }
Stop-App
"готово"
