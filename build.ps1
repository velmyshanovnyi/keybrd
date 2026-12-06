# Збирає програму і кладе готовий exe у папку dist.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
dotnet build "$root\src\Keybrd\Keybrd.csproj" -c Release -nologo
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
Copy-Item "$root\src\Keybrd\bin\Release\net48\Keybrd.exe" "$root\dist\Keybrd.exe" -Force
# Номер версії поруч з exe: за цим файлом програма дізнається про оновлення на GitHub.
$version = ([xml](Get-Content "$root\src\Keybrd\Keybrd.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
Set-Content "$root\dist\version.txt" $version -Encoding ascii -NoNewline
# Голосовий помічник: окремий 64-бітний exe з рушієм sherpa-onnx. Тренажер завантажує його, коли користувач ставить голос.
dotnet build "$root\src\Keybrd.Voice\Keybrd.Voice.csproj" -c Release -nologo
$voiceOut = "$root\src\Keybrd.Voice\bin\Release\net48\win-x64"
$stage = "$root\dist\voice-stage"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
foreach ($f in 'Keybrd.Voice.exe', 'Keybrd.Voice.exe.config', 'sherpa-onnx.dll', 'sherpa-onnx-c-api.dll', 'onnxruntime.dll') { Copy-Item "$voiceOut\$f" $stage -Force }
Copy-Item "$root\third_party\sherpa-onnx\LICENSE" "$stage\LICENSE-sherpa-onnx.txt" -Force
Copy-Item "$root\third_party\sherpa-onnx\NOTICE.md" "$stage\NOTICE.md" -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = "$root\dist\Keybrd.Voice.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)
Remove-Item $stage -Recurse -Force
Set-Content "$root\dist\Keybrd.Voice.sha256" ((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()) -Encoding ascii -NoNewline

# Контрольна сума exe: за нею програма перевіряє завантажене оновлення.
Set-Content "$root\dist\Keybrd.sha256" ((Get-FileHash "$root\dist\Keybrd.exe" -Algorithm SHA256).Hash.ToLower()) -Encoding ascii -NoNewline
Write-Host "Готово: $root\dist\Keybrd.exe"
