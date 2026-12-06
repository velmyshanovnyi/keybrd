# Перевірка голосового помічника окремо: запускає його, завантажує модель, синтезує кілька слів у wav.
param([string]$ModelDir = "$PSScriptRoot\..\..\tmp\models\vits-piper-uk_UA-ukrainian_tts-medium-int8", [string]$Onnx = 'uk_UA-ukrainian_tts-medium.onnx', [string]$Mode = 'codepoints')
$helper = Resolve-Path "$PSScriptRoot\..\..\src\Keybrd.Voice\bin\Release\net48\win-x64\Keybrd.Voice.exe"
$out = "$PSScriptRoot\..\..\tmp\work\helper"; New-Item -ItemType Directory -Force $out | Out-Null; $out = (Resolve-Path $out).Path
$psi = New-Object Diagnostics.ProcessStartInfo $helper
$psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.UseShellExecute = $false
$psi.StandardInputEncoding = [Text.UTF8Encoding]::new($false); $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
$p = [Diagnostics.Process]::Start($psi)
function Ask($obj) { $p.StandardInput.WriteLine(($obj | ConvertTo-Json -Compress)); $p.StandardInput.Flush(); $p.StandardOutput.ReadLine() }
$m = (Resolve-Path $ModelDir).Path
"load: " + (Ask @{ cmd = 'load'; model = "$m\$Onnx"; tokens = "$m\tokens.txt"; mode = $Mode; sid = 0; threads = 2 })
foreach ($t in 'привіт', 'а', 'слово', 'Я друкую наосліп. Це перевірка!', 'м''який знак') {
  $f = "$out\" + [Guid]::NewGuid().ToString('N').Substring(0, 6) + '.wav'
  $sw = [Diagnostics.Stopwatch]::StartNew(); $r = Ask @{ cmd = 'say'; text = $t; out = $f; speed = 1.0 }
  "say «$t»: " + ($r -replace "s+", " ") + " | файл " + (Get-Item $f -EA SilentlyContinue).Length + " байт | з обміном " + $sw.ElapsedMilliseconds + " мс"
}
"помилка: " + (Ask @{ cmd = 'say'; text = ''; out = "$out\x.wav" })
"quit: " + (Ask @{ cmd = 'quit' }); $p.WaitForExit(3000) | Out-Null; "завершився: " + $p.HasExited
