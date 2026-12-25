# Builds MouseMan.exe with the C# compiler that is part of Windows. Nothing to install.
#   .\build.ps1          build the app
#   .\build.ps1 -Test    build it and run the tests
param([switch]$Test)
$ErrorActionPreference = 'Stop'

$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = "$PSScriptRoot\build"
New-Item -ItemType Directory -Force $out | Out-Null

$common = @(
    '/nologo', '/platform:x64', '/optimize+', '/warn:4', '/codepage:65001'
    "/lib:$net\WPF"
    '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', "/r:$net\System.Xaml.dll"
    "/res:$PSScriptRoot\src\Main.xaml,Main.xaml"
    "/res:$PSScriptRoot\src\Pixels.txt,Pixels.txt"
    "/win32icon:$PSScriptRoot\src\app.ico"
    "/win32manifest:$PSScriptRoot\src\app.manifest"
)

& "$net\csc.exe" $common /target:winexe "/out:$out\MouseMan.exe" "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { throw 'Build failed. If MouseMan is open, close it and try again.' }
Copy-Item "$PSScriptRoot\src\app.config" "$out\MouseMan.exe.config"
Write-Host "Built $out\MouseMan.exe"

if ($Test) {
    & "$net\csc.exe" $common /target:exe /main:MouseMan.Tests "/res:$PSScriptRoot\tests\poster-art.png,poster-art.png" "/out:$out\MouseManTests.exe" "$PSScriptRoot\src\*.cs" "$PSScriptRoot\tests\*.cs"
    if ($LASTEXITCODE) { throw 'Building the tests failed.' }
    Copy-Item "$PSScriptRoot\src\app.config" "$out\MouseManTests.exe.config"
    & "$out\MouseManTests.exe"
    if ($LASTEXITCODE) { throw 'Some tests failed.' }
}
