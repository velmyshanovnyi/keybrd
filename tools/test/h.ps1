# Спільний каркас тестів на живій програмі.
# Запускає копію тренажера в окремій папці й надсилає клавіші лише в його вікно (PostMessage),
# тож не заважає іншим програмам. Текст вправи бере з debug.log, який веде сама програма.
#   . $PSScriptRoot\h.ps1
#   Start-App '"layout":"uk","currentLesson":{"uk":"uk-free"}'
#   TypeText; Last 'RESULT'; Stop-App
$script:sp = Join-Path $env:TEMP 'keybrd-test'; $script:t = "$sp\run"
New-Item -ItemType Directory -Force $t | Out-Null
Add-Type -AssemblyName System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class H1 {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
}
"@
[H1]::SetProcessDPIAware() | Out-Null
[Console]::OutputEncoding = [Text.Encoding]::UTF8
function BuildMap($rows) {
  $m = New-Object System.Collections.Hashtable ([StringComparer]::Ordinal)
  foreach ($r in $rows) { for ($i = 0; $i -lt $r[0].Count; $i++) { $m[[string]$r[1][$i]] = @($r[0][$i], $false); $m[[string]$r[2][$i]] = @($r[0][$i], $true) } }
  $m[' '] = @(0x39, $false); return $m
}
$D = @(0x29,2,3,4,5,6,7,8,9,10,11,12,13); $Q = @(0x10,0x11,0x12,0x13,0x14,0x15,0x16,0x17,0x18,0x19,0x1A,0x1B,0x2B)
$A = @(0x1E,0x1F,0x20,0x21,0x22,0x23,0x24,0x25,0x26,0x27,0x28); $Z = @(0x2C,0x2D,0x2E,0x2F,0x30,0x31,0x32,0x33,0x34,0x35)
$script:maps = @{
  uk = BuildMap @(@($D, "'1234567890-=", "₴!`"№;%:?*()_+"), @($Q, "йцукенгшщзхїґ", "ЙЦУКЕНГШЩЗХЇҐ"), @($A, "фівапролджє", "ФІВАПРОЛДЖЄ"), @($Z, "ячсмитьбю.", "ЯЧСМИТЬБЮ,"))
  en = BuildMap @(@($D, '`1234567890-=', '~!@#$%^&*()_+'), @($Q, 'qwertyuiop[]\', 'QWERTYUIOP{}|'), @($A, "asdfghjkl;'", 'ASDFGHJKL:"'), @($Z, 'zxcvbnm,./', 'ZXCVBNM<>?'))
}
$script:leftScans = @(0x29,2,3,4,5,6, 0x10,0x11,0x12,0x13,0x14, 0x1E,0x1F,0x20,0x21,0x22, 0x2C,0x2D,0x2E,0x2F,0x30)
$script:layout = 'uk'; $script:delay = 60; $script:goodShift = $true; $script:buffer = New-Object System.Text.StringBuilder; $script:pos = 0; $script:log = @(); $script:logLines = 0
$script:exe = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'src\Keybrd\bin\Release\net48\Keybrd.exe'

function Start-App([string]$Config, [switch]$Keep) {
  New-Item -ItemType Directory -Force $t | Out-Null
  Copy-Item $exe $t -Force
  if (-not $Keep) { Remove-Item "$t\*.json", "$t\*.txt", "$t\*.dat" -ErrorAction SilentlyContinue }
  Remove-Item "$t\debug.log" -ErrorAction SilentlyContinue
  Set-Content "$t\config.json" ('{"theme":"dark","debugLog":true,"showFingerColors":false,"window":{"w":1100,"h":760},' + $Config + '}') -Encoding utf8NoBOM
  $script:p = Start-Process "$t\Keybrd.exe" -PassThru; Start-Sleep 3; $p.Refresh(); $script:h = $p.MainWindowHandle
  $script:logLines = 0; $script:log = @(); $script:buffer = New-Object System.Text.StringBuilder; $script:pos = 0
  if ($Config -match '"layout":"en"') { $script:layout = 'en' } else { $script:layout = 'uk' }
}
function Stop-App { $p.CloseMainWindow() | Out-Null; Start-Sleep 1; if (!$p.HasExited) { Start-Sleep 3 }; if (!$p.HasExited) { $p.Kill() }; Start-Sleep -Milliseconds 300 }
function Post($scan, $down) { $l = 1 -bor (($scan -band 0xFF) -shl 16); if (!$down) { $l = $l -bor (3 -shl 30) }; [H1]::PostMessage($h, $(if ($down) {0x100} else {0x101}), [IntPtr]0, [IntPtr]$l) | Out-Null }
function Tap($scan, $shift = 0) { if ($shift) { Post $shift $true }; Post $scan $true; Post $scan $false; if ($shift) { Post $shift $false } }
function TapChar([string]$ch) {
  $k = $maps[$layout][$ch]; if ($null -eq $k) { return $false }
  $sh = 0
  if ($k[1]) { $left = $leftScans -contains $k[0]; if ($goodShift) { $sh = $(if ($left) {0x36} else {0x2A}) } else { $sh = $(if ($left) {0x2A} else {0x36}) } }
  Tap $k[0] $sh; return $true
}
function Shot($path) { $r = New-Object H1+R; [H1]::GetWindowRect($h, [ref]$r) | Out-Null; $b = New-Object System.Drawing.Bitmap ($r.Rt-$r.L), ($r.B-$r.T); $g=[System.Drawing.Graphics]::FromImage($b); $hdc=$g.GetHdc(); [H1]::PrintWindow($h,$hdc,2) | Out-Null; $g.ReleaseHdc($hdc); $b.Save($path); $g.Dispose(); $b.Dispose() }
# Журнал: TEXT починає новий текст, APPEND дописує.
function Pull {
  $raw = ""; try { $fs = [IO.File]::Open("$t\debug.log", "Open", "Read", "ReadWrite"); $rd = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8); $raw = $rd.ReadToEnd(); $rd.Close() } catch { return }
  $cut = $raw.LastIndexOf("`n"); if ($cut -lt 0) { return }
  $lines = @($raw.Substring(0, $cut).Split("`n") | % { $_.TrimEnd("`r") })
  for ($i = $script:logLines; $i -lt $lines.Count; $i++) {
    $f = $lines[$i].Split("`t"); $script:log += ,$f
    if ($f[1] -eq 'TEXT') { [void]$buffer.Clear(); [void]$buffer.Append($f[2]); $script:pos = 0 } elseif ($f[1] -eq 'APPEND') { [void]$buffer.Append(' ' + $f[2]) }
  }
  $script:logLines = $lines.Count
}
function All($kind) { Pull; $r = @(); foreach ($f in $log) { if ($f[1] -eq $kind) { $r += ($f[2..($f.Count-1)] -join ' | ') } }; return ,$r }
function Last($kind) { $x = All $kind; if ($x.Count) { return $x[-1] } else { return '' } }
# Набрати поточний текст до кінця (або $Seconds секунд / $MaxChars знаків). $OnChar — блок, що може вставити помилку.
function TypeText([double]$Seconds = 0, [scriptblock]$OnChar = $null, [int]$MaxChars = 0) {
  Start-Sleep -Milliseconds 300; Pull
  $resultsBefore = @($log | ? { $_[1] -eq 'RESULT' }).Count
  $sw = [Diagnostics.Stopwatch]::StartNew(); $n = 0; $idle = 0
  while ($true) {
    if ($Seconds -gt 0 -and $sw.Elapsed.TotalSeconds -ge $Seconds) { break }
    if ($MaxChars -gt 0 -and $n -ge $MaxChars) { break }
    if ($buffer.Length - $pos -lt 50) { $before = $pos; Pull; if ($pos -lt $before) { break } }
    if ($pos -ge $buffer.Length) { if ($Seconds -le 0 -or $idle -gt 20) { break }; $idle++; Start-Sleep -Milliseconds 50; continue }
    $idle = 0
    $ch = [string]$buffer[$pos]
    if ($OnChar) { & $OnChar $ch $n }
    if (TapChar $ch) { Start-Sleep -Milliseconds $delay }
    $script:pos++; $n++
  }
  Start-Sleep -Milliseconds 500; Pull
  # Текст набрано до кінця: чекаємо, доки програма обробить усі натискання й покаже підсумок.
  if ($Seconds -le 0 -and $MaxChars -le 0) { for ($w = 0; $w -lt 100 -and @($log | ? { $_[1] -eq 'RESULT' }).Count -le $resultsBefore; $w++) { Start-Sleep -Milliseconds 200; Pull } }
}
function UiRoot { [System.Windows.Automation.AutomationElement]::FromHandle($h) }
function UiFind($name) { (UiRoot).FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name)) }
function GoTab($name) { (UiFind $name).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 900 }
function UiTexts { $c = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Text); return ,@((UiRoot).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c) | % { $_.Current.Name }) }
function UiGrep($pattern) { (UiTexts) | ? { $_ -match $pattern } }
