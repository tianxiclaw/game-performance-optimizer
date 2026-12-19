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

/// <summary>优化项展开与调试期验证入口。</summary>
public sealed partial class ItemsPage
{

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ShowInfo("正在刷新", "重新检测全部优化项状态...", InfoBarSeverity.Informational);
                await App.Services.State.EnsureSnapshotAsync(force: true);
                InitFilters();
                RefreshView();
                ShowInfo("刷新完成", "优化项状态已更新。", InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                ShowInfo("刷新失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        /// <summary>行内展开：同一时间只展开一项，避免列表被拉得过长。</summary>
        private void ToggleExpanded(ItemInfo item)
        {
            var expand = !item.IsExpanded;
            foreach (var other in View) other.IsExpanded = false;
            item.IsExpanded = expand;
            if (!expand) return;

            // 等详情区域撑开完成后再滚动，避免按旧行高定位导致目标行被顶出视口。
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                ItemsList.ScrollIntoView(item);
                if (ItemsList.ContainerFromItem(item) is not DependencyObject container) return;
                var detail = FindDescendant<Border>(container, b => (b.Tag as string) == "ItemDetail");
                if (detail is not null) Motion.FadeSlideIn(detail, 5, 150);
            });
        }


        private void Expand_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is ItemInfo item) ToggleExpanded(item);
        }


    #if DEBUG
        /// <summary>离屏截图专用：按索引展开一行，走与鼠标左键相同的路径。</summary>
        internal void QaExpand(int index)
        {
            if (index < 0 || index >= View.Count) return;
            ToggleExpanded(View[index]);
        }


        /// <summary>离屏截图专用：按索引勾选一行，验证不会触发列表重建。</summary>
        internal void QaCheck(int index)
        {
            if (index < 0 || index >= View.Count) return;
            View[index].Selected = !View[index].Selected;
            UpdateSelectionSummary();
        }


        /// <summary>离屏截图专用：把一行置于悬停态，核对悬停底色与行内排版。</summary>
        internal void QaHover(int index)
        {
            if (index < 0 || index >= View.Count) return;
            if (ItemsList.ContainerFromIndex(index) is not DependencyObject container) return;
            if (container is Control control) VisualStateManager.GoToState(control, "PointerOver", false);
        }

    #endif

        private void Row_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (IsInteractiveSource(e.OriginalSource as DependencyObject)) return;
            if (sender is not FrameworkElement { DataContext: ItemInfo item }) return;
            ToggleExpanded(item);
            e.Handled = true;
        }

}
