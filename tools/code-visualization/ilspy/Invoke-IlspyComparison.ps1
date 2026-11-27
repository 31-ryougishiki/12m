param(
    [string]$OutputDirectory = 'artifacts/code-visualization-comparison/ilspy',
    [string]$BrowserPath = ''
)
$ErrorActionPreference = 'Stop'
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (![System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot $OutputDirectory
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts')) + [System.IO.Path]::DirectorySeparatorChar
if (!$OutputDirectory.StartsWith($artifactRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be inside the repository artifacts directory.'
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
$toolVersion = '9.1.0.7988'
$mermaidVersion = '11.4.0'
$cacheDirectory = Join-Path $OutputDirectory 'cache'
New-Item -ItemType Directory -Force -Path $cacheDirectory | Out-Null

function Get-PinnedFile {
    param([string]$Url, [string]$Path, [string]$Sha256)
    if (!(Test-Path -LiteralPath $Path)) {
        $temporaryPath = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.download'
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temporaryPath -TimeoutSec 60
            if ((Get-FileHash -LiteralPath $temporaryPath -Algorithm SHA256).Hash -ne $Sha256) {
                throw ('Downloaded SHA256 mismatch for ' + $Url)
            }
            Move-Item -LiteralPath $temporaryPath -Destination $Path
        }
        finally {
            if (Test-Path -LiteralPath $temporaryPath) {
                Remove-Item -LiteralPath $temporaryPath
            }
        }
    }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Sha256) {
        throw ('Cached SHA256 mismatch for ' + $Path)
    }
}

function Get-SourceFingerprint {
    $sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'src') -Recurse -Filter '*.cs' -File | Sort-Object FullName)
    $lines = @($sourceFiles | ForEach-Object {
        $_.FullName.Substring($repositoryRoot.Length + 1).Replace('\', '/') + ' ' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    })
    $hasher = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $utf8.GetBytes(($lines -join "`n"))
        return [BitConverter]::ToString($hasher.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $hasher.Dispose()
    }
}

$originalSecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol
try {
    [System.Net.ServicePointManager]::SecurityProtocol = $originalSecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12
    $packagePath = Join-Path $cacheDirectory ('ilspycmd-' + $toolVersion + '.zip')
    Get-PinnedFile ('https://api.nuget.org/v3-flatcontainer/ilspycmd/' + $toolVersion + '/ilspycmd.' + $toolVersion + '.nupkg') $packagePath '2B5058F5CCC164C33B7AABF1A5EB0CF3D3A6AF6C145AAF58EFD3ED891443AF7C'
    $toolDirectory = Join-Path $cacheDirectory ('ilspycmd-' + $toolVersion)
    $toolPath = Join-Path $toolDirectory 'tools/net8.0/any/ilspycmd.dll'
    if (!(Test-Path -LiteralPath $toolPath)) {
        Expand-Archive -LiteralPath $packagePath -DestinationPath $toolDirectory -Force
    }
    if (!(Test-Path -LiteralPath $toolPath)) {
        throw 'Pinned ILSpy package does not contain its expected executable.'
    }
    Get-PinnedFile ('https://cdn.jsdelivr.net/npm/mermaid@' + $mermaidVersion + '/dist/mermaid.min.js') (Join-Path $OutputDirectory 'mermaid.min.js') '1BCA2E3C09F0E33CCC6E701E9C79D5CFA87D5E929B35D3A4AEA4E1EC069DC87B'
    Get-PinnedFile ('https://cdn.jsdelivr.net/npm/mermaid@' + $mermaidVersion + '/LICENSE') (Join-Path $OutputDirectory 'Mermaid-LICENSE.txt') 'EC9FB67DCB25ECCC416ED56E1AAB819222C805A2A4BFE4CB19E7556BF2FFDE80'
    Get-PinnedFile 'https://raw.githubusercontent.com/icsharpcode/ILSpy/03b7444943e720b3134d296c0c8dd3876f8ea4ce/LICENSE' (Join-Path $OutputDirectory 'ILSpy-LICENSE.txt') '5527FE802347740DA8EC2B510CFFA4D22939C7F0773AE342A85A2E2B64E4A34B'
}
finally {
    [System.Net.ServicePointManager]::SecurityProtocol = $originalSecurityProtocol
}

$sourceFingerprint = Get-SourceFingerprint
$assemblyPath = Join-Path $OutputDirectory 'build/ElymsPet.exe'
$buildTimer = [System.Diagnostics.Stopwatch]::StartNew()
& (Join-Path $repositoryRoot 'build.ps1') -Out $assemblyPath
$buildTimer.Stop()
if ($sourceFingerprint -ne (Get-SourceFingerprint)) {
    throw 'Source files changed while the assembly was being built. Run the comparison again.'
}
$generationTimer = [System.Diagnostics.Stopwatch]::StartNew()
$typeFilter = '^ElymsPet\.(PetServices|ChatService|MemoryService|DshWorkbench|BiliService|AutonomyService|ArchiveService)$'
& dotnet $toolPath $assemblyPath --generate-diagrammer --generate-diagrammer-include $typeFilter -o $OutputDirectory
if ($LASTEXITCODE -ne 0) {
    throw 'ILSpy diagram generation failed.'
}
$generationTimer.Stop()

$htmlPath = Join-Path $OutputDirectory 'index.html'
$html = [System.IO.File]::ReadAllText($htmlPath)
$remoteScript = 'https://cdn.jsdelivr.net/npm/mermaid@' + $mermaidVersion + '/dist/mermaid.min.js'
if (!$html.Contains('src="' + $remoteScript + '"')) {
    throw 'ILSpy HTML does not reference the expected Mermaid version.'
}
$html = $html.Replace('src="' + $remoteScript + '"', 'src="mermaid.min.js"')
[System.IO.File]::WriteAllText($htmlPath, $html, $utf8)

# Preserve the generated type model. Only select a useful initial type on a fresh open.
$scriptPath = Join-Path $OutputDirectory 'script.js'
$script = [System.IO.File]::ReadAllText($scriptPath)
$restoreGuard = "if (!location.search) return; // assume fresh open and don't try to restore state, preventing inheritance options from being unset"
if (!$script.Contains($restoreGuard)) {
    throw 'ILSpy client script does not contain the expected initial-state guard.'
}
$initialRender = "if (!location.search) { typeSelector.setSelected(['PetServices']); await render(true); return; }"
[System.IO.File]::WriteAllText($scriptPath, $script.Replace($restoreGuard, $initialRender), $utf8)

$modelMatch = [regex]::Match($html, '(?s)<script id="model" type="application/json">(.*?)</script>')
if (!$modelMatch.Success) {
    throw 'Generated HTML does not contain the ILSpy type model.'
}
$model = $modelMatch.Groups[1].Value | ConvertFrom-Json
$types = @($model.TypesByNamespace.ElymsPet.PSObject.Properties)
$serviceTypes = @($types.Name | Where-Object { $_ -ne 'PetServices' })
$members = @()
$relations = @()
foreach ($type in $types) {
    foreach ($line in ($type.Value.Body -split "`n")) {
        $member = [regex]::Match($line, '^\s*(?<visibility>[+~-])(?<target>\w+)\s+(?<name>\w+)\s*$')
        if ($member.Success -and $serviceTypes -contains $member.Groups['target'].Value) {
            $members += [ordered]@{
                owner = $type.Name
                name = $member.Groups['name'].Value
                target = $member.Groups['target'].Value
                kind = 'member-reference'
                visibility = $member.Groups['visibility'].Value
                sourceLine = $null
            }
        }
    }
    foreach ($kind in @('HasOne', 'HasMany', 'BaseType', 'Interfaces')) {
        $relationProperty = $type.Value.PSObject.Properties[$kind]
        if ($null -eq $relationProperty) {
            continue
        }
        foreach ($relation in $relationProperty.Value.PSObject.Properties) {
            $target = $relation.Value
            $label = $relation.Name
            if ($kind -eq 'Interfaces' -or $kind -eq 'BaseType') {
                $target = $relation.Name
                $label = $null
            }
            $relations += [ordered]@{ owner = $type.Name; target = $target; kind = $kind; label = $label; sourceLine = $null }
        }
    }
}
$rootMembers = @($members | Where-Object { $_.owner -eq 'PetServices' })
if ($types.Count -ne 7 -or $rootMembers.Count -ne 6) {
    throw 'The selected assembly no longer has the expected seven types and six PetServices service members. Review the comparison scope.'
}
$sourcePath = Join-Path $repositoryRoot 'src/PetServices.cs'
$summary = [ordered]@{
    schemaVersion = 1
    tool = [ordered]@{ name = 'ilspycmd'; version = $toolVersion; mermaidVersion = $mermaidVersion }
    generatedAt = [DateTime]::UtcNow.ToString('o')
    input = [ordered]@{
        assemblyPath = $assemblyPath
        assemblySha256 = (Get-FileHash -LiteralPath $assemblyPath -Algorithm SHA256).Hash.ToLowerInvariant()
        sourcePath = 'src/PetServices.cs'
        sourceSha256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
        allSourceFingerprint = $sourceFingerprint
        freshlyBuilt = $true
    }
    types = @($types.Name)
    members = @($members)
    relations = @($relations)
    metrics = [ordered]@{
        typeCount = $types.Count
        serviceMemberReferenceCount = $rootMembers.Count
        explicitServiceRelationCount = @($relations | Where-Object { $serviceTypes -contains $_.target }).Count
        creationRelationCount = @($relations | Where-Object { $_.kind -eq 'Creates' }).Count
        buildMilliseconds = $buildTimer.ElapsedMilliseconds
        generationMilliseconds = $generationTimer.ElapsedMilliseconds
    }
    interpretation = @(
        'Service-typed fields occur in class member text. A field alone does not establish where its value was created.',
        'relations contains only the explicit edges emitted by the original ILSpy model.',
        'Constructor calls and source locations are outside this diagrammer output.'
    )
    validation = [ordered]@{ offlineAssets = $true; svgRendered = $false; browser = $null; defaultTypes = @('PetServices'); renderedCases = @() }
}

if ($BrowserPath -eq '') {
    $browserCandidates = @(
        (Join-Path ${env:ProgramFiles} 'Google/Chrome/Application/chrome.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft/Edge/Application/msedge.exe')
    )
    $BrowserPath = $browserCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if ($BrowserPath) {
    $validationDirectory = Join-Path $OutputDirectory 'validation'
    New-Item -ItemType Directory -Force -Path $validationDirectory | Out-Null
    $url = ([System.Uri]$htmlPath).AbsoluteUri
    $renderCases = @(
        @{ name = 'default'; types = @('PetServices'); url = $url },
        @{ name = 'all-types'; types = @($types.Name); url = $url + '?d=LR&t=' + ($types.Name -join '-') }
    )
    foreach ($renderCase in $renderCases) {
        $profileDirectory = Join-Path $validationDirectory ('profile-' + [Guid]::NewGuid().ToString('N'))
        $domPath = Join-Path $validationDirectory ($renderCase.name + '.html')
        $errorPath = Join-Path $validationDirectory ($renderCase.name + '-stderr.txt')
        $imagePath = Join-Path $validationDirectory ($renderCase.name + '.png')
        $browserArguments = @(
            '--headless', '--disable-gpu', '--disable-background-networking', '--disable-extensions', '--no-first-run',
            '"--host-resolver-rules=MAP * ~NOTFOUND"', ('"--user-data-dir=' + $profileDirectory + '"'),
            '--virtual-time-budget=6000', '--window-size=1440,1000', ('"--screenshot=' + $imagePath + '"'), '--dump-dom', ('"' + $renderCase.url + '"')
        )
        $browserStartInfo = New-Object System.Diagnostics.ProcessStartInfo
        $browserStartInfo.FileName = $BrowserPath
        $browserStartInfo.Arguments = $browserArguments -join ' '
        $browserStartInfo.UseShellExecute = $false
        $browserStartInfo.CreateNoWindow = $true
        $browserStartInfo.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
        $browserStartInfo.RedirectStandardOutput = $true
        $browserStartInfo.RedirectStandardError = $true
        $browserProcess = New-Object System.Diagnostics.Process
        $browserProcess.StartInfo = $browserStartInfo
        try {
            if (!$browserProcess.Start()) {
                throw 'Headless browser did not start.'
            }
            # Drain both pipes concurrently so a large SVG cannot block browser exit.
            $domRead = $browserProcess.StandardOutput.ReadToEndAsync()
            $errorRead = $browserProcess.StandardError.ReadToEndAsync()
            if (!$browserProcess.WaitForExit(30000)) {
                $browserProcess.Kill()
                throw 'Headless browser did not finish within thirty seconds.'
            }
            $browserProcess.WaitForExit()
            $dom = $domRead.GetAwaiter().GetResult()
            [System.IO.File]::WriteAllText($domPath, $dom, $utf8)
            [System.IO.File]::WriteAllText($errorPath, $errorRead.GetAwaiter().GetResult(), $utf8)
            if ($browserProcess.ExitCode -ne 0) {
                throw ('Headless browser failed. Inspect ' + $errorPath)
            }
        }
        finally {
            $browserProcess.Dispose()
        }
        $outputStart = $dom.IndexOf('<div id="output"', [System.StringComparison]::Ordinal)
        $svg = [regex]::Match($dom.Substring([Math]::Max(0, $outputStart)), '(?s)<svg\b.*?</svg>')
        foreach ($typeName in $renderCase.types) {
            if (!$svg.Success -or !$svg.Value.Contains('classId-' + $typeName + '-')) {
                throw ('The browser did not render type ' + $typeName + '. Inspect ' + $domPath)
            }
        }
        $summary.validation.renderedCases += [ordered]@{ name = $renderCase.name; types = @($renderCase.types); screenshot = 'validation/' + $renderCase.name + '.png' }
    }
    $summary.validation.svgRendered = $true
    $summary.validation.browser = [System.IO.Path]::GetFileName($BrowserPath)
}
[System.IO.File]::WriteAllText((Join-Path $OutputDirectory 'summary.json'), ($summary | ConvertTo-Json -Depth 12), $utf8)
Write-Output ('ILSpy comparison generated at ' + $htmlPath)
Write-Output ($summary.metrics | ConvertTo-Json -Compress)
