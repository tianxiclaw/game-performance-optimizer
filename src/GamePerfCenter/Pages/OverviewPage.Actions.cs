using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using GamePerfCenter.Helpers;

namespace GamePerfCenter.Pages;

/// <summary>概览页动作：刷新、预览与应用推荐项，以及主题与语言刷新。</summary>
public sealed partial class OverviewPage
{

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ShowAction("正在刷新", "重新读取硬件与优化项状态...", InfoBarSeverity.Informational);
                await App.Services.State.EnsureSnapshotAsync(force: true);
                ShowAction("刷新完成", "硬件与优化项状态已更新。", InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                ShowAction("刷新失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private void OpenItems_Click(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow is MainWindow main) main.NavigateTo("items");
        }


        private List<string> GetRecommendedIds()
        {
            return App.Services.State.Items
                .Where(i => OptimizationStatus.IsRecommended(i.Risk, i.Status))
                .Select(i => i.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .ToList();
        }


        private async void ApplyRecommended_Click(object sender, RoutedEventArgs e)
        {
            // 没有低风险推荐时，主按钮是“查看待优化项”，直接跳到列表逐项确认。
            if (!_applyMode)
            {
                if (App.MainWindow is MainWindow main) main.NavigateTo("items");
                return;
            }
            var ids = GetRecommendedIds();
            if (ids.Count == 0)
            {
                ShowAction("无需优化", "当前没有处于待优化状态的低风险项目。", InfoBarSeverity.Success);
                return;
            }
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("应用推荐优化"),
                Content = new TextBlock
                {
                    Text = Localization.F("将应用 {0} 项低风险优化。\n\n应用前会自动生成 JSON 原值备份与 .reg 快照，可在「备份还原」中撤销。", ids.Count),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.F("应用 {0} 项", ids.Count),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            await RunApplyAsync(ids, dryRun: false);
        }


        private async void Preview_Click(object sender, RoutedEventArgs e)
        {
            var ids = GetRecommendedIds();
            if (ids.Count == 0)
            {
                ShowAction("无需预览", "当前没有处于待优化状态的低风险项目。", InfoBarSeverity.Informational);
                return;
            }
            await RunApplyAsync(ids, dryRun: true);
        }


        private async Task RunApplyAsync(List<string> ids, bool dryRun)
        {
            try
            {
                InfoBarPresenter.SetOpen(ActionInfo, false);
                var result = await App.Services.State.ApplyAsync(ids, dryRun);
                if (dryRun)
                {
                    await ApplyPreviewDialog.ShowAsync(XamlRoot, result);
                }
                else
                {
                    ShowAction(result.Fail == 0 ? "优化已应用" : "部分项目失败", ApplyOutcome.Message(result),
                        result.Fail == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
                    await App.Services.State.EnsureSnapshotAsync(force: true);
                }
            }
            catch (Exception ex)
            {
                ShowAction("操作失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private void ShowAction(string title, string message, InfoBarSeverity severity)
            => InfoBarPresenter.Show(ActionInfo,
                Localization.T(title), Localization.T(message), severity);


        /// <summary>关闭后彻底折叠，避免空 InfoBar 在首屏占一条高度。</summary>
        private void ActionInfo_Closed(InfoBar sender, InfoBarClosedEventArgs args)
            => ActionInfo.Visibility = Visibility.Collapsed;


        private void OpenBackup_Click(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow is MainWindow main) main.NavigateTo("backup");
        }


        private void OpenDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            if (App.MainWindow is MainWindow main) main.NavigateTo("diagnostics");
        }


        public void OnThemeChanged()
        {
            // 概览全部使用主题资源绑定；切主题时不需要重建任何列表。
            RefreshUi();
            RefreshGuardUi();
        }


        public void OnLanguageChanged()
        {
            RefreshUi();
            RefreshGuardUi();
        }

}
