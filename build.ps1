# Builds RK71 Studio with the C# compiler that is part of Windows. Nothing has to be installed.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $net 'csc.exe'
if (-not (Test-Path $csc)) { throw 'The .NET Framework 4.8 compiler was not found. It is part of 64-bit Windows 10 and 11.' }
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

$core = 'Hid', 'Protocol', 'Keys', 'Model', 'Soft', 'Engine', 'Store' | ForEach-Object { Join-Path $root "src\$_.cs" }
& $csc /nologo /warn:4 "/r:$(Join-Path $net 'System.Web.Extensions.dll')" "/out:$out\Tests.exe" (Join-Path $root 'tests\Tests.cs') $core
if ($LASTEXITCODE) { throw 'The tests did not compile.' }
& "$out\Tests.exe" (Join-Path $root 'tests')
if ($LASTEXITCODE) { throw 'Tests failed.' }

$refs = 'WPF\PresentationFramework.dll', 'WPF\PresentationCore.dll', 'WPF\WindowsBase.dll', 'WPF\UIAutomationTypes.dll', 'WPF\UIAutomationProvider.dll', 'System.Xaml.dll', 'System.Web.Extensions.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll', 'Microsoft.CSharp.dll', 'System.Core.dll' |
    ForEach-Object { "/r:$(Join-Path $net $_)" }
& $csc /nologo /warn:4 /optimize+ /highentropyva+ /target:winexe /platform:x64 "/out:$out\RK71Studio.exe" "/win32manifest:$root\src\app.manifest" "/win32icon:$root\src\app.ico" "/resource:$root\src\app.ico,app.ico" "/resource:$root\src\Theme.xaml,Theme.xaml" "/resource:$root\THIRD-PARTY-NOTICES.txt,THIRD-PARTY-NOTICES.txt" $refs (Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName)
if ($LASTEXITCODE) { throw 'The app did not compile.' }
Write-Output "Built $out\RK71Studio.exe"
