using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

/// <summary>
/// 显卡厂商识别与驱动下载地址。设备枚举由 Core 的 DriverDeviceScanner 负责，
/// 这里只保留界面需要的纯判断逻辑。
/// </summary>
public static class DriverService
{
    public static string VendorDownloadUrl(string? vendor) => vendor switch
    {
        "NVIDIA" => "https://www.nvidia.cn/geforce/drivers/",
        "AMD" => "https://www.amd.com/zh-cn/support/download/drivers.html",
        "INTEL" => "https://www.intel.cn/content/www/cn/zh/support/detect.html",
        _ => "https://learn.microsoft.com/windows-hardware/drivers/"
    };

    private static string DetectVendor(string name, string pnp)
    {
        var all = (name + " " + pnp).ToUpperInvariant();
        if (all.Contains("NVIDIA")) return "NVIDIA";
        if (all.Contains("AMD") || all.Contains("RADEON") || all.Contains("ATI ")) return "AMD";
        if (all.Contains("INTEL")) return "INTEL";
        if (all.Contains("QUALCOMM") || all.Contains("ADRENO")) return "QUALCOMM";
        if (all.Contains("MICROSOFT")) return "MICROSOFT";
        return "OTHER";
    }

    /// <summary>供驱动中心页面按名称/设备 ID 判断厂商，复用同一套判定规则。</summary>
    public static string DetectVendorName(string name, string pnp) => DetectVendor(name, pnp);
}
