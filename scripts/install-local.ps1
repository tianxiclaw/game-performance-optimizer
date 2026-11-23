<#
.SYNOPSIS
    把最新构建同步到桌面快捷方式指向的稳定安装目录，并修正快捷方式指向。

.DESCRIPTION
    发布的便携包是带版本号的目录，而桌面快捷方式只能指向一个固定路径。
    每次发版后运行本脚本，把发布目录或 dist\build 里最新的
    “GamePerfCenter_v*”目录覆盖到仓库的 release\GamePerfCenter，
    用户数据（data、backups、diagnostics、gui-settings.json）保持不动，
    快捷方式始终打开新版本。便携 zip 与程序文件同放在 release\GamePerfCenter。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-local.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-local.ps1 -Source "dist\build\GamePerfCenter_v26.1"
#>
[CmdletBinding()]
param(
    [string]$Source,
    [string]$Target,
    [string]$ShortcutName = '游戏性能优化中心'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Target) { $Target = Join-Path $repo 'release\GamePerfCenter' }

# 以 Directory.Build.props 为准，避免把 dist\build 里遗留的高版本目录装回去。
$repoVersion = $null
$propsPath = Join-Path $repo 'Directory.Build.props'
if (Test-Path -LiteralPath $propsPath) {
    $m = [regex]::Match([IO.File]::ReadAllText($propsPath), '<AppVersion>\s*([^<]+?)\s*</AppVersion>')
    if ($m.Success) { $repoVersion = [version]$m.Groups[1].Value.Trim() }
}

function Get-BuildVersion([string]$folder) {
    $exe = Join-Path $folder 'GamePerfCenter.exe'
    if (-not (Test-Path -LiteralPath $exe)) { return [version]'0.0' }
    $raw = (Get-Item -LiteralPath $exe).VersionInfo.FileVersion
    try { return [version]$raw } catch { return [version]'0.0' }
}

if (-not $Source) {
    $searchRoots = @(
        (Join-Path $repo 'release'),
        (Join-Path $repo 'dist\build'),
        (Join-Path $repo 'dist')
    )
    $candidates = @(foreach ($root in $searchRoots) {
        if (Test-Path -LiteralPath $root) {
            Get-ChildItem -LiteralPath $root -Directory -Filter 'GamePerfCenter_v*' -ErrorAction SilentlyContinue
        }
    })
    if ($candidates.Count -eq 0) { throw '没有找到构建产物，请先执行 scripts\publish.ps1。' }
    $preferred = @($candidates | Where-Object {
        $null -ne $repoVersion -and
        (Get-BuildVersion $_.FullName).ToString(2) -eq $repoVersion.ToString(2)
    })
    $pool = if ($preferred.Count -gt 0) { $preferred } else { $candidates }
    $Source = ($pool | Sort-Object { Get-BuildVersion $_.FullName } -Descending | Select-Object -First 1).FullName
}
$Source = (Resolve-Path -LiteralPath $Source).Path

$sourceExe = Join-Path $Source 'GamePerfCenter.exe'
if (-not (Test-Path -LiteralPath $sourceExe)) { throw "源目录缺少 GamePerfCenter.exe：$Source" }
$version = Get-BuildVersion $Source
if ($null -ne $repoVersion -and $version.ToString(2) -ne $repoVersion.ToString(2)) {
    Write-Warning "选中的构建版本 $version 与 Directory.Build.props 的 $repoVersion 不一致，请确认 dist\build 是否有遗留目录。"
}

$running = @(Get-Process -Name GamePerfCenter -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    throw "游戏性能优化中心正在运行（PID $($running.Id -join ', ')），请先关闭再执行安装。"
}

if (-not (Test-Path -LiteralPath $Target)) {
    New-Item -ItemType Directory -Path $Target -Force | Out-Null
}

# 只覆盖程序文件，保留用户数据。
$excludeDirs = @(
    (Join-Path $Source 'data'), (Join-Path $Target 'data'),
    (Join-Path $Source 'backups'), (Join-Path $Target 'backups'),
    (Join-Path $Source 'diagnostics'), (Join-Path $Target 'diagnostics')
)
$excludeFiles = @(
    (Join-Path $Source 'gui-settings.json'),
    (Join-Path $Target 'gui-settings.json')
)

$arguments = @($Source, $Target, '/E', '/NFL', '/NDL', '/NJH', '/NJS', '/R:1', '/W:1',
    '/XD') + $excludeDirs + @('/XF') + $excludeFiles
& robocopy @arguments | Out-Null
$code = $LASTEXITCODE
if ($code -ge 8) { throw "robocopy 失败，退出码 $code。" }

$installedVersion = Get-BuildVersion $Target
if ($installedVersion -ne $version) {
    throw "安装目录版本不一致：期望 $version，实际 $installedVersion。"
}

# 快捷方式可能指向旧目录或已失效，这里统一修正为稳定安装目录。
$desktop = [Environment]::GetFolderPath('Desktop')
$lnkPath = Join-Path $desktop ($ShortcutName + '.lnk')
$shell = New-Object -ComObject WScript.Shell
$shortcut = if (Test-Path -LiteralPath $lnkPath) { $shell.CreateShortcut($lnkPath) } else { $shell.CreateShortcut($lnkPath) }
$shortcut.TargetPath = Join-Path $Target 'GamePerfCenter.exe'
$shortcut.WorkingDirectory = $Target
$shortcut.IconLocation = (Join-Path $Target 'Assets\AppIcon.ico') + ',0'
$shortcut.Description = '游戏性能优化中心'
$shortcut.Save()

Write-Output "已安装 $version -> $Target"
Write-Output "快捷方式：$lnkPath -> $($shortcut.TargetPath)"
Write-Output '用户数据 data / backups / diagnostics / gui-settings.json 未改动。'

# 旧版 WinForms 兜底已停止维护，不从安装目录自动删除，只提示用户按需清理。
$legacy = Join-Path $Target '备用-WinForms'
if (Test-Path -LiteralPath $legacy) {
    Write-Output "提示：$legacy 是已停用的旧版入口，不再随包更新；确认不需要后可手动删除。"
}
