# 把曳尔沐的两个 DSH host 插件挂到当前 web profile：
#   dsh-elyms-pet     —— DSH 启动时拉起/召回桌面桌宠
#   dsh-elyms-bridge  —— 桌宠 → DSH 的本机工作台 API
#
# 只做文件与目录 junction 操作，不启动桌宠、不开关 DSH。
# DSH 正在运行时，cordis.patch.yml 的改动会由 HMR 热加载；未运行时下次启动生效。
param()
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$parent = Split-Path -Parent $PSScriptRoot
$sourceRoot = Test-Path -LiteralPath (Join-Path $PSScriptRoot 'src') -PathType Container
if (!$sourceRoot -and $parent -and (Test-Path -LiteralPath (Join-Path $parent 'src') -PathType Container)) {
  $projectRoot = $parent
}
$portableExe = Join-Path $PSScriptRoot 'ElymsPet.exe'
$portable = !$sourceRoot -and (Test-Path -LiteralPath $portableExe -PathType Leaf)
if ($portable) {
  $petPlugin = Join-Path $PSScriptRoot 'dsh-plugin'
  $bridgePlugin = Join-Path $PSScriptRoot 'dsh-bridge-plugin'
  $exe = $portableExe
} else {
  $petPlugin = Join-Path $projectRoot 'dsh-plugins/dsh-elyms-pet'
  $bridgePlugin = Join-Path $projectRoot 'dsh-plugins/dsh-elyms-bridge'
  $exe = Join-Path $projectRoot 'dist/ElymsPet.exe'
}
$workspace = $projectRoot
$profileDir = Join-Path $env:USERPROFILE '.dsh\profiles\web'
$modules = Join-Path $profileDir 'node_modules'
$patch = Join-Path $profileDir 'cordis.patch.yml'

if (!(Test-Path -LiteralPath $profileDir)) { throw "没有找到 web profile：$profileDir" }
if (!(Test-Path -LiteralPath $modules)) { throw "没有找到 profile 的 node_modules：$modules" }
if (!(Test-Path -LiteralPath $patch)) { throw "没有找到 profile patch：$patch" }
if (!(Test-Path -LiteralPath $petPlugin)) { throw "没有找到启动插件：$petPlugin" }
if (!(Test-Path -LiteralPath $bridgePlugin)) { throw "没有找到桥接插件：$bridgePlugin" }
if (!(Test-Path -LiteralPath $exe)) { throw "没有找到 ElymsPet.exe：$exe" }

function Install-PluginLink([string]$Name, [string]$Target, [string]$OldSourceDirectory) {
  $link = Join-Path $modules $Name
  # 通过父目录读取联接本身，即使更新源码后它的目标已消失。
  $item = Get-ChildItem -LiteralPath $modules -Filter $Name -Force
  if (!$item) {
    New-Item -ItemType Junction -Path $link -Target $Target | Out-Null
    Write-Output "已创建：$Name -> $Target"
    return
  }
  $actual = @($item.Target) -join ';'
  if ($actual -eq $Target) {
    Write-Output "已存在：$Name"
    return
  }
  $legacy = Join-Path $projectRoot $OldSourceDirectory
  if ($portable -or $item.LinkType -ne 'Junction' -or $actual -ne $legacy) {
    Write-Warning "已有自定义安装，保留原路径：$link（期望 $Target）"
    return
  }

  # 只移动联接本身。创建新联接失败时，恢复原入口以便重试。
  $backupLink = $link + '.migrate-' + [guid]::NewGuid().ToString('N')
  [System.IO.Directory]::Move($link, $backupLink)
  try {
    New-Item -ItemType Junction -Path $link -Target $Target | Out-Null
  } catch {
    [System.IO.Directory]::Move($backupLink, $link)
    throw
  }
  [System.IO.Directory]::Delete($backupLink)
  Write-Output "已迁移：$Name -> $Target"
}

Install-PluginLink 'dsh-elyms-pet' $petPlugin 'dsh-plugin'
Install-PluginLink 'dsh-elyms-bridge' $bridgePlugin 'dsh-bridge-plugin'

$text = [System.IO.File]::ReadAllText($patch, [System.Text.Encoding]::UTF8)
$changed = $false
$exePath = $exe.Replace('\', '/')
$workspace = $workspace.Replace('\', '/')

if ($text -notmatch '(?m)^\s*-\s*id:\s*elyms-pet\s*$') {
  if (!$text.EndsWith("`n")) { $text += "`n" }
  $text += @"

# == dsh-elyms-pet: launch the Windows desktop pet when this profile starts.
- insert:
    - id: elyms-pet
      name: 'dsh-elyms-pet'
      config:
        enabled: true
        exePath: '$exePath'
        startDelayMs: 1500
        leaveRunning: true
"@
  $changed = $true
  Write-Output '已添加 elyms-pet 配置'
} else {
  Write-Output '已存在 elyms-pet 配置'
}

if ($text -notmatch '(?m)^\s*-\s*id:\s*elyms-bridge\s*$') {
  if (!$text.EndsWith("`n")) { $text += "`n" }
  $text += @"

# == dsh-elyms-bridge: loopback workbench API for the Elyms desktop pet.
- insert:
    - id: elyms-bridge
      name: 'dsh-elyms-bridge'
      config:
        enabled: true
        workspace: '$workspace'
        defaultPermission: 'workspace-write'
        webUrl: 'http://127.0.0.1:3080'
"@
  $changed = $true
  Write-Output '已添加 elyms-bridge 配置'
} else {
  Write-Output '已存在 elyms-bridge 配置'
}

if ($changed) {
  $backup = $patch + '.bak-elyms-install-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
  Copy-Item -LiteralPath $patch -Destination $backup
  $utf8 = New-Object System.Text.UTF8Encoding($false)
  [System.IO.File]::WriteAllText($patch, $text, $utf8)
  Write-Output "已写入 profile patch，备份：$backup"
  Write-Output 'DSH 正在运行时约 3—5 秒后热加载；未运行时下次启动生效。'
} else {
  Write-Output '配置没有变化，未写文件。'
}

Write-Output ''
Write-Output '检查：'
Write-Output '  dsh --profile web --dump-config | Select-String "elyms-pet|elyms-bridge"'
Write-Output ('  & "' + $exe + '" --dsh-test')
