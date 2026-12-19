using System.Collections.ObjectModel;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;

namespace GamePerfCenter.Pages;

/// <summary>优化项应用：预览、应用、还原与结果提示。</summary>
public sealed partial class ItemsPage
{

        private async void ApplyItem_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ItemInfo item) await ApplyItemAsync(item);
        }


        private async Task ApplyItemAsync(ItemInfo item)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) return;

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.F("应用「{0}」", item.Name),
                Content = new TextBlock
                {
                    Text = Localization.F("目标：{0}\n风险：{1}\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。",
                        item.Target, RiskLabel(item.Risk)),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("应用"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            await RunApplyAsync(new List<string> { item.Id! }, dryRun: false);
        }


        private void CopyId_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ItemInfo item) CopyItemId(item);
        }


        private void CopyItemId(ItemInfo item)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) return;
            try
            {
                var package = new DataPackage();
                package.SetText(item.Id);
                Clipboard.SetContent(package);
                Clipboard.Flush();
                ShowInfo("已复制 ID", Localization.F("{0} 已写入剪贴板。", item.Id), InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                ShowInfo("复制失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private static string ShortTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Localization.T("时间未知");
            var text = value.Replace('T', ' ');
            return text.Length >= 16 && text[4] == '-' ? text.Substring(5, 11) : text;
        }


        /// <summary>命令面板定位：清空筛选、展开目标行并滚动到可见位置。</summary>
        public void FocusItem(string id)
        {
            _loadingProfiles = true;
            SearchBox.Text = string.Empty;
            if (CategoryBox.Items.Count > 0) CategoryBox.SelectedIndex = 0;
            if (RiskBox.Items.Count > 0) RiskBox.SelectedIndex = 0;
            _loadingProfiles = false;
            RefreshView();

            var item = View.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                var source = App.Services.State.Items
                    .FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
                if (source is null) return;
                SearchBox.Text = source.Name ?? "";
                RefreshView();
                item = View.FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
            }
            if (item is null) return;

            foreach (var other in View) other.IsExpanded = false;
            item.IsExpanded = true;
            ItemsList.ScrollIntoView(item);
            ItemsList.Focus(FocusState.Programmatic);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                ItemsList.ScrollIntoView(item);
                if (ItemsList.ContainerFromItem(item) is DependencyObject container)
                {
                    var detail = FindDescendant<Border>(container, b => (b.Tag as string) == "ItemDetail");
                    if (detail is not null) Motion.FadeSlideIn(detail, 5, 150);
                }
            });
        }


        private static string RiskLabel(string? risk)
            => Localization.T(OptimizationStatus.RiskTextKey(risk));


        private List<string> SelectedIds()
            => App.Services.State.Items.Where(i => i.Selected && !string.IsNullOrEmpty(i.Id))
                .Select(i => i.Id!).ToList();


        private async void PreviewSelected_Click(object sender, RoutedEventArgs e)
        {
            var ids = SelectedIds();
            if (ids.Count == 0)
            {
                ShowInfo("没有选中项", "请先勾选要预览的优化项。", InfoBarSeverity.Warning);
                return;
            }
            await RunApplyAsync(ids, dryRun: true);
        }


        private async void ApplySelected_Click(object sender, RoutedEventArgs e)
        {
            var ids = SelectedIds();
            if (ids.Count == 0)
            {
                ShowInfo("没有选中项", "请先勾选要应用的优化项。", InfoBarSeverity.Warning);
                return;
            }
            var high = App.Services.State.Items.Count(i => i.Selected && OptimizationStatus.IsHighRisk(i.Risk));
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("应用所选优化"),
                Content = new TextBlock
                {
                    Text = high > 0
                        ? Localization.F("将应用 {0} 项优化，其中 {1} 项为高风险。\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。", ids.Count, high)
                        : Localization.F("将应用 {0} 项优化。\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。", ids.Count),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("确认应用"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            await RunApplyAsync(ids, dryRun: false);
        }


        private async Task RunApplyAsync(List<string> ids, bool dryRun)
        {
            try
            {
                var result = await App.Services.State.ApplyAsync(ids, dryRun);
                if (dryRun)
                {
                    await ApplyPreviewDialog.ShowAsync(XamlRoot, result);
                    return;
                }
                ShowInfo(result.Fail == 0 ? "优化已应用" : "部分项目失败", ApplyOutcome.Message(result),
                    result.Fail == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
                await App.Services.State.EnsureSnapshotAsync(force: true);
                InitFilters();
                RefreshView();
            }
            catch (Exception ex)
            {
                ShowInfo("操作失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private async void RestoreLatest_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("恢复最近备份"),
                Content = new TextBlock
                {
                    Text = Localization.T("将把最近一次应用的原值写回系统。此操作会修改注册表/服务/电源设置。\n\n确定继续吗？"),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("恢复"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            try
            {
                var result = await App.Services.State.RestoreAsync(null);
                ShowInfo("恢复完成", Localization.F("成功 {0} 项 · 失败 {1} 项", result["Ok"], result["Fail"]),
                    result["Fail"] == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
                await App.Services.State.EnsureSnapshotAsync(force: true);
                RefreshView();
            }
            catch (Exception ex)
            {
                ShowInfo("恢复失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private static int ReadInt(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)) return 0;
            if (value.ValueKind == JsonValueKind.Number) return value.TryGetInt32(out var n) ? n : 0;
            return int.TryParse(value.ToString(), out var parsed) ? parsed : 0;
        }


        private void ShowInfo(string title, string message, InfoBarSeverity severity)
            => InfoBarPresenter.Show(PageInfo,
                Localization.T(title), Localization.T(message), severity);


        public void OnAppearanceChanged(AppearanceChange change)
        {
            if (change == AppearanceChange.Theme)
            {
                // 主题只影响状态 / 风险的画刷；让单向绑定重新取色即可，
                // 不再重建列表，避免切主题时页面闪一下并跳回顶部。
                foreach (var item in View) item.NotifyThemeChanged();
                return;
            }

            InitFilters();
            RefreshView();
        }



}
