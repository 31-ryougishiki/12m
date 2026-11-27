param(
    [string]$Out = 'artifacts/code-visualization-comparison/mermaid',
    [string]$MermaidScript = ''
)
$ErrorActionPreference = 'Stop'
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (![System.IO.Path]::IsPathRooted($Out)) {
    $Out = Join-Path $repositoryRoot $Out
}
$Out = [System.IO.Path]::GetFullPath($Out)
$sourceFile = 'src/PetServices.cs'
$sourcePath = Join-Path $repositoryRoot $sourceFile
$sourceLines = [System.IO.File]::ReadAllLines($sourcePath, [System.Text.Encoding]::UTF8)
$diagram = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PetServices.mmd'), [System.Text.Encoding]::UTF8)
$edges = @()
$nodes = @([ordered]@{Id = 'PetServices'; Label = 'PetServices'; Field = ''})
$edgePattern = 'PetServices -->\|"创建 · L(?<line>\d+)(?:-L(?<end>\d+))?"\| (?<target>\w+)'
foreach ($edge in [regex]::Matches($diagram, $edgePattern)) {
    $line = [int]$edge.Groups['line'].Value
    $endLine = $line
    if ($edge.Groups['end'].Success) {
        $endLine = [int]$edge.Groups['end'].Value
    }
    $target = $edge.Groups['target'].Value
    if ($line -lt 1 -or $endLine -lt $line -or $endLine -gt $sourceLines.Length) {
        throw ('Invalid source range for ' + $target)
    }
    $assignment = [regex]::Match($sourceLines[$line - 1], '^\s*(?<field>\w+)\s*=\s*new\s+(?<type>\w+)\s*\(')
    if (!$assignment.Success -or $assignment.Groups['type'].Value -cne $target) {
        throw ('Source anchor changed for ' + $target + ' at line ' + $line + '. Review PetServices.mmd.')
    }
    $field = $assignment.Groups['field'].Value
    $expectedNode = $target + '["' + $target + '<br/>' + $field + '"]'
    if (!$diagram.Contains($expectedNode)) {
        throw ('Diagram field label changed for ' + $target + '. Review PetServices.mmd.')
    }
    $nodes += [ordered]@{Id = $target; Label = $target; Field = $field}
    $edges += [ordered]@{
        From = 'PetServices'; To = $target; Kind = 'creates'; Field = $field
        File = $sourceFile; Line = $line; EndLine = $endLine
        Excerpt = ($sourceLines[($line - 1)..($endLine - 1)] -join "`n")
        SourceKind = 'manual'
    }
}
if ($edges.Count -ne 6 -or @($edges.To | Select-Object -Unique).Count -ne 6) {
    throw 'The comparison diagram must contain six distinct service creation edges.'
}
$result = [ordered]@{
    Tool = 'Mermaid'; Mode = 'hand-authored'; RendererVersion = '11.4.0'
    SourceFile = $sourceFile
    SourceSha256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Nodes = $nodes; Edges = $edges
    Validation = [ordered]@{AnchorCheckPassed = $true; EdgeCount = $edges.Count}
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$assets = @(
    @{Name = 'mermaid.min.js'; Hash = '1bca2e3c09f0e33ccc6e701e9c79d5cfa87d5e929b35d3a4aea4e1ec069dc87b'; Url = 'https://cdn.jsdelivr.net/npm/mermaid@11.4.0/dist/mermaid.min.js'},
    @{Name = 'Mermaid-LICENSE.txt'; Hash = 'ec9fb67dcb25eccc416ed56e1aab819222c805a2a4bfe4cb19e7556bf2ffde80'; Url = 'https://cdn.jsdelivr.net/npm/mermaid@11.4.0/LICENSE'}
)
foreach ($asset in $assets) {
    $assetPath = Join-Path $Out $asset.Name
    if (!(Test-Path -LiteralPath $assetPath)) {
        $candidate = Join-Path $repositoryRoot ('artifacts/code-visualization-survey/services/' + $asset.Name)
        if ($asset.Name -eq 'mermaid.min.js' -and $MermaidScript -ne '') {
            $candidate = [System.IO.Path]::GetFullPath($MermaidScript)
        }
        if (Test-Path -LiteralPath $candidate) {
            Copy-Item -LiteralPath $candidate -Destination $assetPath
        } else {
            Invoke-WebRequest -UseBasicParsing -Uri $asset.Url -OutFile $assetPath -TimeoutSec 60
        }
    }
    if ((Get-FileHash -LiteralPath $assetPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $asset.Hash) {
        throw ('Pinned Mermaid asset hash does not match: ' + $assetPath)
    }
}
$utf8 = New-Object System.Text.UTF8Encoding($false)
$resultJson = ConvertTo-Json -InputObject $result -Depth 8
[System.IO.File]::WriteAllText((Join-Path $Out 'result.json'), $resultJson, $utf8)
[System.IO.File]::WriteAllText((Join-Path $Out 'graph.mmd'), $diagram, $utf8)
$pageData = [ordered]@{Result = $result; Source = $sourceLines; Diagram = $diagram}
$pageJson = (ConvertTo-Json -InputObject $pageData -Depth 9).Replace('<', '\u003c').Replace('>', '\u003e').Replace('&', '\u0026')
$template = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'viewer.html'), [System.Text.Encoding]::UTF8)
[System.IO.File]::WriteAllText((Join-Path $Out 'index.html'), $template.Replace('@@DATA@@', $pageJson), $utf8)
foreach ($name in @('viewer.js', 'viewer.css')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $Out $name) -Force
}
Write-Output (Join-Path $Out 'index.html')
