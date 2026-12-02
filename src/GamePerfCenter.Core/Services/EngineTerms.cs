using System.Text.RegularExpressions;

namespace GamePerfCenter.Core.Services;

/// <summary>
/// 引擎目录里的中文元数据（分类 / 名称 / 说明 / 目标）到英文的映射。
/// 只影响展示，不改引擎输出；备份与还原都按 Id 定位，不读这些文案。
/// 动态段（网卡别名、显示器名、当前值）保持原样，只翻译固定部分。
/// 覆盖范围由单元测试扫描 engine.ps1 守住，新增条目没写翻译会直接测试失败。
/// </summary>
public static class EngineTerms
{
    private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
    {
        ["AMD显卡"] = "AMD GPU",
        ["GPU调度"] = "GPU scheduling",
        ["Intel核显稳定性"] = "Intel iGPU stability",
        ["NVIDIA独显"] = "NVIDIA GPU",
        ["内存与存储"] = "Memory & storage",
        ["显卡稳定性"] = "GPU stability",
        ["显示刷新率"] = "Refresh rate",
        ["游戏录制"] = "Game recording",
        ["独显优化"] = "Discrete GPU",
        ["电源与供电"] = "Power & supply",
        ["系统遥测"] = "System telemetry",
        ["系统驱动"] = "System drivers",
        ["网络优化"] = "Network",
        ["网络进阶"] = "Network (advanced)",
        ["调度优先级"] = "Scheduling priority",
        ["进阶可选"] = "Advanced (optional)"
    };

