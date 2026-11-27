param()
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$fixture = Join-Path $repoRoot ('artifacts/tests/dsh-install-' + [guid]::NewGuid().ToString('N'))
$checkout = Join-Path $fixture '源码 工作区'
$portable = Join-Path $fixture '便携 包'
$modulesRelative = '.dsh/profiles/web/node_modules'
$pet = 'dsh-elyms-pet'
$bridge = 'dsh-elyms-bridge'

function New-TestDirectory([string]$Path) {
    [System.IO.Directory]::CreateDirectory($Path) | Out-Null
}

function New-TestProfile([string]$Name) {
    $env:USERPROFILE = Join-Path $fixture $Name
    $modules = Join-Path $env:USERPROFILE $modulesRelative
    New-TestDirectory $modules
    [System.IO.File]::WriteAllText((Join-Path (Split-Path -Parent $modules) 'cordis.patch.yml'), "# fixture`n")
    return $modules
}

function Assert-Junction([string]$Path, [string]$Target) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.LinkType -ne 'Junction' -or @($item.Target)[0] -ne [System.IO.Path]::GetFullPath($Target)) {
        throw "联接目标不符：$Path -> $($item.Target)，预期 $Target"
    }
}

New-TestDirectory (Join-Path $checkout 'src')
New-TestDirectory (Join-Path $checkout 'dist')
New-TestDirectory $portable
foreach ($root in @($checkout, $portable)) {
    Copy-Item -LiteralPath (Join-Path $repoRoot 'install-dsh-plugins.ps1') -Destination $root
}
$oldPet = Join-Path $checkout 'dsh-plugin'
$oldBridge = Join-Path $checkout 'dsh-bridge-plugin'
$newPet = Join-Path $checkout "dsh-plugins/$pet"
$newBridge = Join-Path $checkout "dsh-plugins/$bridge"
foreach ($dir in @($oldPet, $oldBridge, $newPet, $newBridge)) {
    New-TestDirectory $dir
}
[System.IO.File]::WriteAllText((Join-Path $checkout 'dist/ElymsPet.exe'), '')
$installer = Join-Path $checkout 'install-dsh-plugins.ps1'
$previousProfile = $env:USERPROFILE
Push-Location -LiteralPath $fixture
try {
    $modules = New-TestProfile '旧 安装'
    $patch = Join-Path (Split-Path -Parent $modules) 'cordis.patch.yml'
    $customPatch = "# user settings`n- insert:`n    - id: elyms-pet`n      config: {enabled: false}`n    - id: elyms-bridge`n      config: {defaultPermission: read-only}`n"
    [System.IO.File]::WriteAllText($patch, $customPatch)
    $before = (Get-FileHash -LiteralPath $patch).Hash
    New-Item -ItemType Junction -Path (Join-Path $modules $pet) -Target $oldPet | Out-Null
    New-Item -ItemType Junction -Path (Join-Path $modules $bridge) -Target $oldBridge | Out-Null
    # A checkout update removes tracked files. One old target vanishes, another retains user files.
    [System.IO.Directory]::Delete($oldPet)
    $sentinel = Join-Path $oldBridge 'custom.txt'
    [System.IO.File]::WriteAllText($sentinel, 'keep')
    & $installer
    & $installer
    Assert-Junction (Join-Path $modules $pet) $newPet
    Assert-Junction (Join-Path $modules $bridge) $newBridge
    if ((Get-FileHash -LiteralPath $patch).Hash -ne $before -or !(Test-Path -LiteralPath $sentinel)) {
        throw '迁移改动了原有配置或旧目标内容'
    }
    Write-Output 'PASS source migration repairs dangling and live legacy junctions and preserves configuration on repeat'

    $modules = New-TestProfile '自定义 安装'
    $custom = Join-Path $fixture 'custom'
    New-TestDirectory $custom
    New-Item -ItemType Junction -Path (Join-Path $modules $pet) -Target $custom | Out-Null
    New-TestDirectory (Join-Path $modules $bridge)
    & $installer
    Assert-Junction (Join-Path $modules $pet) $custom
    $item = Get-Item -LiteralPath (Join-Path $modules $bridge)
    if (!$item.PSIsContainer -or $item.LinkType) { throw '替换了用户自己的插件目录' }
    Write-Output 'PASS custom junction and ordinary directory are preserved'

    New-TestDirectory (Join-Path $portable 'dsh-plugin')
    New-TestDirectory (Join-Path $portable 'dsh-bridge-plugin')
    [System.IO.File]::WriteAllText((Join-Path $portable 'ElymsPet.exe'), '')
    $modules = New-TestProfile '便携 安装'
    & (Join-Path $portable 'install-dsh-plugins.ps1')
    Assert-Junction (Join-Path $modules $pet) (Join-Path $portable 'dsh-plugin')
    Assert-Junction (Join-Path $modules $bridge) (Join-Path $portable 'dsh-bridge-plugin')
    $patch = Join-Path (Split-Path -Parent $modules) 'cordis.patch.yml'
    $config = [System.IO.File]::ReadAllText($patch)
    if (!$config.Contains($portable.Replace('\','/') + '/ElymsPet.exe') -or !$config.Contains("workspace: '" + $portable.Replace('\','/') + "'")) { throw '便携配置路径错误' }
    if (Test-Path -LiteralPath (Join-Path $modules 'dsh-shared-ssh')) { throw '意外安装了 SSH 插件' }
    Write-Output 'PASS portable install uses the two bundled directories and executable'
} finally {
    Pop-Location
    $env:USERPROFILE = $previousProfile
}
