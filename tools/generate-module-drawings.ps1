param(
    [Parameter(Mandatory=$true)][string]$TopicId,
    [ValidateRange(1,6)][int]$Concurrency = 4,
    [string[]]$ModuleId,
    [ValidateLength(1,500)][string]$Focus,
    [switch]$Live
)
$ErrorActionPreference = 'Stop'
if (!$Live) { throw 'Pass -Live to call the configured model for this topic.' }
if ($Focus -and @($ModuleId).Count -ne 1) { throw 'Review focus requires a single module ID.' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$run = Join-Path $root ('artifacts/module-drawings/' + [Guid]::NewGuid().ToString('N'))
$bin = Join-Path $run 'bin'
$hostAssembly = Join-Path $bin 'ElymsPet.exe'
& (Join-Path $root 'build.ps1') -Out $hostAssembly
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$runner = Join-Path $bin 'GenerateModuleDrawings.exe'
$parameters = @('/nologo','/codepage:65001',('/out:' + $runner),('/reference:' + $hostAssembly),(Join-Path $PSScriptRoot 'GenerateModuleDrawings.cs'))
& $compiler @parameters
if ($LASTEXITCODE -ne 0) { throw 'Module drawing runner compilation failed.' }
$gallery = Join-Path $run 'gallery'
$runArguments = @($TopicId, $gallery, $Concurrency)
if ($ModuleId) { $runArguments += ($ModuleId -join ',') }
if ($Focus) { $runArguments += $Focus }
& $runner @runArguments
$result = $LASTEXITCODE
Write-Output (Join-Path $gallery 'index.html')
if ($result -ne 0) { throw 'Some modules failed. See the per-module results above.' }
