param([switch]$Test, [switch]$CheckClient)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$refs = @('System.Management','System.Web.Extensions','System.Security','Microsoft.CSharp','System.Xaml') | ForEach-Object { "/r:$framework\$_.dll" }
$refs += @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { "/r:$framework\WPF\$_.dll" }
New-Item -Path dist -ItemType Directory -Force | Out-Null
$common = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/resource:src\Main.xaml,Main.xaml') + $refs + @('src\*.cs')
& .\src\Icon.ps1
& $compiler /target:winexe /win32icon:dist\duo.ico /out:dist\ChatGPT-Duo.exe @common
if ($LASTEXITCODE) { throw '编译失败' }
if ($Test -or $CheckClient) {
    & $compiler /target:exe /main:Duo.Tests /out:dist\Tests.exe @common tests\Tests.cs
    if ($LASTEXITCODE) { throw '测试编译失败' }
    if ($CheckClient) { & .\dist\Tests.exe --client } else { & .\dist\Tests.exe }
    if ($LASTEXITCODE) { throw '测试未通过' }
}
