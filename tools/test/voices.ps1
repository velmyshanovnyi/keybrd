# Тест нейромережевих голосів з налаштувань: встановлення (рушій + модель) з локальних файлів замість інтернету,
# озвучення, збереження вибору після перезапуску й видалення. Потрібні: dist\Keybrd.Voice.zip (build.ps1)
# і завантажені моделі в tmp\dl (розвідка).
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
function Url($p) { 'file:///' + ((Resolve-Path $p).Path.Replace([char]92, [char]47)) }
$man = "$sp\voices-test.json"
$piper = 'vits-piper-uk_UA-ukrainian_tts-medium-int8'
@{ version = 1
   runtime = @{ version = 1; url = (Url "$repo\dist\Keybrd.Voice.zip"); sha256url = (Url "$repo\dist\Keybrd.Voice.sha256"); sizeMB = 9 }
   voices = @(
     @{ id = 'piper-uk-medium'; lang = 'uk'; title = 'Piper · українська'; note = 'тест'; sizeMB = 22; url = (Url "$repo\tmp\dl\$piper.tar.bz2")
        sha256 = (Get-FileHash "$repo\tmp\dl\$piper.tar.bz2" -Algorithm SHA256).Hash.ToLower(); dir = $piper; model = 'uk_UA-ukrainian_tts-medium.onnx'; tokens = 'tokens.txt'; mode = 'codepoints'; sid = 0; license = 'CC0' }
   ) } | ConvertTo-Json -Depth 5 | Set-Content $man -Encoding utf8NoBOM
$cfg = '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"voiceStorage":"portable","debugVoiceManifest":"' + (Url $man) + '"'

Start-App $cfg
$voices = "$t\voices"
GoTab 'Налаштування'; Start-Sleep 1
"1. до встановлення: " + ((UiGrep 'Piper|Завантаження') -join ' | ')
(UiFind 'Встановити').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$ok = $false
for ($i = 0; $i -lt 90; $i++) { Start-Sleep 2; $s = (UiGrep '^Голос .* встановлено й увімкнено|^Не вдалося|^Завантажений|^У цю папку|^В архіві'); if ($s) { "   статус: " + ($s -join ' | '); $ok = [bool](UiGrep '^Голос .* встановлено й увімкнено'); break } }
"   рушій: " + (Test-Path "$voices\runtime\.ok") + ", модель: " + (Test-Path "$voices\models\piper-uk-medium\.ok") + ", помічник у пакеті: " + (Test-Path "$voices\runtime\Keybrd.Voice.exe")
for ($i = 0; $i -lt 30 -and -not (Last 'PRECACHE'); $i++) { Start-Sleep 1 }   # заготовка назв літер
"   журнал: " + ((All 'VOICE') -join ' | ')
"   синтез: " + ((All 'SYNTH').Count) + " запитів, відтворено: " + ((All 'PLAY').Count) + ", заготовка: " + (Last 'PRECACHE') + ", помилки: [" + (Last 'SYNTHERR') + "]"
"   кеш: " + @(Get-ChildItem "$voices\cache" -Recurse -Filter *.wav -ErrorAction SilentlyContinue).Count + " файлів"
Stop-App
"   у конфігу neuralVoice = " + ((Get-Content "$t\config.json" -Raw | ConvertFrom-Json -AsHashtable).neuralVoice)

# 2. Новий запуск: вибір лишився, «Голос» у тренуванні озвучує нейронним голосом.
Start-App ($cfg + ',"neuralVoice":"piper-uk-medium","voice":true,"currentLesson":{"uk":"uk-1-1"}') -Keep
Start-Sleep 6
"2. після перезапуску: SAY=" + ((All 'SAY').Count) + ", SYNTH/PLAY: " + ((All 'SYNTH').Count) + "/" + ((All 'PLAY').Count) + ", " + (Last 'VOICE')
GoTab 'Налаштування'; "   статус озвучення в налаштуваннях: " + ((UiGrep 'Українська:') -join ' | ')
# 3. Видалення.
(UiFind 'Видалити').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 2
"3. після «Видалити»: модель є: " + (Test-Path "$voices\models\piper-uk-medium") + ", кеш є: " + (Test-Path "$voices\cache\piper-uk-medium") + ", обрано: [" + ((Get-Content "$t\config.json" -Raw | ConvertFrom-Json -AsHashtable).neuralVoice) + "]"
Stop-App
if (Test-Path "$t\crash.log") { "CRASH: " + (Get-Content "$t\crash.log" -Raw).Substring(0, 400) } else { "без збоїв" }
