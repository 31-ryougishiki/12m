param()
$ErrorActionPreference = 'Stop'

& (Join-Path $PSScriptRoot 'mermaid/Render.ps1')
& (Join-Path $PSScriptRoot 'ilspy/Invoke-IlspyComparison.ps1')
& (Join-Path $PSScriptRoot 'roslyn/Invoke-Roslyn.ps1')
& python (Join-Path $PSScriptRoot 'render_comparison.py')
if ($LASTEXITCODE -ne 0) {
    throw 'Comparison report generation failed.'
}
