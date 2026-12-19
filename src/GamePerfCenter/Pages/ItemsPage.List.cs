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

/// <summary>优化项列表：加载、筛选、勾选统计与展开。</summary>
public sealed partial class ItemsPage
{

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            InitFilters();
            RefreshView();
            try
            {
                await App.Services.State.EnsureSnapshotAsync();
                _loading = false;
                InitFilters();
                RefreshView();
                await LoadProfilesAsync();
            }
            catch (Exception ex)
            {
                _loading = false;
                RefreshView();
                ShowInfo("状态读取失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private void OnStateChanged()
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                RefreshView();
                _ = LoadProfilesAsync();
            });
        }


        private void InitFilters()
        {
            var currentCat = (CategoryBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var items = App.Services.State.Items;
            var cats = items.Select(i => i.Cat).Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c!).Distinct().OrderBy(c => c).ToList();

            _loadingProfiles = true;
            CategoryBox.Items.Clear();
            CategoryBox.Items.Add(new ComboBoxItem { Content = Localization.T("全部分类"), Tag = null });
            foreach (var c in cats) CategoryBox.Items.Add(new ComboBoxItem { Content = c, Tag = c });
            CategoryBox.SelectedIndex = currentCat is null ? 0 : Math.Max(0, cats.IndexOf(currentCat) + 1);

            // 风险项按当前语言重建，切换语言后标题立即同步。
            var currentRisk = SelectedTag(RiskBox);
            RiskBox.Items.Clear();
            RiskBox.Items.Add(new ComboBoxItem { Content = Localization.T("全部风险"), Tag = null });
            RiskBox.Items.Add(new ComboBoxItem { Content = Localization.T("低风险"), Tag = "low" });
            RiskBox.Items.Add(new ComboBoxItem { Content = Localization.T("中风险"), Tag = "mid" });
            RiskBox.Items.Add(new ComboBoxItem { Content = Localization.T("高风险"), Tag = "high" });
            RiskBox.SelectedIndex = currentRisk switch
            {
                "low" => 1,
                "mid" => 2,
                "high" => 3,
                _ => 0
            };
            _loadingProfiles = false;
        }


        private async Task LoadProfilesAsync()
        {
            try
            {
                var profiles = await App.Services.Commands.GetProfilesAsync();
                _profiles = profiles;
                _loadingProfiles = true;
                ProfileBox.ItemsSource = profiles;
                ProfileBox.DisplayMemberPath = "Name";
                if (profiles.Count > 0 && ProfileBox.SelectedIndex < 0) ProfileBox.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                AppLog.Write("方案加载失败: " + ex.Message);
            }
            finally { _loadingProfiles = false; }
        }


        private static string? SelectedTag(ComboBox box)
            => (box.SelectedItem as ComboBoxItem)?.Tag as string;


        private void RefreshView()
        {
            if (CategoryBox.Items.Count == 0) InitFilters();
            var search = SearchBox.Text?.Trim() ?? "";
            var cat = SelectedTag(CategoryBox);
            var risk = SelectedTag(RiskBox);

            // 上次应用时间来自快照，不随单项刷新变化；先写回模型，行内详情直接绑定。
            var lastApply = App.Services.Snapshots.Current?.LastApply;
            foreach (var item in App.Services.State.Items)
            {
                var hit = lastApply?.Items?.FirstOrDefault(x => x.Id == item.Id);
                item.LastAppliedText = hit is null
                    ? Localization.T("尚未通过本工具应用")
                    : Localization.F("上次应用 {0}", ShortTime(lastApply!.Time));
            }

            var filtered = ItemFiltering.Filter(App.Services.State.Items, cat, risk, search);

            // 主题 / 语言 / 状态刷新会重建一次行容器，但用户并没有换筛选条件。
            // 这时保留展开行与滚动位置，避免看起来像整页被刷新回顶部。
            var sameSequence = View.Count == filtered.Count &&
                !View.Where((item, index) => !ReferenceEquals(item, filtered[index])).Any();
            var expandedId = View.FirstOrDefault(i => i.IsExpanded)?.Id;
            var scrollOffset = sameSequence
                ? FindDescendant<ScrollViewer>(ItemsList)?.VerticalOffset ?? 0
                : 0;

            // 序列未变时保留现有容器，只让字段通知去更新行内容，避免整表重建。
            if (!sameSequence)
            {
                View.Clear();
                foreach (var item in filtered) View.Add(item);
            }
            EmptyHint.Visibility = View.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (!sameSequence && !string.IsNullOrEmpty(expandedId))
            {
                var expanded = View.FirstOrDefault(i => string.Equals(i.Id, expandedId, StringComparison.Ordinal));
                if (expanded is not null) expanded.IsExpanded = true;
            }
            if (!sameSequence && scrollOffset > 0)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    // 滚动位置恢复失败最多让列表停在顶部，不影响筛选结果。
                    try { FindDescendant<ScrollViewer>(ItemsList)?.ChangeView(null, scrollOffset, null, true); }
                    catch { }
                });
            }

            var all = App.Services.State.Items;
            var initializing = _loading && all.Count == 0;
            EmptyTitle.Text = Localization.T(initializing ? "正在读取优化项" : "没有符合条件的优化项");
            EmptyDetail.Text = Localization.T(initializing
                ? "正在读取当前系统状态，通常需要几秒。"
                : "试试清空搜索词，或把分类、风险筛选恢复为全部。");

            var counts = OptimizationStatus.Count(all.Select(i => i.Status));
            var applied = counts.Applied;
            var pending = counts.Pending;
            var na = counts.NotApplicable;
            AppliedChip.Text = initializing ? Localization.T("已生效 —") : Localization.F("已生效 {0}", applied);
            PendingChip.Text = initializing ? Localization.T("待优化 —") : Localization.F("待优化 {0}", pending);
            NaChip.Text = initializing ? Localization.T("不适用 —") : Localization.F("不适用 {0}", na);
            ViewCountText.Text = initializing ? Localization.T("正在读取...") : Localization.F("显示 {0} / {1} 项", View.Count, all.Count);
            UpdateSelectionSummary();
        }


        /// <summary>
        /// 勾选只影响底部计数与按钮可用性。此前这里走 RefreshView，
        /// 每次点复选框都会清空并重建整个列表，表现为页面刷新、滚动位置丢失。
        /// </summary>
        private void UpdateSelectionSummary()
        {
            var selected = App.Services.State.Items.Where(i => i.Selected).ToList();
            SelectedChip.Text = Localization.F("已选 {0}", selected.Count);

            if (selected.Count == 0)
            {
                ActionSummary.Text = Localization.T("未选择项目");
            }
            else
            {
                var low = selected.Count(i => OptimizationStatus.NormalizeRisk(i.Risk) == "low");
                var mid = selected.Count(i => OptimizationStatus.NormalizeRisk(i.Risk) == "mid");
                var high = selected.Count(i => OptimizationStatus.NormalizeRisk(i.Risk) == "high");
                ActionSummary.Text = Localization.F("已选 {0} 项 · 低风险 {1} · 中风险 {2} · 高风险 {3}",
                    selected.Count, low, mid, high);
            }
            PreviewButton.IsEnabled = selected.Count > 0;
            ApplyButton.IsEnabled = selected.Count > 0;
        }


        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshView();


        private void Filter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingProfiles) return;
            RefreshView();
        }


        private void ItemCheck_Click(object sender, RoutedEventArgs e) => UpdateSelectionSummary();


        private void SelectRecommended_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in App.Services.State.Items)
                item.Selected = OptimizationStatus.IsRecommended(item.Risk, item.Status);
            UpdateSelectionSummary();
            ShowInfo("已选择推荐项", "已勾选全部待优化的低风险项目。", InfoBarSeverity.Informational);
        }


        private void ClearSelection_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in App.Services.State.Items) item.Selected = false;
            UpdateSelectionSummary();
        }

}
