using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

public sealed class LiveMetricsService : IDisposable
{
    // PDH 单次采集是微秒级，GPU 不再需要秒级节流；跟随界面 250ms 刷新，
    // 这样显卡曲线与 CPU/内存保持同一采样节奏。
    private static readonly TimeSpan GpuInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan GpuRetryInterval = TimeSpan.FromSeconds(15);
    private const string GpuCounterPath = @"\GPU Engine(*)\Utilization Percentage";
    private static readonly TimeSpan NicRefreshInterval = TimeSpan.FromSeconds(10);

    private ulong _lastIdle, _lastKernel, _lastUser;
    private long _lastNetRecv, _lastNetSent;
    private DateTime _lastAt = DateTime.MinValue;
    private readonly object _gate = new();
    private bool _primed;
    private double _lastGpu;
    private DateTime _lastGpuAt = DateTime.MinValue;
    private IntPtr _gpuQuery;
    private IntPtr _gpuCounter;
    private bool _gpuPdhReady;
    private DateTime _gpuRetryAt = DateTime.MinValue;
    private NetworkInterface[] _activeNics = Array.Empty<NetworkInterface>();
    private DateTime _nicsAt = DateTime.MinValue;

    public LiveMetricsService()
    {
        // 先取一次基线，让 250ms 后的首个采样就能给出真实的 CPU / 网络数值。
        SampleCpu();
        SampleNetwork();
    }

    public bool GpuAvailable { get; private set; } = true;
    public string? GpuError { get; private set; }

    public LiveMetrics Sample()
    {
        var result = new LiveMetrics();
        lock (_gate)
        {
            result.Cpu = SampleCpu();
            var mem = SampleMemory();
            result.RamPercent = mem.pct;
            result.RamUsedGb = mem.used;
            result.RamTotalGb = mem.total;
            var net = SampleNetwork();
            result.NetDownKbps = net.down;
            result.NetUpKbps = net.up;
            result.Gpu = SampleGpuThrottled();
        }
        return result;
    }

    /// <summary>
    /// GPU 走 PDH 计数器，一次采样只读取已打开的查询句柄，成本远低于每次新建 WMI 查询。
    /// 仍保留一个很短的节流窗口，避免调用方高频重入时重复采集。
    /// </summary>
    private double SampleGpuThrottled()
    {
        var now = DateTime.UtcNow;
        // 计数器缺失后拉长重试间隔，避免在没有 GPU 性能计数器的机器上空转。
        var interval = GpuAvailable ? GpuInterval : GpuRetryInterval;
        if (now - _lastGpuAt < interval) return _lastGpu;
        _lastGpuAt = now;
        _lastGpu = SampleGpu();
        return _lastGpu;
    }

