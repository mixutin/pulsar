# Clicks through the built app with made-up games and a pretend controller. It runs on a desktop of its own, so nothing
# shows up on the screen and nobody's mouse, keyboard or real library is used. Build first. No downloads.
param([switch]$Inside, [string]$Out)
$ErrorActionPreference = 'Stop'
if (-not $Inside) {
  Add-Type @'
using System; using System.Runtime.InteropServices;
public static class OwnDesktop {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktop(string n, IntPtr a, IntPtr b, int f, uint access, IntPtr s);
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup { public int Size; public string A, Desktop, Title; public int X, Y, W, H, CX, CY, Fill, Flags; public short Show, B; public IntPtr C, In, Out, Err; }
  struct Info { public IntPtr P, T; public int Pid, Tid; }
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string a, string c, IntPtr p, IntPtr t, bool i, uint f, IntPtr e, string d, ref Startup s, out Info o);
  static IntPtr desk;
  public static int Run(string command) { desk = CreateDesktop("pulsar-test", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); var s = new Startup { Desktop = @"WinSta0\pulsar-test" }; s.Size = Marshal.SizeOf(s); Info o; return desk != IntPtr.Zero && CreateProcess(null, command, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref s, out o) ? o.Pid : 0; }
}
'@
  $log = Join-Path $env:TEMP "pulsar-ui-$PID.txt"; $id = [OwnDesktop]::Run("powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Inside -Out `"$log`""); if (-not $id) { throw 'The test desktop could not be made.' }
  $run = Get-Process -Id $id; if (-not $run.WaitForExit(120000)) { $run.Kill(); 'The test took too long.' }
  $text = Get-Content $log -Raw; Remove-Item $log; $text; if ($text -notmatch 'checks passed, 0 failed') { exit 1 }; return
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]; $dir = Join-Path $env:TEMP "pulsar-ui-$PID"; $data = "$dir\data"; $pad = "$dir\pad"; $script:good = 0; $script:bad = 0; $script:app = $null
function Say($t) { Add-Content $Out $t -Encoding utf8 }
function Check($ok, $what) { if ($ok) { $script:good++ } else { $script:bad++; Say "FAILED $what" } }
function Start-App {
  $env:PULSAR_DATA = $data; $env:PULSAR_PAD = $pad; $env:PULSAR_FIND = 'none'; $env:PULSAR_QUIET = '1'; $script:app = Start-Process "$PSScriptRoot\..\build\Pulsar.exe" -PassThru
  for ($i = 0; $i -lt 100 -and $app.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 100; $app.Refresh() }; $script:win = $A::FromHandle($app.MainWindowHandle); Press 0
}
function Stop-App { [void]$app.CloseMainWindow(); $r = $app.WaitForExit(8000); if (-not $r) { $app.Kill() }; $r }
function Names { @($win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) }
function Wait-For($name) { for ($i = 0; $i -lt 50; $i++) { if ((Names) -like $name) { return $true }; Start-Sleep -Milliseconds 150 }; $false }
function Put($n) { for ($i = 0; $i -lt 40; $i++) { try { [IO.File]::WriteAllText($pad, "$n"); return } catch { Start-Sleep -Milliseconds 5 } } }
function Press($n) { Put $n; Start-Sleep -Milliseconds 90; Put 0; Start-Sleep -Milliseconds 250; $win.Current.HelpText }
$b = @{ Up = 1; Down = 2; Left = 4; Right = 8; Start = 16; Lb = 256; Rb = 512; A = 4096; B = 8192; X = 16384; Y = 32768 }
function Pad($keys) { foreach ($k in $keys -split ' ') { $r = Press $b[$k] }; $r }
function Click($name) { $e = $win.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition $A::NameProperty, $name)); if (-not $e) { Check $false "there is no $name"; return }; $p = $null; if ($e.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() } elseif ($e.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern, [ref]$p)) { $p.Select() } else { $e.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }; Start-Sleep -Milliseconds 300 }

try {
  New-Item -ItemType Directory -Force $data, "$dir\games\SNES", "$dir\games\GBA", "$dir\games\PS2" | Out-Null; $r = New-Object Random 5
  foreach ($f in 'SNES\Alpha Test (Europe).sfc', 'SNES\Beta Test (Europe).sfc', 'GBA\Gamma Test (World).gba', 'PS2\Delta Test (Europe).iso') { $x = New-Object byte[] 40000; $r.NextBytes($x); [IO.File]::WriteAllBytes("$dir\games\$f", $x) }
  $before = Get-ChildItem -Recurse -File "$dir\games" | Get-FileHash | ForEach-Object { $_.Path + $_.Hash }
  Start-App; Check (Wait-For 'Pulsar does NOT support piracy') 'the first thing to see is that piracy is not supported'; Check ((Pad 'B Rb') -like '`[sheet`]*I only play my own games') 'there is no way around it'; Check (Stop-App) 'it closes without an answer'
  Start-App; Check (Wait-For 'Pulsar does NOT support piracy') 'and asks again next time'; [void](Pad 'A'); Check ((Names) -notcontains 'Pulsar does NOT support piracy') 'A agrees'; Check (Wait-For 'Add a game folder') 'an empty library offers to add a folder'; Check (Stop-App) 'it closes by itself'
  $s = Get-Content "$data\library.json" -Raw | ConvertFrom-Json; $s.folders = @("$dir\games"); $s.options.titles = $false; $s.options.wiki = $false; [IO.File]::WriteAllText("$data\library.json", ($s | ConvertTo-Json -Depth 6))

  Start-App; Check ((Names) -notcontains 'Pulsar does NOT support piracy') 'the answer is remembered'; Check (Wait-For 'Found 4 new games.*') 'four games are found'
  Check ((Pad 'Rb') -eq 'Library: Alpha Test, Super Nintendo') 'RB opens the library on its first game'; Check ((Pad 'Right Right Left') -eq 'Library: Beta Test, Super Nintendo') 'left and right move in the grid'
  [void](Pad 'Y'); Check ((Names) -contains 'Favourites, 1') 'Y makes a favourite'; Check ((Pad 'X') -eq 'Library/Beta Test: Play Beta Test') 'X opens the page of a game'
  Check ((Pad 'B') -eq 'Library: Beta Test, Super Nintendo') 'B goes back to the same game'
  Check ((Pad 'Up') -match ': Super Nintendo, 2$|: .*, \d+$') 'up leaves the grid'; Check ((Pad 'Down') -match '^Library: \w+ Test, ') 'down comes back'
  Check ((Pad 'Rb') -eq 'Emulators: Install RetroArch') 'RB opens the emulators'; $seen = @(); 1..13 | ForEach-Object { $seen += Pad 'Down' }; Check (@($seen | Select-Object -Unique).Count -eq 13) 'down stops at every emulator'; Check ($seen -contains 'Emulators: Official page of DuckStation') 'DuckStation is only a link'
  Check ((Pad 'Rb') -eq 'Settings: Add a folder') 'RB opens the settings'; $now = Pad 'Down Down Down'; Check ($now -eq 'Settings: Super Nintendo games play in RetroArch (Snes9x)') "down goes row by row ($now)"; $now = Pad 'A Down A'; Check ($now -match 'Super Nintendo games play in RetroArch \((?!Snes9x)') "the core of a console can be changed, and the focus stays ($now)"
  Check ((Pad 'Start') -eq '[sheet] Settings: Full screen') 'Start opens the menu'; [void](Pad 'B'); Check ((Pad 'Rb') -like 'Home: Play *') 'RB goes round to home'
  Click 'Settings'; Click 'Animations'; Click 'Start games in full screen'; Check (Stop-App) 'it closes from the settings'

  $s = Get-Content "$data\library.json" -Raw | ConvertFrom-Json; Check (@($s.games | Where-Object favourite).title -eq 'Beta Test') 'the favourite is remembered'; Check ($s.engines.snes -and $s.engines.snes -ne 'retroarch:snes9x') 'the core is remembered'; Check (-not $s.options.fullscreen -and $s.options.motion -eq $false) 'the switches are remembered'
  # Details: made up here, as if they had been looked up before. Nothing is asked online.
  $n = @{}; $at = 0; foreach ($g in $s.games) { $n[$g.id] = @{ list = @{ genre = @('Puzzle', 'Racing')[$at++ % 2]; released = '1994-03-18'; players = '2'; developer = 'Moth Works' }; how = $(if ($g.title -eq 'Beta Test') { 'title' } else { 'sum' }); entry = "$($g.title) (Europe)" } }; $id = ($s.games | Where-Object title -eq 'Alpha Test').id; $n[$id].list.genre = 'Strategy'; [IO.File]::WriteAllText("$data\details.json", ($n | ConvertTo-Json -Depth 5))
  Start-App; Click 'Library'; Click 'Alpha Test, Super Nintendo'; Check (Wait-For '18 March 1994') 'details are on the page, without internet'; Check ((Names) -contains 'Moth Works') 'who made it'; Check (-not ((Names) -like 'Found by name only*')) 'a sure match needs no warning'
  Click 'Edit details'; Click 'Genre: Strategy'; $e = $win.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition $A::ControlTypeProperty, ([Windows.Automation.ControlType]::Edit))) | Select-Object -Last 1; $e.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Gardening'); Click 'Save'; Check (Wait-For 'Genre: Gardening*(yours)') 'a detail can be changed by hand'; [void](Pad 'B B')
  Click 'Beta Test, Super Nintendo'; Check (Wait-For 'Found by name only*') 'a guess says that it is one'; Click "That's the one"; Start-Sleep -Milliseconds 400; Check (-not ((Names) -like 'Found by name only*')) 'until the user says it is right'; [void](Pad 'B')
  Click 'Filter'; Click 'Genre'; Check (Wait-For 'Gardening  (1)') 'the filter knows the edit'; Click 'Gardening  (1)'; Start-Sleep -Milliseconds 500; Check ((Names) -contains 'Alpha Test, Super Nintendo' -and (Names) -notcontains 'Beta Test, Super Nintendo') 'and shows only that game'; Check (Stop-App) 'it closes from the library'
  $n = Get-Content "$data\details.json" -Raw | ConvertFrom-Json; Check ($n.$id.own.genre -eq 'Gardening' -and $n.$id.list.genre -eq 'Strategy') 'the edit is kept beside what was looked up'; Start-App; Click 'Library'; Click 'Alpha Test, Super Nintendo'; Check (Wait-For 'Gardening*') 'and is still there next time'; Check (Stop-App) 'it closes from a game page'; $s = Get-Content "$data\library.json" -Raw | ConvertFrom-Json

  # An emulator that's there but has no BIOS: a small Windows program with the right name plays its part.
  New-Item -ItemType Directory "$data\Emulators\pcsx2" | Out-Null; Copy-Item "$env:SystemRoot\System32\where.exe" "$data\Emulators\pcsx2\pcsx2-qt.exe"; Set-Content "$data\Emulators\pcsx2\portable.txt" ''
  $s.emulators = @(@{ id = 'pcsx2'; exe = "$data\Emulators\pcsx2\pcsx2-qt.exe"; version = '2.0'; managed = $true }); [IO.File]::WriteAllText("$data\library.json", ($s | ConvertTo-Json -Depth 6))
  $x = New-Object byte[] 40000; [Text.Encoding]::ASCII.GetBytes('NCSD').CopyTo($x, 256); $x[288] = 32; [Text.Encoding]::ASCII.GetBytes('NCCH').CopyTo($x, 16640); New-Item -ItemType Directory "$dir\games\3DS" | Out-Null; [IO.File]::WriteAllBytes("$dir\games\3DS\Zeta Test.3ds", $x); $before = Get-ChildItem -Recurse -File "$dir\games" | Get-FileHash | ForEach-Object { $_.Path + $_.Hash }
  Start-App; Check (Wait-For 'Found 1 new game.*') 'a 3DS game is found'; Click 'Library'; Click 'Zeta Test, Nintendo 3DS'; Click 'Play Zeta Test'; Check (Wait-For '*encrypted*') 'an encrypted copy is only explained'; [void](Pad 'B B'); Click 'Delta Test, PlayStation 2'; Click 'Play Delta Test'; Check (Wait-For 'PCSX2 needs the BIOS of a PlayStation 2.') 'a missing BIOS is explained'; Click 'Start anyway'; Check (Wait-For 'PCSX2 closed *') 'an emulator that closes at once gives a message'
  Remove-Item "$dir\games\PS2\Delta Test (Europe).iso"; $before = @($before | Where-Object { $_ -notlike '*Delta Test*' }); [void](Pad 'B'); Click 'Settings'; Click 'Scan again'; Start-Sleep 1; Check ((Names) -notcontains 'Something went wrong') 'a lost file is no trouble'; Check (Stop-App) 'it closes at the end'
  Check (-not (Compare-Object $before (Get-ChildItem -Recurse -File "$dir\games" | Get-FileHash | ForEach-Object { $_.Path + $_.Hash }))) 'no game file was changed'; Check (-not (Get-Content "$data\errors.log" -ErrorAction SilentlyContinue )) 'no other errors were written down'
} catch { $script:bad++; Say "$_ $($_.InvocationInfo.PositionMessage)" } finally {
  if ($app -and -not $app.HasExited) { $app.Kill(); $app.WaitForExit() }; Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue; Say "$good interface checks passed, $bad failed"
}
