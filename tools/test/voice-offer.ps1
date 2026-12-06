# Новий комп'ютер: у конфігу (з Google Диска) обрано голос, а тут його немає — тренажер пропонує встановити.
. $PSScriptRoot\h.ps1
$repo = Split-Path (Split-Path $PSScriptRoot)
function Url($p) { 'file:///' + ((Resolve-Path $p).Path.Replace([char]92, [char]47)) }
$man = "$sp\voices-test.json"
if (-not (Test-Path $man)) { "спершу запустіть voices.ps1 — він створює список голосів для тесту"; exit }
$script:t = "$sp\offer"; Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue
$cfg = '"layout":"uk","debugNoWarn":true,"checkUpdates":false,"voiceStorage":"portable","neuralVoice":"piper-uk-medium","debugVoiceManifest":"' + (Url $man) + '"'
Start-App $cfg
Start-Sleep 2
"1. пропозиція: " + ((UiGrep 'обрано голос') -join '')
(UiFind 'Встановити голос').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
for ($i = 0; $i -lt 90 -and -not (Test-Path "$t\voices\models\piper-uk-medium\.ok"); $i++) { Start-Sleep 2 }
Start-Sleep 2
"   текст смужки: " + ((UiGrep 'Не вдалося|Завантаж|пошкод|У цю папку|Розпаков|Встановлен|Голос') -join ' / ')
"2. після встановлення: модель " + (Test-Path "$t\voices\models\piper-uk-medium\.ok") + " | " + ((UiGrep 'встановлено\.$') -join '')
Stop-App
Start-App $cfg -Keep; Start-Sleep 2
"3. повторний запуск, пропозиції немає: [" + ((UiGrep 'обрано голос') -join '') + "]"
Stop-App
