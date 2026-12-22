# Builds build\Pulsar.exe. With -Test it also builds and runs the tests.
# Needs Visual Studio or its free Build Tools. The finished app needs nothing extra on Windows 10 and 11.
param([switch]$Test, [switch]$TestOnly)
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot; $out = "$here\build"; New-Item -ItemType Directory -Force $out | Out-Null
$version = (Get-Content "$here\release.json" -Raw | ConvertFrom-Json).version; if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'release.json has no version like 1.0.0.' }
$csc = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (-not $csc) { throw 'Visual Studio with the C# compiler was not found.' }

# Without the TargetFramework line .NET falls back to old TLS versions.
@"
[assembly: System.Reflection.AssemblyTitle("Pulsar")]
[assembly: System.Reflection.AssemblyProduct("Pulsar")]
[assembly: System.Reflection.AssemblyCompany("Mixutin")]
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
namespace Pulsar { public static class AppInfo { public const string Version = "$version"; } }
"@ | Set-Content "$out\AppInfo.cs" -Encoding utf8

$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib', 'System', 'System.Core', 'Microsoft.CSharp', 'System.Net.Http', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System.Web.Extensions', 'System.Security', 'System.Runtime' | ForEach-Object { "/r:$fw\$_.dll" }
$wpf = @("/r:$fw\System.Xaml.dll", "/r:$fw\System.Xml.dll") + ('PresentationFramework', 'PresentationCore', 'WindowsBase', 'UIAutomationTypes', 'UIAutomationProvider' | ForEach-Object { "/r:$fw\WPF\$_.dll" })
$common = '/nologo', '/noconfig', '/nostdlib+', '/langversion:latest', '/optimize+', '/deterministic+', '/debug-', "/pathmap:$here=pulsar", '/warn:4', '/warnaserror+', '/nowarn:CS1701,CS1702'
$core = 'Systems', 'Detect', 'Newer', 'Library', 'Emulation', 'Install', 'Saves', 'Online', 'Details' | ForEach-Object { "$here\src\$_.cs" }

if (-not $TestOnly) {
  # pulsar.ps is kept in the project, so the Windows SDK is only needed after a change to pulsar.fx.
  if (-not (Test-Path "$here\ui\pulsar.ps") -or (Get-Item "$here\ui\pulsar.fx").LastWriteTime -gt (Get-Item "$here\ui\pulsar.ps").LastWriteTime) {
    $fxc = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\fxc.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1
    if ($fxc) { & $fxc /nologo /T ps_3_0 /E main /O3 /Fo "$here\ui\pulsar.ps" "$here\ui\pulsar.fx"; if ($LASTEXITCODE) { throw 'The pulsar did not compile.' } } else { Write-Warning 'pulsar.fx is newer than pulsar.ps, but fxc from the Windows SDK was not found.' }
  }
  $app = Get-ChildItem "$here\src\ui\*.cs" | ForEach-Object FullName
  & $csc @common @refs @wpf /target:winexe /platform:anycpu "/out:$out\Pulsar.exe" "/win32icon:$here\ui\app.ico" "/win32manifest:$here\app.manifest" "/res:$here\ui\Main.xaml,Main.xaml" "/res:$here\ui\app.ico,app.ico" "/res:$here\ui\pulsar.ps,pulsar.ps" @core @app "$out\AppInfo.cs"
  if ($LASTEXITCODE) { throw 'The app did not build.' }
  "Built $out\Pulsar.exe $version ($((Get-Item "$out\Pulsar.exe").Length) bytes)"
}
if ($Test -or $TestOnly) {
  & $csc @common @refs @wpf /target:exe "/out:$out\Tests.exe" @core "$here\test\Tests.cs" "$out\AppInfo.cs"; if ($LASTEXITCODE) { throw 'The tests did not build.' }
  & "$out\Tests.exe"; if ($LASTEXITCODE) { throw 'Tests failed.' }
}
