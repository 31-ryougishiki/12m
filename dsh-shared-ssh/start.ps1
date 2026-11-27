param([int]$Port = 3187, [switch]$NoOpen)
$ErrorActionPreference = 'Stop'
$npmCache = (npm config get cache).Trim()
$manifest = Get-ChildItem -Path (Join-Path $npmCache '_npx/*/node_modules/@deepseek-ai/dsh/package.json') -ErrorAction SilentlyContinue |
    Where-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).version -eq '0.2.1-rc.2' } |
    Select-Object -First 1
$webArgs = @('web', '--host', '127.0.0.1', '--port', "$Port")
if ($NoOpen) { $webArgs += '--no-open' }
if ($manifest) { node (Join-Path $manifest.Directory.FullName 'lib/bin.js') @webArgs }
else { npx --yes --registry=https://registry.npmjs.org @deepseek-ai/dsh@0.2.1-rc.2 @webArgs }
exit $LASTEXITCODE
