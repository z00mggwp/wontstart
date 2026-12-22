# Builds with the compiler that is part of every Windows 10 and 11. Nothing has to be installed.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force $out | Out-Null
$core = (Get-ChildItem "$PSScriptRoot\src\*.cs").FullName

function Invoke-Compiler([string[]]$Options) {
    $net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    & "$net\csc.exe" /nologo /utf8output /codepage:65001 /optimize+ /warnaserror+ /platform:anycpu `
        "/lib:$net\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll $Options $core
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}

Invoke-Compiler '/target:exe', "/out:$out\wontstart-cli.exe"
Invoke-Compiler '/target:winexe', '/define:WINDOW', "/win32manifest:$PSScriptRoot\src\app.manifest", "/win32icon:$PSScriptRoot\src\icon.ico", "/resource:$PSScriptRoot\src\style.xaml,style.xaml", "/out:$out\wontstart.exe"
if ($Tests) { Invoke-Compiler '/target:exe', '/main:Tests', "/out:$out\tests.exe", "$PSScriptRoot\tests\Tests.cs" }
