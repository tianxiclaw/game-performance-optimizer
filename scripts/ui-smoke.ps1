<#
.SYNOPSIS
  离屏界面冒烟：逐页调用 GamePerfCenter 的 --shot 模式，检查截图能正常生成且不是空白。

.DESCRIPTION
  只读取 XAML 渲染结果，不写入系统设置、不抢前台焦点。
  每页要求：进程在超时内退出、BMP 存在、采样到的颜色数达到阈值（默认 24）。
  任何一项不满足即返回非 0，适合本地发布前检查或接入手工回归清单。

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ui-smoke.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ui-smoke.ps1 -Exe "dist\build\GamePerfCenter_v26.5\GamePerfCenter.exe"
#>
param(
    [string]$Exe = "",
    [string[]]$Pages = @("overview", "items", "diagnostics", "settings"),
    [string]$OutDir = ".tmp/ui-smoke",
    [int]$MinColors = 24,
    [int]$TimeoutSeconds = 90,
    [switch]$Keep
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Exe)) {
    $candidates = @(
        (Join-Path $repoRoot "release\GamePerfCenter\GamePerfCenter.exe")
    )
    $distDir = Join-Path $repoRoot "dist\build"
    if (Test-Path $distDir) {
        $distExe = Get-ChildItem $distDir -Filter GamePerfCenter.exe -Recurse -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($distExe) { $candidates += $distExe.FullName }
    }
    $candidates += @(
        (Join-Path $repoRoot "src\GamePerfCenter\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\GamePerfCenter.exe"),
        (Join-Path $repoRoot "src\GamePerfCenter\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\GamePerfCenter.exe")
    )
    $Exe = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($Exe) -or -not (Test-Path $Exe)) {
    Write-Error "找不到 GamePerfCenter.exe，请用 -Exe 指定发布目录中的可执行文件。"
}
$Exe = (Resolve-Path $Exe).Path
$outPath = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repoRoot $OutDir }
New-Item -ItemType Directory -Force -Path $outPath | Out-Null

Write-Host "界面冒烟: $Exe"
Write-Host "截图目录: $outPath"

$results = @()
foreach ($page in $Pages) {
    $bmpPath = Join-Path $outPath "$page.bmp"
    if (Test-Path $bmpPath) { Remove-Item $bmpPath -Force }

    $arguments = @("--shot", "--no-elevate", "--page=$page", "--out=$bmpPath")
    $process = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
    $exited = $process.WaitForExit($TimeoutSeconds * 1000)
    if (-not $exited) {
        try { $process.Kill() } catch { }
        $results += [pscustomobject]@{ Page = $page; Ok = $false; Colors = 0; Detail = "超时 ${TimeoutSeconds}s" }
        continue
    }

    if (-not (Test-Path $bmpPath)) {
        $results += [pscustomobject]@{ Page = $page; Ok = $false; Colors = 0; Detail = "未生成截图 (exit=$($process.ExitCode))" }
        continue
    }

    $colors = 0
    $width = 0
    $height = 0
    try {
        $bitmap = [System.Drawing.Bitmap]::FromFile($bmpPath)
        $width = $bitmap.Width
        $height = $bitmap.Height
        $seen = New-Object 'System.Collections.Generic.HashSet[int]'
        $stepX = [Math]::Max(1, [int]($width / 60))
        $stepY = [Math]::Max(1, [int]($height / 40))
        for ($y = 0; $y -lt $height; $y += $stepY) {
            for ($x = 0; $x -lt $width; $x += $stepX) {
                [void]$seen.Add($bitmap.GetPixel($x, $y).ToArgb())
            }
        }
        $colors = $seen.Count
    }
    catch {
        $results += [pscustomobject]@{ Page = $page; Ok = $false; Colors = 0; Detail = "截图无法解析: $($_.Exception.Message)" }
        continue
    }
    finally {
        if ($bitmap) { $bitmap.Dispose() }
    }

    $ok = $colors -ge $MinColors
    $results += [pscustomobject]@{
        Page = $page
        Ok = $ok
        Colors = $colors
        Detail = if ($ok) { "${width}x${height}" } else { "疑似空白（颜色 $colors < $MinColors）" }
    }
}

$failed = @($results | Where-Object { -not $_.Ok })
$results | Format-Table -AutoSize | Out-String | Write-Host

if (-not $Keep) {
    Get-ChildItem $outPath -Filter *.bmp -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
}

if ($failed.Count -gt 0) {
    Write-Host "界面冒烟失败: $($failed.Count) 页" -ForegroundColor Red
    exit 1
}
Write-Host "界面冒烟通过: $($results.Count) 页" -ForegroundColor Green
exit 0