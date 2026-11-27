param()
$ErrorActionPreference = 'Stop'
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$workingRoot = Join-Path $repositoryRoot 'artifacts/code-visualization-comparison/roslyn'
$originalPath = Join-Path $repositoryRoot 'src/PetServices.cs'
$originalHash = (Get-FileHash -LiteralPath $originalPath -Algorithm SHA256).Hash
$baselinePath = Join-Path $workingRoot 'verification-baseline.json'
& (Join-Path $PSScriptRoot 'Invoke-Roslyn.ps1') -Out $baselinePath
$baseline = Get-Content -Raw -Encoding UTF8 -LiteralPath $baselinePath | ConvertFrom-Json
if ($baseline.source.sha256 -ne $originalHash.ToLowerInvariant()) {
    throw 'The report hash differs from the source bytes.'
}
if ($baseline.diagnostics.errorCount -ne 0 -or $baseline.diagnostics.serviceCreationCount -ne 6) {
    throw 'Expected six semantically resolved service creations.'
}
if ($baseline.diagnostics.immediateCreationCount -ne 9 -or $baseline.diagnostics.deferredCreationsExcluded -ne 2) {
    throw 'Immediate and deferred constructor expressions were not distinguished.'
}
$chat = @($baseline.edges | Where-Object { $_.kind -eq 'creates' -and $_.to -eq 'ElymsPet.ChatService' })
if ($chat.Count -ne 1 -or !$chat[0].constructor.Contains('ElymsPet.DshWorkbench')) {
    throw 'ChatService constructor overload was not resolved.'
}
$memory = @($baseline.edges | Where-Object {
    $_.kind -eq 'supplies' -and $_.from -eq 'ElymsPet.ChatService' -and
    $_.to -eq 'ElymsPet.MemoryService' -and $_.parameter -eq 'memory'
})
if ($memory.Count -ne 1) {
    throw 'The memory parameter was not linked to the supplied MemoryService field.'
}

# Run the relocated fixture from a path containing spaces and Chinese characters.
$fixtureRoot = Join-Path $workingRoot ('verification source 中文 ' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'src') -Destination $fixtureRoot -Recurse
$fixtureSource = Join-Path $fixtureRoot 'src/PetServices.cs'
$fixtureText = [System.IO.File]::ReadAllText($fixtureSource)
$marker = '   Conversation = new ChatService('
if (!$fixtureText.Contains($marker)) {
    throw 'Cannot find the ChatService statement for the line-shift fixture.'
}
$fixtureText = $fixtureText.Replace($marker, ([Environment]::NewLine + $marker))
[System.IO.File]::WriteAllText($fixtureSource, $fixtureText, (New-Object System.Text.UTF8Encoding($false)))
$fixtureOutput = Join-Path $fixtureRoot 'relations.json'
$extractor = Join-Path $workingRoot 'bin/ExtractRelations.exe'
$manifest = Join-Path $workingRoot 'references.txt'
$parameters = @('"' + $fixtureRoot + '"', '"' + $manifest + '"', '"' + $fixtureOutput + '"')
$stdoutPath = Join-Path $fixtureRoot 'stdout.txt'
$stderrPath = Join-Path $fixtureRoot 'stderr.txt'
$previousLocation = Get-Location
Push-Location -LiteralPath $fixtureRoot
try {
    $process = Start-Process -FilePath $extractor -ArgumentList $parameters -Wait -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
} finally {
    Pop-Location
}
if ($process.ExitCode -ne 0) {
    throw ('Shifted source analysis failed: ' + [System.IO.File]::ReadAllText($stderrPath))
}
if ((Get-Location).Path -ne $previousLocation.Path) {
    throw 'The test changed the caller working directory.'
}
$shifted = Get-Content -Raw -Encoding UTF8 -LiteralPath $fixtureOutput | ConvertFrom-Json
$shiftedChat = @($shifted.edges | Where-Object { $_.kind -eq 'creates' -and $_.to -eq 'ElymsPet.ChatService' })
if ($shiftedChat.Count -ne 1 -or $shiftedChat[0].line -ne ($chat[0].line + 1)) {
    throw 'The source line did not follow the inserted blank line.'
}
if ($shifted.source.sha256 -ne (Get-FileHash -LiteralPath $fixtureSource -Algorithm SHA256).Hash.ToLowerInvariant()) {
    throw 'Shifted source hash is incorrect.'
}

$successfulHash = (Get-FileHash -LiteralPath $fixtureOutput -Algorithm SHA256).Hash
[System.IO.File]::WriteAllText($fixtureSource, $fixtureText.Replace('new ChatService(', 'new MissingChatService('),
    (New-Object System.Text.UTF8Encoding($false)))
$process = Start-Process -FilePath $extractor -ArgumentList $parameters -Wait -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
$failure = [System.IO.File]::ReadAllText($stderrPath)
if ($process.ExitCode -eq 0 -or !$failure.Contains('CS0246') -or !$failure.Contains('MissingChatService')) {
    throw 'Invalid source did not fail with the expected unresolved type diagnostic.'
}
if ((Get-FileHash -LiteralPath $fixtureOutput -Algorithm SHA256).Hash -ne $successfulHash) {
    throw 'A failed extraction replaced the previous successful report.'
}
if ((Get-FileHash -LiteralPath $originalPath -Algorithm SHA256).Hash -ne $originalHash) {
    throw 'Production source changed during the isolated test.'
}
$verification = [ordered]@{
    passed = $true
    serviceCreations = $baseline.diagnostics.serviceCreationCount
    immediateCreations = $baseline.diagnostics.immediateCreationCount
    excludedDeferredCreations = $baseline.diagnostics.deferredCreationsExcluded
    chatServiceOriginalLine = $chat[0].line
    chatServiceShiftedLine = $shiftedChat[0].line
    unresolvedTypeRejected = $true
    previousOutputPreserved = $true
    productionSourceUnchanged = $true
}
$verificationPath = Join-Path $workingRoot 'verification.json'
[System.IO.File]::WriteAllText($verificationPath, ($verification | ConvertTo-Json),
    (New-Object System.Text.UTF8Encoding($false)))
Write-Output ('Roslyn validation passed. ' + $verificationPath)
