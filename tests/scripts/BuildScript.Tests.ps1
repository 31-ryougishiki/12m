param([string]$RunRoot = '')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$artifactsRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts'))
if ([string]::IsNullOrEmpty($RunRoot)) {
    $RunRoot = Join-Path $artifactsRoot 'script-tests'
} elseif (![System.IO.Path]::IsPathRooted($RunRoot)) {
    $RunRoot = Join-Path $repoRoot $RunRoot
}
$RunRoot = [System.IO.Path]::GetFullPath($RunRoot)
if ($RunRoot -ne $artifactsRoot -and !$RunRoot.StartsWith($artifactsRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Script test output must stay under the repository artifacts directory.'
}
$testRoot = Join-Path $RunRoot ([guid]::NewGuid().ToString('N'))
$caller = Join-Path $testRoot '外部 工作目录'
New-Item -ItemType Directory -Path $caller -Force | Out-Null

function Test-Result([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
    Write-Output ('PASS ' + $Message)
}

function Invoke-BuildCheck([string]$ScriptPath, [string]$Output, [string]$ExpectedOutput, [bool]$ShouldFail) {
    $processDirectory = [System.Environment]::CurrentDirectory
    Push-Location -LiteralPath $caller
    try {
        # PowerShell's location and the process directory can differ. Exercise both.
        [System.Environment]::CurrentDirectory = $caller
        $failure = $null
        try {
            & $ScriptPath -Out $Output
        } catch {
            $failure = $_
        }
        $label = if ($ShouldFail) { 'compiler failure' } else { 'successful build' }
        Test-Result ((Get-Location).Path -eq $caller) ($label + ' preserves the caller location')
        if ($ShouldFail) {
            Test-Result ($null -ne $failure -and $failure.Exception.Message -eq 'Compilation failed') 'invalid source reports the compiler failure'
            Test-Result (!(Test-Path -LiteralPath $ExpectedOutput)) 'failed compilation produces no executable'
            Test-Result (Test-Path -LiteralPath (Split-Path -Parent $ExpectedOutput)) 'failed build resolves relative output against its script root'
        } else {
            if ($null -ne $failure) { throw $failure }
            Test-Result (Test-Path -LiteralPath $ExpectedOutput) 'successful build resolves relative output against its script root'
        }
    } finally {
        [System.Environment]::CurrentDirectory = $processDirectory
        Pop-Location
    }
}

$successOutput = Join-Path $testRoot '成功 构建/ElymsPet.exe'
$relativeOutput = $successOutput.Substring($repoRoot.Length + 1)
Invoke-BuildCheck (Join-Path $repoRoot 'build.ps1') $relativeOutput $successOutput $false

# Only this disposable fixture contains invalid code. Never change repository sources.
$fixture = Join-Path $testRoot '失败 构建夹具'
New-Item -ItemType Directory -Path $fixture -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repoRoot 'build.ps1') -Destination $fixture
foreach ($relative in @('src/app.manifest', 'assets/pet.ico', 'assets/sprites.png', 'assets/mermaid/viewport.js', 'assets/persona/elyms.txt', 'vendor/qrcoder/QRCoder.dll', 'vendor/msagl/Microsoft.Msagl.dll','vendor/mermaid/mermaid-11.4.0.min.js','vendor/mermaid/Mermaid-LICENSE.txt')) {
    $target = Join-Path $fixture $relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot $relative) -Destination $target
}
[System.IO.File]::WriteAllText((Join-Path $fixture 'src/Invalid.cs'), 'public class Invalid { this is not valid C# }', (New-Object System.Text.UTF8Encoding($false)))
$failedRelativeOutput = 'artifacts/输出 目录/ElymsPet.exe'
Invoke-BuildCheck (Join-Path $fixture 'build.ps1') $failedRelativeOutput (Join-Path $fixture $failedRelativeOutput) $true
Write-Output ('Script test output: ' + $testRoot)
