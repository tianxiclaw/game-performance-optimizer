using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

/// <summary>
/// 启动时的静默更新检查：按节流策略查一次 GitHub Releases，
/// 只在真的发现新版本时留下一个可点的提示，其余情况一律安静。
/// 任何失败都不弹窗、也不打断启动，只写进运行日志。
/// </summary>
public sealed class UpdateWatcher
{
    private readonly AppServices _services;

    /// <summary>网络请求晚于界面就绪，给启动流程让路；也是“用户已经看到主界面”的缓冲。</summary>
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(3);

    /// <summary>自动检查的独立超时：比手动检查更短，失败也不值得让用户等。</summary>
    private static readonly TimeSpan AutoTimeout = TimeSpan.FromSeconds(8);

    public UpdateWatcher(AppServices services) => _services = services;

    /// <summary>查到新版本时触发，参数是可直接展示的发布信息。</summary>
    public event Action<ReleaseInfo>? UpdateAvailable;

    /// <summary>
    /// 后台跑一次自动检查。满足节流条件才发请求；
    /// 查到新版本且用户没忽略过这个版本时通知界面。
    /// </summary>
    public async Task RunAsync()
    {
        var settings = _services.Settings;
        if (!settings.AutoCheckUpdate) return;
        if (!UpdatePolicy.ShouldAutoCheck(settings.LastUpdateCheckUtc, DateTimeOffset.UtcNow)) return;

        try
        {
            await Task.Delay(StartupDelay);
            using var cts = new CancellationTokenSource(AutoTimeout);
            var result = await UpdateService.CheckAsync(_services.Http, AppPaths.Version, cts.Token);

            // 拿到有效响应才算一次成功检查，失败不写时间戳，避免把失败也算进节流窗口。
            settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow.ToString("O");
            settings.Save();

            if (!result.HasUpdate || result.Release is not { } release) return;
            if (!UpdatePolicy.ShouldNotify(release.Tag, settings.DismissedUpdateTag)) return;

            AppLog.Write($"发现新版本：当前 {AppPaths.Version}，最新 {release.Tag}");
            UpdateAvailable?.Invoke(release);
        }
        catch (OperationCanceledException)
        {
            AppLog.Write("自动检查更新超时，已静默跳过。");
        }
        catch (Exception ex)
        {
            // 启动时的网络失败不该打扰用户：写日志，等用户自己愿意时再手动查。
            AppLog.Write("自动检查更新失败（已静默）: " + ex.Message);
        }
    }

    /// <summary>用户选择忽略某个版本，之后同一版本不再提示。</summary>
    public void Dismiss(ReleaseInfo release)
    {
        _services.Settings.DismissedUpdateTag = release.Tag;
        _services.Settings.Save();
    }
}
