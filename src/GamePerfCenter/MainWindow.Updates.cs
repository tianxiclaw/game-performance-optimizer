using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Helpers;
using GamePerfCenter.Services;

namespace GamePerfCenter;

public sealed partial class MainWindow
{
    private ReleaseInfo? _availableRelease;

    /// <summary>订阅静默更新检查：结果只在状态栏留一个可点徽标，不弹窗打断用户。</summary>
    private void HookUpdateWatcher()
    {
        App.Services.Updates.UpdateAvailable += release =>
        {
            // 后台线程可能已经走到这里，界面更新要回到 UI 线程。
            DispatcherQueue.TryEnqueue(() => ShowUpdateBadge(release));
        };
        _ = App.Services.Updates.RunAsync();
    }

    private void ShowUpdateBadge(ReleaseInfo release)
    {
        _availableRelease = release;
        UpdateBadgeText.Text = Localization.F("有新版本 v{0}", release.Tag);
        AutomationProperties.SetName(UpdateBadge, Localization.F("发现新版本 v{0}，点击查看", release.Tag));
        UpdateBadge.Visibility = Visibility.Visible;
    }

    private async void UpdateBadge_Click(object sender, RoutedEventArgs e)
    {
        if (_availableRelease is not { } release) return;

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.F("当前版本 v{0}，最新版本 v{1}。", AppPaths.Version, release.Tag),
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrWhiteSpace(release.Notes))
        {
            panel.Children.Add(new ScrollViewer
            {
                MaxHeight = 220,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new TextBlock
                {
                    Text = release.Notes.Trim(),
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true
                }
            });
        }
        panel.Children.Add(new TextBlock
        {
            Text = Localization.T("便携版解压覆盖即可，配置与备份会保留在程序目录。"),
            TextWrapping = TextWrapping.Wrap
        });

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = Localization.T("有新版本"),
            Content = new ScrollViewer { Content = panel, MaxHeight = 380 },
            PrimaryButtonText = Localization.T("打开发布页"),
            SecondaryButtonText = Localization.T("忽略此版本"),
            CloseButtonText = Localization.T("稍后提醒"),
            DefaultButton = ContentDialogButton.Primary
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = string.IsNullOrEmpty(release.Url)
                        ? UpdateService.LatestReleasePageUrl
                        : release.Url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                AppLog.Write("打开发布页失败: " + ex.Message);
            }
            return;
        }

        if (result == ContentDialogResult.Secondary)
        {
            App.Services.Updates.Dismiss(release);
            UpdateBadge.Visibility = Visibility.Collapsed;
            _availableRelease = null;
            return;
        }

        // “稍后提醒”：徽标保留，下次启动还会再查。
    }
}