    /// <summary>诊断页的分组名（引擎输出）。</summary>
    private static readonly Dictionary<string, string> Groups = new(StringComparer.Ordinal)
    {
        ["系统"] = "System",
        ["内存"] = "Memory",
        ["显卡"] = "GPU",
        ["网络"] = "Network",
        ["供电"] = "Power",
        ["其他"] = "Other"
    };

    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["Game Bar 紧凑模式"] = "Game Bar compact mode",
        ["PCIe ASPM→关闭"] = "PCIe ASPM → Off",
        ["TDR超时→8秒 (防驱动重置黑屏)"] = "TDR timeout → 8 s (prevents driver-reset black screens)",
        ["禁用AMD ULPS深度省电"] = "Disable AMD ULPS deep power saving",
        ["禁止系统关闭独显以省电"] = "Stop Windows from powering down the discrete GPU",
        ["禁用动态P-State（锁高频）"] = "Disable dynamic P-State (lock high clocks)",
        ["MIMO节能→无SMPS"] = "MIMO power save → No SMPS",
        ["Wi-Fi漫游主动性→中低"] = "Wi-Fi roaming aggressiveness → Low",
        ["禁止系统关闭网卡以省电"] = "Stop Windows from powering down the adapter",
        ["停用Intel遥测/监控服务"] = "Disable Intel telemetry/monitoring services",
        ["关闭CPU核心停车 (AC+DC)"] = "Disable CPU core parking (AC+DC)",
        ["关闭Intel Display Power Savings"] = "Disable Intel Display Power Savings",
        ["关闭Prefetch/Superfetch预取"] = "Disable Prefetch/Superfetch",
        ["关闭后台录制 (GameDVR)"] = "Disable background recording (GameDVR)",
        ["关闭后台捕获 (AppCapture)"] = "Disable background capture (AppCapture)",
        ["关闭回顾录制"] = "Disable instant replay",
        ["关闭视觉特效动画"] = "Disable visual effects animations",
        ["切换到「卓越性能」电源方案"] = "Switch to the Ultimate Performance power plan",
        ["开启硬件GPU调度 (HAGS)"] = "Enable hardware GPU scheduling (HAGS)",
        ["无线适配器节能→最高性能"] = "Wireless adapter power saving → Maximum performance",
        ["最大处理器状态→100%"] = "Maximum processor state → 100%",
        ["清理 dmwappushservice 残留延迟启动标记"] = "Clean up dmwappushservice delayed-start leftovers",
        ["游戏CPU优先级→High"] = "Game CPU priority → High",
        ["游戏磁盘IO优先级→High"] = "Game disk I/O priority → High",
        ["游戏调度类别→High"] = "Game scheduling category → High",
        ["禁止Intel核显省电 (防掉驱动)"] = "Stop Intel iGPU power saving (prevents driver drops)",
        ["禁止动态刷新率 (DRR)"] = "Disable dynamic refresh rate (DRR)",
        ["禁止后台应用运行"] = "Block background apps",
        ["禁用Intel DPST显示器节能"] = "Disable Intel DPST display power saving",
        ["禁用Intel面板自刷新 (PSR)"] = "Disable Intel panel self-refresh (PSR)",
        ["禁用TCP任务卸载"] = "Disable TCP task offload",
        ["禁用USB选择性暂停"] = "Disable USB selective suspend",
        ["禁用pnpclean自动清理驱动包"] = "Disable pnpclean driver-package cleanup",
        ["禁用多媒体网络节流"] = "Disable multimedia network throttling",
        ["笔记本游戏强制独显运行"] = "Force games to the discrete GPU (laptops)",
        ["系统响应度→10"] = "System responsiveness → 10",
        ["关闭节能以太网 (EEE)"] = "Disable Energy Efficient Ethernet (EEE)",
        ["关闭网络中断节流"] = "Disable network interrupt moderation",
        ["关闭以太网流控"] = "Disable Ethernet flow control"
    };

    private static readonly Dictionary<string, string> Targets = new(StringComparer.Ordinal)
    {
        ["100% (不停车)"] = "100% (no parking)",
        ["8秒"] = "8 s",
        ["两者均关闭(0)"] = "Both off (0)",
        ["中低(1)"] = "Low (1)",
        ["停用(改手动)"] = "Disabled (set to Manual)",
        ["关闭"] = "Off",
        ["关闭(0)"] = "Off (0)",
        ["卓越性能"] = "Ultimate Performance",
        ["开启(1)"] = "On (1)",
        ["开启(2)"] = "On (2)",
        ["无SMPS(3)"] = "No SMPS (3)",
        ["最佳性能(2)"] = "Best performance (2)",
        ["最高性能(0)"] = "Maximum performance (0)",
        ["禁止省电(24)"] = "Power saving off (24)",
        ["禁止省电(bit3+4)"] = "Power saving off (bits 3+4)",
        ["禁用(0)"] = "Disabled (0)",
        ["禁用(0xFFFFFFFF)"] = "Disabled (0xFFFFFFFF)",
        ["禁用(1)"] = "Disabled (1)",
        ["禁用(AC+DC)"] = "Disabled (AC+DC)",
        ["禁用DPST"] = "DPST disabled",
        ["禁用PSR"] = "PSR disabled",
        ["移除残留值"] = "Remove leftover value",
        ["高性能独显"] = "High-performance GPU"
    };

    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        ["DRR自动降刷新率省电 (需重启)"] = "DRR lowers the refresh rate to save power (reboot required)",
        ["ESRV/Collector/DSA等后台遥测"] = "Background telemetry from ESRV/Collector/DSA",
        ["MMCSS调度类别"] = "MMCSS scheduling category",
        ["NVIDIA/AMD/Intel 通用, 默认2秒太短"] = "Works with NVIDIA/AMD/Intel; the 2 s default is too short",
        ["NVMe固态降速致延迟尖峰"] = "NVMe slowdowns cause latency spikes",
        ["SSD用户关闭预取减少IO占用"] = "Disabling prefetch reduces I/O load on SSDs",
        ["ULPS空闲断电, 多屏/高刷可能随机黑屏 (可选, 需重启)"] =
            "ULPS cuts power when idle; multi-monitor/high-refresh setups may blank randomly (optional, reboot required)",
        ["USB外设空闲休眠致卡顿"] = "Idle USB devices can cause stutter",
        ["保持全部天线常开"] = "Keeps all antennas active",
        ["关闭窗口动画/阴影等视觉特效"] = "Turns off window animations, shadows and other visual effects",
        ["减少核心唤醒延迟, 会增加空闲功耗 (可选)"] = "Reduces core wake-up latency; raises idle power (optional)",
        ["减少频率切换造成的帧率波动; 会增加空闲功耗/温度, 部分新驱动可能忽略 (可选, 需重启)"] =
            "Reduces frame-rate swings from clock changes; raises idle power/heat, some newer drivers may ignore it (optional, reboot required)",
        ["单路由器可减少切换AP断流"] = "With a single router, reduces AP-switch dropouts",
        ["后台录制占用GPU编码单元"] = "Background recording uses GPU encode units",
        ["常驻缓存最近画面"] = "Keeps recent gameplay cached",
        ["强制DWM使用独显"] = "Forces DWM to use the discrete GPU",
        ["提升游戏读盘IO优先级"] = "Raises game disk I/O priority",
        ["提升游戏进程CPU调度优先级"] = "Raises game process CPU scheduling priority",
        ["旧版脚本遗留, Manual 启动类型下该值无意义"] =
            "Left over from older scripts; meaningless when the start type is Manual",
        ["更多CPU时间片分给前台游戏"] = "Gives more CPU time to the foreground game",
        ["比高性能更激进"] = "More aggressive than High Performance",
        ["游戏栏后台捕获"] = "Xbox Game Bar background capture",
        ["确保CPU不被限频"] = "Keeps the CPU from being clock-limited",
        ["系统默认可关闭网卡省电 (改后需重启)"] =
            "Windows may power down the adapter by default (reboot required)",
        ["让CPU直接处理TCP校验 (需重启)"] = "Lets the CPU handle TCP checksums directly (reboot required)",
        ["避免链路空闲降速, 降低延迟抖动"] = "Avoids idle link downclocking; reduces latency jitter",
        ["避免交换机流控造成突发延迟"] = "Avoids burst latency from switch flow control",
        ["防无线网卡空闲降功率"] = "Prevents the wireless adapter from dropping power when idle",
        ["防止亮度动态调整引发驱动异常 (需重启)"] =
            "Prevents driver faults from dynamic brightness changes (reboot required)",
        ["防止显示省电降低信号质量致闪屏 (需重启)"] =
            "Prevents flicker from display power saving (reboot required)",
        ["防止核显停止输出致随机黑屏 (需重启)"] =
            "Prevents random black screens from iGPU output suspension (reboot required)",
        ["防止独显被系统断电, 减少唤醒卡顿/掉驱动 (笔记本会增加功耗)"] =
            "Stops Windows from cutting power to the discrete GPU; reduces wake-up stutter/driver drops (raises laptop power draw)",
        ["防止系统关闭核显致掉驱动 (需重启)"] =
            "Prevents the system from powering down the iGPU (reboot required)",
        ["阻止UWP后台运行释放内存"] = "Blocks UWP background apps to free memory",
        ["阻止系统自动删除驱动包"] = "Stops Windows from deleting driver packages automatically",
        ["默认值10限制网络吞吐"] = "The default value 10 caps network throughput",
        ["降低中断延迟, 会增加少量CPU占用"] = "Lowers interrupt latency; adds slight CPU load"
    };

    private static readonly Dictionary<string, string> Statuses = new(StringComparer.Ordinal)
    {
        ["[未安装]"] = "[not installed]",
        ["[已安装但未启用]"] = "[installed, not enabled]",
        ["[已安装且已启用]"] = "[installed and enabled]"
    };

    // [适配器] 固定说明 → 保留适配器前缀，只翻译后半段。
    private static readonly Regex PrefixedName = new(@"^(\[[^\]]+\])\s*(.+)$", RegexOptions.Compiled);
    // 显示器名[设备ID] 刷新率→144Hz
    private static readonly Regex DisplayName = new(@"^(.*?)\[(.*?)\]\s*刷新率→(.+)$", RegexOptions.Compiled);
    // 当前144Hz, 最高240Hz
    private static readonly Regex CurrentMax = new(@"^当前(.+?)Hz,\s*最高(.+?)Hz$", RegexOptions.Compiled);
    // GPU自管理显存调度, 适用于 Intel/NVIDIA (需重启)
    private static readonly Regex GpuMemory = new(@"^GPU自管理显存调度, 适用于 (.+) \(需重启\)$", RegexOptions.Compiled);
    // 减少浮窗资源占用. [已安装且已启用]
    private static readonly Regex Overlay = new(@"^减少浮窗资源占用\.\s*(.+)$", RegexOptions.Compiled);
    // 诊断值：14核14线程 / 2 根
    private static readonly Regex CpuTopology = new(@"^(\d+)\s*核\s*(\d+)\s*线程$", RegexOptions.Compiled);
    private static readonly Regex MemoryModules = new(@"^(\d+)\s*根$", RegexOptions.Compiled);

    public static string? Category(string? text, bool english) => Map(Categories, text, english);

    public static string? Group(string? text, bool english) => Map(Groups, text, english);

    public static string? Target(string? text, bool english) => Map(Targets, text, english);

    /// <summary>诊断值里的固定中文单位（如“14核14线程”）；动态数字原样保留。</summary>
    public static string? Value(string? text, bool english)
    {
        if (!english || string.IsNullOrEmpty(text)) return text;

        var cpu = CpuTopology.Match(text);
        if (cpu.Success)
            return $"{cpu.Groups[1].Value} cores / {cpu.Groups[2].Value} threads";

        var modules = MemoryModules.Match(text);
        return modules.Success ? $"{modules.Groups[1].Value} module(s)" : text;
    }

    public static string? Name(string? text, bool english)
    {
        if (!english || string.IsNullOrEmpty(text)) return text;

        var display = DisplayName.Match(text);
        if (display.Success)
            return $"{display.Groups[1].Value}[{display.Groups[2].Value}] Refresh rate→{display.Groups[3].Value} Hz";

        if (Names.TryGetValue(text, out var exact)) return exact;

        var prefixed = PrefixedName.Match(text);
        if (prefixed.Success && Names.TryGetValue(prefixed.Groups[2].Value, out var body))
            return $"{prefixed.Groups[1].Value} {body}";

        return text;
    }

    public static string? Description(string? text, bool english)
    {
        if (!english || string.IsNullOrEmpty(text)) return text;

        if (Descriptions.TryGetValue(text, out var exact)) return exact;

        var current = CurrentMax.Match(text);
        if (current.Success)
            return $"Current {current.Groups[1].Value} Hz, max {current.Groups[2].Value} Hz";

        var gpu = GpuMemory.Match(text);
        if (gpu.Success)
            return $"GPU-managed memory scheduling for {gpu.Groups[1].Value} (reboot required)";

        var overlay = Overlay.Match(text);
        if (overlay.Success)
        {
            var suffix = overlay.Groups[1].Value.Trim();
            var status = Statuses.TryGetValue(suffix, out var translated) ? translated : suffix;
            return $"Reduces overlay resource usage. {status}";
        }

        return text;
    }

    private static string? Map(Dictionary<string, string> table, string? text, bool english)
    {
        if (!english || string.IsNullOrEmpty(text)) return text;
        return table.TryGetValue(text, out var value) ? value : text;
    }
}
