# Windows x64, Windows PowerShell 5.1 or PowerShell 7. Offline, no installation and no game launch.
[CmdletBinding()]
param([switch]$Test)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess -or $env:OS -ne 'Windows_NT') { throw 'Use an x64 Windows PowerShell process.' }

$finder = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
if (!(Test-Path -LiteralPath $finder)) { throw 'Install Visual Studio Build Tools with MSVC x64/x86 and the Roslyn C# compiler.' }
function Find-VisualTool([string]$Pattern) {
    $tool = & $finder -all -prerelease -products '*' -find $Pattern | Select-Object -First 1
    if (!$tool) { throw "Missing Visual Studio component $Pattern" }
    return $tool
}
function Invoke-Compiler([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program exited with $LASTEXITCODE" }
}

$cl = Find-VisualTool 'VC\Tools\MSVC\**\bin\Hostx64\x64\cl.exe'
$csc = Find-VisualTool 'MSBuild\Current\Bin\Roslyn\csc.exe'
$tools = Split-Path -Parent $cl
$vc = Split-Path (Split-Path (Split-Path $tools))
$lib = Join-Path $vc 'lib\x64'
if (!(Test-Path -LiteralPath "$lib\libvcruntime.lib")) { $lib = Join-Path $vc 'lib\onecore\x64' }
$fx = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$root = Join-Path $PSScriptRoot 'artifacts'
$obj = Join-Path $root 'obj'
$bin = Join-Path $root 'bin'
$exe = Join-Path $bin 'SCRAPSCRAP-W5700.exe'
$native = Join-Path $PSScriptRoot 'src\native'
$launcher = Join-Path $PSScriptRoot 'src\launcher'
foreach ($dir in @($root,$obj,$bin)) {
    $item = [IO.Directory]::CreateDirectory($dir)
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing build directory link $dir" }
}

Push-Location -LiteralPath $obj
try {
    Write-Host "MSVC  $cl"
    Write-Host "C#    $csc"
    Invoke-Compiler "$tools\lib.exe" @('/nologo','/machine:x64',"/def:$native\KernelImports.def",'/out:K32.lib')
    Invoke-Compiler "$tools\ml64.exe" @('/nologo','/c','/FoTransfer.obj',"$native\Transfer.asm")
    Invoke-Compiler $cl @('/nologo','/std:c++17','/c','/O2','/Oi','/GR-','/GS','/WX','/W4','/wd4191','/Zl',
        '/FoWorkPcCB.obj',"$native\WorkPcCB.cpp")
    Invoke-Compiler "$tools\link.exe" @('/nologo','/machine:x64','/nodefaultlib','/dll','/entry:LayerEntry',
        '/dynamicbase','/highentropyva','/nxcompat','/opt:ref','/opt:icf','/incremental:no','/Brepro',
        '/out:W5700.dll','WorkPcCB.obj','Transfer.obj','K32.lib',"$lib\libcmt.lib","$lib\libvcruntime.lib")
    $hash = (Get-FileHash -LiteralPath "$obj\W5700.dll" -Algorithm SHA256).Hash
    [IO.File]::WriteAllText("$obj\Embedded.cs", 'internal static class Embedded { internal const string Sha256 = "' + $hash + '"; }', [Text.Encoding]::ASCII)

    # Target the Windows .NET Framework directly. No NuGet, runtime pack or external DLL at launch.
    $flags = @('/nologo','/noconfig','/nostdlib+','/target:exe','/platform:x64','/langversion:9.0',
        '/codepage:65001','/deterministic+','/optimize+','/debug-','/warnaserror+',
        '/resource:W5700.dll,SCRAPSCRAP.W5700.Native,private','Embedded.cs')
    foreach ($assembly in @('mscorlib','System','System.Core','System.Web.Extensions')) {
        $flags += "/reference:$fx\$assembly.dll"
    }
    foreach ($file in @('Launcher','Native','GameFiles','Deployment','Session','FrameMeter')) {
        $flags += "$launcher\$file.cs"
    }
    Invoke-Compiler $csc ($flags + @('/main:Launcher',"/out:$exe"))
    $digest = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    [IO.File]::WriteAllText("$root\SHA256SUMS.txt", "$digest  SCRAPSCRAP-W5700.exe" + [Environment]::NewLine, [Text.Encoding]::ASCII)
    Write-Host "EXE   $exe"
    Write-Host "SHA   $digest"
    if ($Test) {
        Invoke-Compiler $csc ($flags + @('/main:Tests','/out:Tests.exe',"$PSScriptRoot\tests\Tests.cs"))
        Invoke-Compiler "$obj\Tests.exe" @()
    }
} finally {
    Pop-Location
}
