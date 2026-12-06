# Тест режиму «Наосліп»: голос називає слова, помилка дає сигнал і назву літери, Tab повторює, Tab Tab — по літерах.
# Голос ставиться з локальних файлів (див. voices.ps1) у портативну папку тесту.
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
function Url($p) { 'file:///' + ((Resolve-Path $p).Path.Replace([char]92, [char]47)) }
$piper = 'vits-piper-uk_UA-ukrainian_tts-medium-int8'; $man = "$sp\voices-test.json"
@{ version = 1; runtime = @{ version = 1; url = (Url "$repo\dist\Keybrd.Voice.zip"); sha256url = (Url "$repo\dist\Keybrd.Voice.sha256"); sizeMB = 9 }
   voices = @(@{ id = 'piper-uk-medium'; lang = 'uk'; title = 'Piper · українська'; note = ''; sizeMB = 22; url = (Url "$repo\tmp\dl\$piper.tar.bz2")
        sha256 = (Get-FileHash "$repo\tmp\dl\$piper.tar.bz2" -Algorithm SHA256).Hash.ToLower(); dir = $piper; model = 'uk_UA-ukrainian_tts-medium.onnx'; tokens = 'tokens.txt'; mode = 'codepoints'; sid = 0; license = 'CC0' }) } |
  ConvertTo-Json -Depth 5 | Set-Content $man -Encoding utf8NoBOM
$cfg = '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"voiceStorage":"portable","debugVoiceManifest":"' + (Url $man) + '"'

Start-App $cfg
if (-not (Test-Path "$t\voices\models\piper-uk-medium\.ok")) {
  GoTab 'Налаштування'; Start-Sleep 1
  (UiFind 'Встановити').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  for ($i = 0; $i -lt 90 -and -not (Test-Path "$t\voices\models\piper-uk-medium\.ok"); $i++) { Start-Sleep 2 }
  for ($i = 0; $i -lt 40 -and -not (Last 'PRECACHE'); $i++) { Start-Sleep 1 }
}
"встановлено: " + (Test-Path "$t\voices\models\piper-uk-medium\.ok") + ", заготовка: " + (Last 'PRECACHE')
Stop-App

$delay = 120
Start-App ($cfg + ',"neuralVoice":"piper-uk-medium","breakMinutes":0,"currentLesson":{"uk":"uk-blind"}') -Keep
Start-Sleep 8; Pull
"1. старт: назва вправи [" + (Last 'NAME') + "] | перше слово: [" + (Last 'BLIND') + "]"
"   текст на екрані прихований: " + ((UiGrep '•') -join '').Length + " символів-крапок; підказка: " + ((UiGrep 'Наосліп') -join ' | ').Substring(0, 60)
$text = $buffer.ToString(); $first = $text.Split(' ')[0]; $second = $text.Split(' ')[1]
"   перше слово з буфера: [$first] довжина $($first.Length), початок буфера: [$($text.Substring(0, [Math]::Min(30, $text.Length)))]"
foreach ($ch in $first.ToCharArray()) { [void](TapChar ([string]$ch)); Start-Sleep -Milliseconds $delay }
Start-Sleep -Milliseconds 400
"2. після слова «$first» (правильно): помилок " + (All 'BLINDERR').Count + " | озвучено слів: " + (All 'BLIND').Count + " (пробіл ще не натиснуто)"
[void](TapChar ' '); Start-Sleep -Milliseconds 900
"3. після пробілу: " + (All 'BLIND').Count + " слів, останнє [" + (Last 'BLIND') + "] (очікується «$second»)"
Tap 0x1B; Start-Sleep -Milliseconds 700   # не та клавіша: ї
"4. помилка: BLINDERR=[" + (Last 'BLINDERR') + "] відтворено файлів: " + (All 'PLAY').Count
Tap 0x0F; Start-Sleep -Milliseconds 800
"5. Tab: останнє [" + (Last 'BLIND') + "]"
Tap 0x0F; Start-Sleep -Milliseconds 150; Tap 0x0F; Start-Sleep -Milliseconds 900
"6. Tab Tab: останнє [" + (Last 'BLIND') + "]"
"   синтезовано нових: " + (All 'SYNTH').Count + ", помилки синтезу: [" + (Last 'SYNTHERR') + "]"
Shot "$sp\blind.png"
Tap 0x01; Start-Sleep -Milliseconds 800
"7. Esc: " + (Last 'RESULT')
Stop-App
if (Test-Path "$t\crash.log") { "CRASH: " + (Get-Content "$t\crash.log" -Raw).Substring(0, 400) } else { "без збоїв" }
