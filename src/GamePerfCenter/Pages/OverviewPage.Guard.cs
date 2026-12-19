using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using GamePerfCenter.Helpers;

namespace GamePerfCenter.Pages;

/// <summary>概览页性能模式守护：读取状态、启用停用与移除确认。</summary>
public sealed partial class OverviewPage
{

        /// <summary>
        /// 已启用的守护自动升级为内置通用脚本；EnsureScript 内部按内容比较，一致时不写盘。
        /// 旧进程继续运行到注销，下次启动时会按联想 ITS / Windows 电源计划自动选择。
        /// </summary>
        private void InitializeGuard()
        {
            var status = _guard.Detect();
            if (status.State != PerformanceGuardState.NotInstalled)
                _guard.EnsureScript(out _);
            RefreshGuardUi();
        }


        private PerformanceGuardStatus RefreshGuardUi()
        {
            var status = _guard.Detect();
            _guardLoading = true;
            GuardToggle.IsOn = status.State == PerformanceGuardState.Enabled;
            _guardLoading = false;

            var provider = DescribeProvider(status.Provider);
            GuardStateText.Text = Localization.T(status switch
            {
                { State: PerformanceGuardState.Enabled, Running: true } => "守护运行中",
                { State: PerformanceGuardState.Enabled } => "已启用，等待启动",
                { State: PerformanceGuardState.Disabled, Running: true } => "已停用 · 当前会话仍在运行",
                { State: PerformanceGuardState.Disabled } => "已停用",
                _ => "未启用"
            });

            if (status.State == PerformanceGuardState.NotInstalled)
            {
                GuardDetailText.Text = Localization.T("插电时自动保持性能模式，无需管理员权限");
            }
            else if (status.LastHeartbeat is { } beat)
            {
                GuardDetailText.Text = Localization.F("{0} · 心跳 {1}", provider, beat.ToString("M/d HH:mm"));
            }
            else
            {
                GuardDetailText.Text = Localization.F("{0} · 等待首次心跳", provider);
            }

            GuardDot.Fill = ThemeResources.Get(status.Running
                ? "OkBrush"
                : status.State == PerformanceGuardState.Enabled ? "WarnBrush" : "SubTextBrush");
            var tip = status.LogPath;
            if (!string.IsNullOrWhiteSpace(status.LastLine)) tip += "\n" + status.LastLine;
            ToolTipService.SetToolTip(GuardDetailText, tip);
            return status;
        }


        private static string DescribeProvider(string provider)
            => provider == PerformanceGuardService.ProviderLenovo
                ? Localization.T("联想 ITS 极客模式")
                : Localization.T("Windows 最佳性能模式");


        private async void GuardToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_guardLoading) return;

            if (GuardToggle.IsOn)
            {
                if (!_guard.Enable(out var error))
                {
                    ShowAction("启用守护失败", error, InfoBarSeverity.Error);
                    RefreshGuardUi();
                    return;
                }

                if (_guard.IsRunning())
                {
                    ShowAction("已启用性能模式守护", "守护进程已在运行。", InfoBarSeverity.Success);
                }
                else
                {
                    var started = _guard.Start(out var startError);
                    if (started) await Task.Delay(1200);
                    if (!started)
                        ShowAction("启动守护失败", startError, InfoBarSeverity.Error);
                    else if (_guard.IsRunning())
                        ShowAction("已启用性能模式守护", "守护进程已启动，插电时会自动切换并保持性能模式。",
                            InfoBarSeverity.Success);
                    else
                        ShowAction("已启用性能模式守护", "开机启动项已写入，但守护进程尚未运行；请重新登录或查看日志。",
                            InfoBarSeverity.Warning);
                }
            }
            else
            {
                if (!_guard.Disable(out var error))
                {
                    ShowAction("停用守护失败", error, InfoBarSeverity.Error);
                    RefreshGuardUi();
                    return;
                }
                ShowAction("已停用性能模式守护", "开机启动项已撤销；当前会话仍在运行的守护进程会在注销后结束。",
                    InfoBarSeverity.Success);
            }
            RefreshGuardUi();
        }


        private async void GuardManage_Click(object sender, RoutedEventArgs e)
        {
            var status = RefreshGuardUi();
            var provider = DescribeProvider(status.Provider);
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = GuardStateText.Text,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });
            panel.Children.Add(new TextBlock
            {
                Text = Localization.F("当前提供方：{0}", provider),
                Opacity = 0.82,
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock
            {
                Text = status.LastHeartbeat is { } beat
                    ? Localization.F("最近心跳：{0}", beat.ToString("yyyy/M/d HH:mm"))
                    : Localization.T("暂无心跳记录"),
                Opacity = 0.75
            });
            if (!string.IsNullOrWhiteSpace(status.LastLine))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = Localization.F("日志：{0}", status.LastLine),
                    Opacity = 0.7,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            panel.Children.Add(new TextBlock
            {
                Text = Localization.T("自动选择：检测到联想 ITS 时使用极客模式；其他品牌（惠普、戴尔、华硕等）使用 Windows 最佳性能模式。不需要管理员权限。"),
                Opacity = 0.7,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("性能模式守护"),
                Content = new ScrollViewer
                {
                    Content = panel,
                    MaxHeight = 340,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                },
                PrimaryButtonText = Localization.T("结束守护进程"),
                SecondaryButtonText = Localization.T("移除启动项"),
                CloseButtonText = Localization.T("关闭"),
                DefaultButton = ContentDialogButton.Close,
                IsPrimaryButtonEnabled = status.Running,
                IsSecondaryButtonEnabled = status.State != PerformanceGuardState.NotInstalled
            };

            var choice = await dialog.ShowAsync();
            if (choice == ContentDialogResult.Primary)
                await ConfirmStopGuardAsync();
            else if (choice == ContentDialogResult.Secondary)
                await ConfirmRemoveGuardAsync();
            RefreshGuardUi();
        }


        private async Task ConfirmStopGuardAsync()
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("结束守护进程"),
                Content = new TextBlock
                {
                    Text = Localization.T("将结束当前登录会话里运行 pcm-mode-lock.ps1 的 PowerShell 进程。开机启动项不会被移除。"),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("结束进程"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            var count = _guard.StopRunning(out var error);
            if (!string.IsNullOrEmpty(error))
                ShowAction("结束进程失败", error, InfoBarSeverity.Error);
            else if (count == 0)
                ShowAction("没有找到运行中的守护进程", "守护进程可能已经退出。", InfoBarSeverity.Informational);
            else
                ShowAction("已结束守护进程", Localization.F("已结束 {0} 个守护进程。", count), InfoBarSeverity.Success);
        }


        private async Task ConfirmRemoveGuardAsync()
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("移除性能模式守护"),
                Content = new TextBlock
                {
                    Text = Localization.T("启动项快捷方式会被放入回收站；脚本与日志保留，可随时重新启用。"),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("移入回收站"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            if (!_guard.Remove(out var error))
            {
                ShowAction("移除失败", error, InfoBarSeverity.Error);
                return;
            }
            ShowAction("已移除启动项", "快捷方式已移入回收站；脚本与日志保留，可随时重新启用。",
                InfoBarSeverity.Success);
        }

}