    private double SampleCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        ulong i = ToUInt64(idle), k = ToUInt64(kernel), u = ToUInt64(user);
        if (!_primed)
        {
            _lastIdle = i; _lastKernel = k; _lastUser = u; _primed = true;
            return 0;
        }
        var idleDelta = i - _lastIdle;
        var totalDelta = (k - _lastKernel) + (u - _lastUser);
        _lastIdle = i; _lastKernel = k; _lastUser = u;
        if (totalDelta == 0) return 0;
        var value = (1.0 - (double)idleDelta / totalDelta) * 100.0;
        return Math.Clamp(value, 0, 100);
    }

    internal static (double pct, double used, double total) SampleMemory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref status)) return (0, 0, 0);
        var total = status.ullTotalPhys / 1024.0 / 1024.0 / 1024.0;
        var avail = status.ullAvailPhys / 1024.0 / 1024.0 / 1024.0;
        var used = Math.Max(0, total - avail);
        var pct = total <= 0 ? 0 : used / total * 100.0;
        return (pct, used, total);
    }

    /// <summary>
    /// 网卡集合变化很慢，没必要每 250ms 枚举一次全部接口。
    /// 这里缓存 10 秒，期间只读已筛选网卡的计数器。
    /// </summary>
    private NetworkInterface[] ActiveNics()
    {
        var now = DateTime.UtcNow;
        if (now - _nicsAt < NicRefreshInterval) return _activeNics;

        var list = new List<NetworkInterface>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                list.Add(nic);
            }
        }
        catch { }
        _activeNics = list.ToArray();
        _nicsAt = now;
        return _activeNics;
    }

    private (double down, double up) SampleNetwork()
    {
        long recv = 0, sent = 0;
        foreach (var nic in ActiveNics())
        {
            try
            {
                var stats = nic.GetIPv4Statistics();
                recv += stats.BytesReceived;
                sent += stats.BytesSent;
            }
            catch { }
        }

        var now = DateTime.UtcNow;
        if (_lastAt == DateTime.MinValue)
        {
            _lastNetRecv = recv; _lastNetSent = sent; _lastAt = now;
            return (0, 0);
        }
        var seconds = Math.Max(0.5, (now - _lastAt).TotalSeconds);
        var down = Math.Max(0, (recv - _lastNetRecv) / 1024.0 / seconds);
        var up = Math.Max(0, (sent - _lastNetSent) / 1024.0 / seconds);
        _lastNetRecv = recv; _lastNetSent = sent; _lastAt = now;
        return (down, up);
    }

    private double SampleGpu()
    {
        try
        {
            if (!EnsureGpuQuery()) return 0;
            if (PdhCollectQueryData(_gpuQuery) != 0) { ResetGpuQuery(); return 0; }

            uint size = 0;
            uint count = 0;
            var status = PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out count, IntPtr.Zero);
            if (status != PdhMoreData || size == 0)
            {
                // 没有 GPU 引擎实例时 PDH 会返回“无实例”，保留句柄，下一轮继续尝试。
                GpuAvailable = false;
                GpuError = $"PDH 0x{status:X8}";
                return 0;
            }

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                status = PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out count, buffer);
                if (status != 0)
                {
                    GpuAvailable = false;
                    GpuError = $"PDH 0x{status:X8}";
                    return 0;
                }

                var itemSize = Marshal.SizeOf<PdhFmtCounterValueItem>();
                var total = 0.0;
                for (var i = 0u; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<PdhFmtCounterValueItem>(
                        IntPtr.Add(buffer, (int)(i * itemSize)));
                    var name = Marshal.PtrToStringUni(item.Name) ?? "";
                    if (!name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase)) continue;
                    if (item.Value.Status is not (PdhCStatusValidData or PdhCStatusNewData)) continue;
                    total += item.Value.DoubleValue;
                }

                GpuAvailable = true;
                GpuError = null;
                return Math.Clamp(total, 0, 100);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (Exception ex)
        {
            GpuAvailable = false;
            GpuError = ex.Message;
            return 0;
        }
    }

    /// <summary>惰性打开 PDH 查询；计数器缺失时按 15 秒间隔重试。</summary>
    private bool EnsureGpuQuery()
    {
        if (_gpuPdhReady) return true;
        if (DateTime.UtcNow < _gpuRetryAt) return false;
        _gpuRetryAt = DateTime.UtcNow + GpuRetryInterval;

        if (PdhOpenQuery(null, IntPtr.Zero, out var query) != 0)
        {
            GpuAvailable = false;
            GpuError = "无法打开 PDH 查询";
            return false;
        }

        if (PdhAddEnglishCounter(query, GpuCounterPath, IntPtr.Zero, out var counter) != 0)
        {
            PdhCloseQuery(query);
            GpuAvailable = false;
            GpuError = "缺少 GPU Engine 性能计数器";
            return false;
        }

        _gpuQuery = query;
        _gpuCounter = counter;
        _gpuPdhReady = true;
        // 先采一次基线，第一次正式读取就能得到有效增量。
        PdhCollectQueryData(_gpuQuery);
        return true;
    }

    private void ResetGpuQuery()
    {
        if (_gpuQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_gpuQuery); } catch { }
        }
        _gpuQuery = IntPtr.Zero;
        _gpuCounter = IntPtr.Zero;
        _gpuPdhReady = false;
        _gpuRetryAt = DateTime.UtcNow + GpuRetryInterval;
    }

    public void Dispose() => ResetGpuQuery();

    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;
    private const uint PdhCStatusValidData = 0x00000000;
    private const uint PdhCStatusNewData = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint Status;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValueItem
    {
        public IntPtr Name;
        public PdhFmtCounterValue Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string counterPath, IntPtr userData,
        out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize,
        out uint itemCount, IntPtr buffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
