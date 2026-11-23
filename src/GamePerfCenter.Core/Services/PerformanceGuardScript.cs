namespace GamePerfCenter.Core.Services;

/// <summary>
/// 性能模式守护脚本。由应用写入 Tools 目录，不依赖外部 .ps1 文件：
/// 优先使用联想 ITS 极客模式（检测到 pcm_mcp_server 时），否则切换 Windows 高性能电源计划。
/// 只监听交流供电，轮询与重新应用都在用户权限下完成，不需要管理员。
/// </summary>
public static class PerformanceGuardScript
{
    public const string Source = """
# GamePerfCenter performance guard (generic)
# Keeps a vendor performance mode active while AC power is connected.
# Providers:
#   lenovo-its  - Lenovo ITS Geek mode (mode 4) through pcm_mcp_server
#   power-plan  - Windows high / ultimate performance power scheme
# Runs as the signed-in user; no administrator rights required.

param(
    [ValidateSet('auto', 'lenovo-its', 'power-plan')]
    [string]$Provider = 'auto',
    [int]$InitialDelaySeconds = 45,
    [int]$PollSeconds = 30,
    [int]$ReapplyMinutes = 30
)

$ErrorActionPreference = 'SilentlyContinue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$log = Join-Path $here 'pcm-mode-lock.log'
$MaxLogBytes = 131072

$PcmServer = 'C:\ProgramData\Lenovo\LeMcpManager\servers\tai-pcm-mcp-server\pcm_mcp_server.exe'
$HighPerformance = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'
$UltimatePerformance = 'e9a42b02-d5df-448d-aa00-03f14749eb61'

function Write-Log([string]$message) {
    try {
        if ((Test-Path -LiteralPath $log) -and ((Get-Item -LiteralPath $log).Length -gt $MaxLogBytes)) {
            Move-Item -LiteralPath $log -Destination ($log + '.old') -Force
        }
        $line = '{0}  {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $message
        Add-Content -LiteralPath $log -Value $line -Encoding UTF8
    }
    catch { }
}

function Test-OnAc {
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
        return ([System.Windows.Forms.SystemInformation]::PowerStatus.PowerLineStatus -eq
            [System.Windows.Forms.PowerLineStatus]::Online)
    }
    catch {
        try {
            $b = Get-CimInstance Win32_Battery -ErrorAction Stop | Select-Object -First 1
            return ($b.BatteryStatus -eq 2)
        }
        catch { return $false }
    }
}

function Resolve-Provider {
    if ($Provider -ne 'auto') { return $Provider }
    if (Test-Path -LiteralPath $PcmServer) { return 'lenovo-its' }
    return 'power-plan'
}

function Invoke-PcmTool([string]$Method, [hashtable]$Arguments) {
    if (-not (Test-Path -LiteralPath $PcmServer)) { return $null }

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $PcmServer
    $psi.WorkingDirectory = Split-Path -Parent $PcmServer
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8

    $process = $null
    try {
        $process = [System.Diagnostics.Process]::Start($psi)
        $send = {
            param($payload)
            $process.StandardInput.WriteLine(($payload | ConvertTo-Json -Compress -Depth 20))
            $process.StandardInput.Flush()
        }

        & $send @{ jsonrpc = '2.0'; id = 1; method = 'initialize'; params = @{
                protocolVersion = '2024-11-05'
                capabilities    = @{}
                clientInfo      = @{ name = 'gameperfcenter-guard'; version = '1.0' }
            } }
        Start-Sleep -Milliseconds 400
        & $send @{ jsonrpc = '2.0'; method = 'notifications/initialized' }
        Start-Sleep -Milliseconds 200
        & $send @{ jsonrpc = '2.0'; id = 2; method = 'tools/call'; params = @{
                name = $Method; arguments = $Arguments
            } }

        $deadline = [DateTime]::UtcNow.AddMilliseconds(5000)
        $pending = $null
        while ([DateTime]::UtcNow -lt $deadline) {
            if ($null -eq $pending) { $pending = $process.StandardOutput.ReadLineAsync() }
            if (-not $pending.Wait(200)) { continue }
            $line = $pending.Result
            $pending = $null
            if ($null -eq $line) { break }
            try {
                $response = $line | ConvertFrom-Json
                if ($response.id -eq 2 -and $response.result.content) {
                    return [string]$response.result.content[0].text
                }
            }
            catch { }
        }
        return $null
    }
    catch { return $null }
    finally {
        if ($null -ne $process) {
            try { $process.Kill() } catch { }
            try { $process.WaitForExit(2000) | Out-Null } catch { }
        }
    }
}

function Set-LenovoIts {
    $null = Invoke-PcmTool 'set_its_config' @{ type = '4' }
    $status = Invoke-PcmTool 'get_its_status' @{}
    if ($null -eq $status) { return $false }
    return ($status -match '"its_mode"\s*:\s*4')
}

function Set-WindowsPowerPlan {
    $schemes = (& powercfg /list 2>$null) -join "`n"
    $target = if ($schemes -match $UltimatePerformance) { $UltimatePerformance }
        elseif ($schemes -match $HighPerformance) { $HighPerformance }
        else { 'SCHEME_MIN' }

    & powercfg /setactive $target | Out-Null
    if ($LASTEXITCODE -ne 0) {
        & powercfg /setactive SCHEME_MIN | Out-Null
        $target = 'SCHEME_MIN'
    }
    if ($target -eq 'SCHEME_MIN') { return ($LASTEXITCODE -eq 0) }

    $active = ((& powercfg /getactivescheme 2>$null) -join ' ')
    return ($active -match $target)
}

# Same mutex name as the original guard: old and new versions never run together.
$mutex = New-Object System.Threading.Mutex($false, 'Local\GamePerfCenterPcmModeLock')
if (-not $mutex.WaitOne(0)) { exit 0 }

$resolved = Resolve-Provider
Write-Log "guard started provider=$resolved requested=$Provider"
Start-Sleep -Seconds $InitialDelaySeconds

$lastAc = $null
$lastApply = [DateTime]::MinValue

while ($true) {
    try {
        $ac = Test-OnAc
        $becameAc = ($ac -and ($lastAc -ne $true))
        $heartbeat = ($ac -and ((Get-Date) - $lastApply).TotalMinutes -ge $ReapplyMinutes)

        if ($becameAc -or $heartbeat) {
            $reason = if ($becameAc) { 'AC connected' } else { 'heartbeat' }
            $ok = if ($resolved -eq 'lenovo-its') { Set-LenovoIts } else { Set-WindowsPowerPlan }
            if ($ok) {
                $lastApply = Get-Date
                Write-Log "applied provider=$resolved reason=$reason"
            }
            else {
                Write-Log "apply failed provider=$resolved reason=$reason"
            }
        }

        $lastAc = $ac
    }
    catch {
        Write-Log ('loop error: ' + $_.Exception.Message)
    }
    Start-Sleep -Seconds $PollSeconds
}
""";
}