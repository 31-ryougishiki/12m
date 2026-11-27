param(
    [string]$Out = 'artifacts/code-visualization-comparison/roslyn/relations.json',
    [string]$SourceRoot = ''
)
$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if ([string]::IsNullOrWhiteSpace($SourceRoot)) {
    $SourceRoot = $repositoryRoot
} elseif (![System.IO.Path]::IsPathRooted($SourceRoot)) {
    $SourceRoot = Join-Path $repositoryRoot $SourceRoot
}
$SourceRoot = [System.IO.Path]::GetFullPath($SourceRoot)
if (![System.IO.Path]::IsPathRooted($Out)) {
    $Out = Join-Path $repositoryRoot $Out
}
$Out = [System.IO.Path]::GetFullPath($Out)
$workingRoot = Join-Path $repositoryRoot 'artifacts/code-visualization-comparison/roslyn'
$packageRoot = Join-Path $workingRoot 'packages'
$binaryRoot = Join-Path $workingRoot 'bin'
New-Item -ItemType Directory -Force -Path $packageRoot, $binaryRoot | Out-Null

# Roslyn 2.10 runs on Framework and supports the project's C# 5 syntax.
$packageVersion = '2.10.0'
$packageName = 'microsoft.net.compilers.' + $packageVersion
$packageZip = Join-Path $packageRoot ($packageName + '.zip')
$packagePath = Join-Path $packageRoot $packageName
$packageHash = '854D162CBE3C90100922C970BA593631F2D106F7B757A99425D50DC5CDAFBDC0'
if (!(Test-Path -LiteralPath $packageZip)) {
    $downloadPath = $packageZip + '.download'
    $originalProtocol = [System.Net.ServicePointManager]::SecurityProtocol
    try {
        [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
        $downloadUrl = 'https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers/' + $packageVersion + '/' + $packageName + '.nupkg'
        Invoke-WebRequest -UseBasicParsing -Uri $downloadUrl -OutFile $downloadPath -TimeoutSec 60
        if ((Get-FileHash -LiteralPath $downloadPath -Algorithm SHA256).Hash -ne $packageHash) {
            throw 'Downloaded Roslyn package hash does not match.'
        }
        Move-Item -LiteralPath $downloadPath -Destination $packageZip -Force
    } finally {
        [System.Net.ServicePointManager]::SecurityProtocol = $originalProtocol
    }
}
if ((Get-FileHash -LiteralPath $packageZip -Algorithm SHA256).Hash -ne $packageHash) {
    throw 'Cached Roslyn package hash does not match.'
}
Expand-Archive -LiteralPath $packageZip -DestinationPath $packagePath -Force
$roslynTools = Join-Path $packagePath 'tools'
Get-ChildItem -LiteralPath $roslynTools -Filter '*.dll' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $binaryRoot -Force
}

$frameworkRoot = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $frameworkRoot 'csc.exe'
$extractor = Join-Path $binaryRoot 'ExtractRelations.exe'
$compilerArguments = @(
    '/nologo', '/target:exe', '/langversion:5', '/utf8output', '/codepage:65001',
    ('/out:' + $extractor),
    '/reference:System.Core.dll', '/reference:System.Runtime.Serialization.dll',
    ('/reference:' + (Join-Path $frameworkRoot 'System.Runtime.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Threading.Tasks.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Text.Encoding.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.IO.dll')),
    ('/reference:' + (Join-Path $binaryRoot 'Microsoft.CodeAnalysis.dll')),
    ('/reference:' + (Join-Path $binaryRoot 'Microsoft.CodeAnalysis.CSharp.dll')),
    ('/reference:' + (Join-Path $binaryRoot 'System.Collections.Immutable.dll')),
    (Join-Path $PSScriptRoot 'ExtractRelations.cs')
)
& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw 'Roslyn extractor compilation failed.'
}

# Take the host framework and vendor references from the actual build entry point.
$buildScript = [System.IO.File]::ReadAllText((Join-Path $repositoryRoot 'build.ps1'))
$referenceMatch = [regex]::Match($buildScript, '\$refs\s*=\s*@\(([^)]*)\)')
if (!$referenceMatch.Success) {
    throw 'Cannot locate the host reference list in build.ps1.'
}
$references = @((Join-Path $frameworkRoot 'mscorlib.dll'))
# Framework csc.exe loads csc.rsp implicitly, including System.Xml.dll.
foreach ($responseLine in [System.IO.File]::ReadAllLines((Join-Path $frameworkRoot 'csc.rsp'))) {
    $responseMatch = [regex]::Match($responseLine, '^\s*/r:(.+)\s*$')
    if ($responseMatch.Success) {
        $references += Join-Path $frameworkRoot $responseMatch.Groups[1].Value.Trim()
    }
}
foreach ($nameMatch in [regex]::Matches($referenceMatch.Groups[1].Value, "'([^']+)'")) {
    $references += Join-Path $frameworkRoot $nameMatch.Groups[1].Value
}
foreach ($vendorMatch in [regex]::Matches($buildScript, "'/reference:(vendor[^']+)'")) {
    $references += Join-Path $repositoryRoot $vendorMatch.Groups[1].Value
}
foreach ($reference in $references) {
    if (!(Test-Path -LiteralPath $reference)) {
        throw ('Host reference is missing: ' + $reference)
    }
}
$referenceManifest = Join-Path $workingRoot 'references.txt'
$references = @($references | Select-Object -Unique)
[System.IO.File]::WriteAllLines($referenceManifest, $references, (New-Object System.Text.UTF8Encoding($false)))
& $extractor $SourceRoot $referenceManifest $Out
if ($LASTEXITCODE -ne 0) {
    throw 'Semantic extraction failed.'
}
Write-Output $Out
