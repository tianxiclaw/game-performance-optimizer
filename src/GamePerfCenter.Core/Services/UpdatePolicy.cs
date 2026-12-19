namespace GamePerfCenter.Core.Services;

/// <summary>
/// 启动时自动检查更新的节流策略：多久查一次、什么时候不再打扰。
/// 只做判断，不联网；联网与呈现由界面层负责。
/// </summary>
public static class UpdatePolicy
{
    /// <summary>两次自动检查之间的最小间隔。手动检查不受此限制。</summary>
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(24);

    /// <summary>
    /// 是否应该发起一次自动检查。
    /// <paramref name="lastCheckUtc"/> 为空表示从未检查过，应查一次；
    /// 时间戳无法解析时同样视为从未检查，宁可多查一次也不要永远不查。
    /// </summary>
    public static bool ShouldAutoCheck(string? lastCheckUtc, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(lastCheckUtc)) return true;
        if (!DateTimeOffset.TryParse(lastCheckUtc, out var last)) return true;
        var elapsed = nowUtc - last;
        // 时钟被往回调过时 elapsed 会是负数；此时按“该查”处理，避免永久跳过。
        return elapsed < TimeSpan.Zero || elapsed >= AutoCheckInterval;
    }

    /// <summary>
    /// 用户是否还该看到这个新版本提示。
    /// 用户点过“忽略此版本”后，同一个版本不再提示；出现更高的新版本时重新提示。
    /// </summary>
    public static bool ShouldNotify(string? latestTag, string? dismissedTag)
    {
        if (string.IsNullOrWhiteSpace(latestTag)) return false;
        if (string.IsNullOrWhiteSpace(dismissedTag)) return true;
        return UpdateService.IsNewer(dismissedTag, latestTag);
    }
}
